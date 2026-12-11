using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using Avalonia;
using Avalonia.Rendering;

namespace Pill.Avalonia.Platform;

/// <summary>
/// Caps the rate at which the compositor draws frames. On Windows with
/// Windows.UI.Composition, Avalonia's default there, the platform timer ticks
/// every time the system compositor completes a commit: at the monitor rate and
/// without any limit. The timer is wrapped in a proxy that drops the ticks
/// arriving faster than the cap, so transitions and the sheen never render
/// above it. Avalonia keeps the timer contract private, hence the proxy and
/// the reflection; if anything is missing the platform default stays in place.
/// </summary>
public static class RenderRateLimiter
{
    /// <summary>Requested frame cap for the capsule.</summary>
    public const int MaxFps = 64;

    private const BindingFlags Any =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    public static void Install()
    {
        try
        {
            InstallCore();
        }
        catch
        {
        }
    }

    private static void InstallCore()
    {
        Type locator = typeof(AvaloniaLocator);

        object? current = locator.GetProperty("Current", Any)?.GetValue(null);
        object? inner = current?.GetType()
            .GetMethod("GetService", Any, new[] { typeof(Type) })
            ?.Invoke(current, new object[] { typeof(IRenderTimer) });
        if (inner is null) return;

        // A timer that already runs at a fixed rate within the cap needs no wrapper.
        if (inner.GetType().GetProperty("FramesPerSecond", Any)?.GetValue(inner) is int fps && fps <= MaxFps)
            return;

        IRenderTimer limited = DispatchProxy.Create<IRenderTimer, ThrottledTimer>();
        ((ThrottledTimer)(object)limited).Wrap(inner, MaxFps);

        // The compositor grabs its render loop during platform init, before
        // AfterSetup runs, so the loop's captured timer has to be swapped as
        // well; no render task is attached yet at this point, so the swap is
        // invisible to it.
        Type renderLoop = typeof(IRenderTimer).Assembly.GetType("Avalonia.Rendering.RenderLoop");
        object? loop = renderLoop?.GetProperty("LocatorAutoInstance", Any)?.GetValue(null);
        renderLoop?.GetField("_timer", Any)?.SetValue(loop, limited);

        object? mutable = locator.GetProperty("CurrentMutable", Any)?.GetValue(null);
        object? helper = mutable is null
            ? null
            : locator.GetMethod("Bind", Any)?.MakeGenericMethod(typeof(IRenderTimer))?.Invoke(mutable, null);
        helper?.GetType().GetMethod("ToConstant", Any)?.MakeGenericMethod(typeof(IRenderTimer))
            ?.Invoke(helper, new object[] { limited });
    }
}

/// <summary>
/// Stands in for the platform render timer and forwards at most one tick per
/// frame interval to the render loop.
/// </summary>
public class ThrottledTimer : DispatchProxy
{
    private readonly object _gate = new();
    private Action<TimeSpan>? _subscribers;
    private Action<TimeSpan>? _relay;
    private object? _inner;
    private EventInfo? _innerTick;
    private bool _runsInBackground;
    private long _interval;
    private long _next;

    public void Wrap(object inner, int maxFps)
    {
        const BindingFlags any =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        _inner = inner;
        _interval = Stopwatch.Frequency / Math.Max(1, maxFps);
        _next = Stopwatch.GetTimestamp();
        _runsInBackground = typeof(IRenderTimer).GetProperty("RunsInBackground", any)?.GetValue(inner) is true;
        _innerTick = typeof(IRenderTimer).GetEvent("Tick", any);
        _relay = Relay;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        switch (targetMethod?.Name)
        {
            case "add_Tick":
                lock (_gate)
                {
                    if (_subscribers is null) _innerTick?.AddEventHandler(_inner, _relay);
                    _subscribers += (Action<TimeSpan>)args![0]!;
                }
                return null;
            case "remove_Tick":
                lock (_gate)
                {
                    _subscribers -= (Action<TimeSpan>)args![0]!;
                    if (_subscribers is null) _innerTick?.RemoveEventHandler(_inner, _relay);
                }
                return null;
            case "get_RunsInBackground":
                return _runsInBackground;
            default:
                throw new NotSupportedException(targetMethod?.ToString());
        }
    }

    private void Relay(TimeSpan time)
    {
        Action<TimeSpan>? subscribers = Volatile.Read(ref _subscribers);
        if (subscribers is null) return;

        long now = Stopwatch.GetTimestamp();
        long next = Volatile.Read(ref _next);
        if (now < next) return;

        // Strict pacing keeps the long-run average at the cap; the burst guard
        // prevents a pile-up of ticks after an idle period.
        long scheduled = next + _interval;
        if (now - scheduled > _interval) scheduled = now + _interval;
        Volatile.Write(ref _next, scheduled);
        subscribers(time);
    }
}
