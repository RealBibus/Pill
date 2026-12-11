using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Pill.Avalonia.Services;
using Pill.Avalonia.ViewModels;
using Pill.Avalonia.Views;

namespace Pill.Avalonia;

public partial class App : Application
{
    private TrayIcon? _trayIcon;
    private MainWindow? _mainWindow;
    private TrayMenuWindow? _trayMenu;
    private IslandViewModel? _viewModel;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            string[] args = desktop.Args ?? Array.Empty<string>();
            if (args.Length > 0)
            {
                string mode = args[0];
                if (mode == "--install")
                {
                    InstallerService.Install();
                    desktop.Shutdown();
                    return;
                }

                if (mode == "--uninstall")
                {
                    InstallerService.Uninstall();
                    desktop.Shutdown();
                    return;
                }

                if (mode == "--check-update")
                {
                    _ = CheckUpdateAndExitAsync(desktop);
                    return;
                }
            }

            _viewModel = new IslandViewModel();
            _mainWindow = new MainWindow(_viewModel);
            _trayMenu = new TrayMenuWindow(_viewModel, _mainWindow);
            desktop.MainWindow = _mainWindow;

            UpdateManager.Attach(() => _mainWindow?.Exit());
            desktop.Exit += (_, _) => UpdateManager.ApplyStagedIfAny();

            _trayIcon = new TrayIcon
            {
                ToolTipText = "Pill",
                Icon = LoadIcon(),
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => ToggleTrayMenu();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async System.Threading.Tasks.Task CheckUpdateAndExitAsync(
        IClassicDesktopStyleApplicationLifetime desktop)
    {
        try { await UpdateManager.CheckNowAsync(); }
        catch { }
        await Dispatcher.UIThread.InvokeAsync(() => desktop.Shutdown());
    }

    private static WindowIcon? LoadIcon()
    {
        try
        {
            return new WindowIcon(AssetLoader.Open(new Uri("avares://Pill/Assets/pill-tray.png")));
        }
        catch
        {
            return null;
        }
    }

    private void ToggleTrayMenu()
    {
        if (_trayMenu is null) return;
        if (_trayMenu.IsVisible)
        {
            _trayMenu.Hide();
            return;
        }

        _trayMenu.ShowNearTray();
    }
}
