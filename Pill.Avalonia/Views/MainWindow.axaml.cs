using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Pill.Avalonia.Controls;
using Pill.Avalonia.Models;
using Pill.Avalonia.Platform;
using Pill.Avalonia.Services;
using Pill.Avalonia.ViewModels;

namespace Pill.Avalonia.Views;

public partial class MainWindow : Window
{
    private const double CollapsedWidth = 380;
    private const double CollapsedHeight = 66;
    private const double ExpandedWidth = 480;
    private const double ExpandedHeight = 330;
    private const int HoverDwellMs = 1500;
    private const int HoverMotionTolerance = 10;
    private const int ClickCooldownMs = 900;

    private readonly IslandViewModel _viewModel;
    private readonly DispatcherTimer _hoverTimer;
    private readonly DispatcherTimer _hoverWatchTimer;
    private readonly DispatcherTimer _collapseTimer;
    private readonly DispatcherTimer _dragLeaveTimer;
    private readonly DispatcherTimer _gameWatchTimer;
    private readonly DispatcherTimer _sheenTimer;
    private readonly TranslateTransform _expandedShift = new();
    private readonly TranslateTransform _sheenShift = new();

    private Border _pill = null!;
    private Grid _root = null!;
    private Grid _compactRoot = null!;
    private Grid _expandedRoot = null!;
    private Border _dropOutline = null!;
    private Border _sheen = null!;
    private WaveformControl _waveform = null!;

    private bool _expanded;
    private bool _dragActive;
    private bool _draggingOut;
    private bool _suppressAutoExpand;
    private bool _exitRequested;
    private bool _hoverInside;
    private bool _hiddenByGame;
    private bool _manuallyHidden;
    private bool _cleanedUp;
    private DateTime _hoverDwellStart;
    private DateTime _lastPointerPress;
    private Point _hoverAnchor;

    private ShelfItem? _dragCandidate;
    private Point _dragOrigin;

    public event Action<bool>? SuspendedChanged;

    public IslandViewModel ViewModel => _viewModel;

    public MainWindow()
        : this(new IslandViewModel())
    {
    }

    public MainWindow(IslandViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;

        _root = this.FindControl<Grid>("Root")!;
        _pill = this.FindControl<Border>("Pill")!;
        _compactRoot = this.FindControl<Grid>("CompactRoot")!;
        _expandedRoot = this.FindControl<Grid>("ExpandedRoot")!;
        _dropOutline = this.FindControl<Border>("DropOutline")!;
        _sheen = this.FindControl<Border>("Sheen")!;
        _waveform = this.FindControl<WaveformControl>("Waveform")!;

        _expandedRoot.RenderTransform = _expandedShift;
        _expandedRoot.RenderTransformOrigin = new RelativePoint(0.5, 0, RelativeUnit.Relative);
        _sheen.RenderTransform = _sheenShift;

        _pill.PointerEntered += (_, _) => HandleHoverEnter();
        _pill.PointerExited += (_, _) =>
        {
            if (IsCursorInsidePill()) return;
            HandleHoverLeave();
        };
        _root.PointerPressed += Root_PointerPressed;

        DragDrop.SetAllowDrop(_root, true);
        _root.AddHandler(DragDrop.DragEnterEvent, Root_DragEnter);
        _root.AddHandler(DragDrop.DragOverEvent, Root_DragOver);
        _root.AddHandler(DragDrop.DragLeaveEvent, Root_DragLeave);
        _root.AddHandler(DragDrop.DropEvent, Root_Drop);

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        UpdateManager.FadeOutRequested += OnFadeOutRequested;

        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _hoverTimer.Tick += OnHoverDwellTick;

        _hoverWatchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _hoverWatchTimer.Tick += OnHoverWatchTick;

        _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _collapseTimer.Tick += OnCollapseTimerTick;

        _dragLeaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        _dragLeaveTimer.Tick += (_, _) =>
        {
            _dragLeaveTimer.Stop();
            _dragActive = false;
            AnimateOpacity(_dropOutline, 0, 180);
            ScheduleCollapse(_viewModel.HasShelfItems ? 1800 : 160);
        };

        _gameWatchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        _gameWatchTimer.Tick += OnGameWatchTick;

        _sheenTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(520) };
        _sheenTimer.Tick += (_, _) =>
        {
            _sheenTimer.Stop();
            AnimateOpacity(_sheen, 0, 260);
        };

        Opened += OnOpened;
        Closing += OnClosing;
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        PositionAtTopCenter();
        SetClickThrough(true);
        _hoverWatchTimer.Start();
        _gameWatchTimer.Start();
        _viewModel.Start();
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_exitRequested)
        {
            e.Cancel = true;
            SetSuspended(true);
            Hide();
            return;
        }

        Cleanup();
    }

    private void PositionAtTopCenter()
    {
        Screen? screen = Screens.Primary;
        if (screen is null) return;

        PixelRect area = screen.WorkingArea;
        int width = (int)Math.Round(ExpandedWidth * screen.Scaling);
        Position = new PixelPoint(area.X + (area.Width - width) / 2, area.Y);
    }

    private void Expand()
    {
        if (_expanded || _suppressAutoExpand || _hiddenByGame) return;
        _expanded = true;
        SetClickThrough(false);
        _expandedRoot.IsHitTestVisible = true;
        _compactRoot.IsHitTestVisible = false;
        _viewModel.SetExpanded(true);
        UpdateAudioActivity();

        AnimateState(ExpandedWidth, ExpandedHeight, 0, 1, true);
    }

    private void Collapse(bool force = false)
    {
        if (!force && (_dragActive || _viewModel.HasShelfItems)) return;
        if (!_expanded) return;

        _expanded = false;
        SetClickThrough(true);
        _expandedRoot.IsHitTestVisible = false;
        _compactRoot.IsHitTestVisible = true;
        _viewModel.SetExpanded(false);
        UpdateAudioActivity();

        AnimateState(CollapsedWidth, CollapsedHeight, 1, 0, false);
    }

    private void AnimateState(double width, double height, double compactOpacity, double expandedOpacity, bool expand)
    {
        Easing sizeEase = expand ? new CircularEaseOut() : new CubicEaseInOut();
        var fadeEase = new CubicEaseInOut();

        _pill.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = WidthProperty,
                Duration = TimeSpan.FromMilliseconds(expand ? 560 : 440),
                Easing = sizeEase
            },
            new DoubleTransition
            {
                Property = HeightProperty,
                Duration = TimeSpan.FromMilliseconds(expand ? 520 : 420),
                Easing = sizeEase
            }
        };
        _pill.Width = width;
        _pill.Height = height;

        _compactRoot.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(expand ? 180 : 260),
                Easing = fadeEase
            }
        };
        _compactRoot.Opacity = compactOpacity;

        _expandedRoot.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(expand ? 320 : 160),
                Delay = TimeSpan.FromMilliseconds(expand ? 90 : 0),
                Easing = fadeEase
            }
        };
        _expandedRoot.Opacity = expandedOpacity;

        _expandedShift.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(expand ? 420 : 220),
                Delay = TimeSpan.FromMilliseconds(expand ? 70 : 0),
                Easing = fadeEase
            }
        };
        _expandedShift.Y = expand ? 0 : 12;

        if (expand) AnimateSheen();
    }

    private void AnimateSheen()
    {
        _sheenShift.Transitions = null;
        _sheenShift.X = -180;
        _sheen.Transitions = null;
        _sheen.Opacity = 0;

        _sheenShift.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = TranslateTransform.XProperty,
                Duration = TimeSpan.FromMilliseconds(760),
                Easing = new CubicEaseOut()
            }
        };
        _sheen.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(180),
                Easing = new CubicEaseOut()
            }
        };

        _sheenShift.X = 420;
        _sheen.Opacity = 0.45;
        _sheenTimer.Stop();
        _sheenTimer.Start();
    }

    private static void AnimateOpacity(Visual element, double to, int milliseconds)
    {
        element.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(milliseconds),
                Easing = new CubicEaseOut()
            }
        };
        element.Opacity = to;
    }

    private void ScheduleCollapse(int milliseconds)
    {
        _collapseTimer.Stop();
        _collapseTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        if (milliseconds > 0) _collapseTimer.Start();
    }

    private void OnCollapseTimerTick(object? sender, EventArgs e)
    {
        _collapseTimer.Stop();
        if (_dragActive || _draggingOut) return;
        Collapse(force: true);
    }

    private void OnHoverWatchTick(object? sender, EventArgs e)
    {
        if (!IsVisible || _hiddenByGame || _manuallyHidden || _dragActive || _draggingOut) return;

        if (PlatformServices.Current.IsPointerButtonDown())
        {
            _lastPointerPress = DateTime.UtcNow;
            _suppressAutoExpand = true;
            _hoverTimer.Stop();
        }
        else if (_suppressAutoExpand && _hoverInside && !_expanded &&
                 DateTime.UtcNow - _lastPointerPress >= TimeSpan.FromMilliseconds(ClickCooldownMs))
        {
            // After a quick click, only allow hover-expand again once the cursor has
            // settled for the full dwell interval.
            _suppressAutoExpand = false;
            _hoverDwellStart = DateTime.UtcNow;
            _hoverAnchor = PlatformServices.Current.GetCursorPosition() ?? _hoverAnchor;
            if (_viewModel.AutoExpand && !IsCursorInsidePill()) _suppressAutoExpand = true;
            if (_viewModel.AutoExpand && _hoverInside && !_suppressAutoExpand) _hoverTimer.Start();
        }

        bool inside = IsCursorInsidePill();
        if (inside != _hoverInside)
        {
            if (inside) HandleHoverEnter();
            else HandleHoverLeave();
        }

        if (!_expanded || _dragActive || _draggingOut) return;

        if (inside)
        {
            if (_collapseTimer.IsEnabled) _collapseTimer.Stop();
        }
        else if (!_collapseTimer.IsEnabled)
        {
            int delay = _viewModel.HasShelfItems ? 1800 : _viewModel.AutoHideMs;
            if (delay > 0) ScheduleCollapse(delay);
        }
    }

    private bool IsCursorInsidePill()
    {
        if (_pill.Bounds.Width <= 0 || _pill.Bounds.Height <= 0) return false;

        Point? cursor = PlatformServices.Current.GetCursorPosition();
        if (cursor is null) return false;

        double scale = RenderScaling <= 0 ? 1 : RenderScaling;
        Point origin = _pill.TranslatePoint(new Point(0, 0), this) ?? new Point();
        double left = Position.X + origin.X * scale;
        double top = Position.Y + origin.Y * scale;
        double width = _pill.Bounds.Width * scale;
        double height = _pill.Bounds.Height * scale;
        return new Rect(left, top, width, height).Contains(cursor.Value);
    }

    private void HandleHoverEnter()
    {
        if (_hoverInside) return;
        _hoverInside = true;
        _hoverTimer.Stop();
        _dragLeaveTimer.Stop();
        _collapseTimer.Stop();

        bool recentClick = DateTime.UtcNow - _lastPointerPress < TimeSpan.FromMilliseconds(ClickCooldownMs);
        _suppressAutoExpand = recentClick;
        _hoverDwellStart = DateTime.UtcNow;
        _hoverAnchor = PlatformServices.Current.GetCursorPosition() ?? new Point();
        if (_viewModel.AutoExpand && !_expanded && !_hiddenByGame && !_suppressAutoExpand)
            _hoverTimer.Start();
    }

    private void OnHoverDwellTick(object? sender, EventArgs e)
    {
        if (!_hoverInside || !IsVisible || _hiddenByGame || _manuallyHidden || _expanded ||
            _dragActive || _draggingOut || _suppressAutoExpand || !_viewModel.AutoExpand)
        {
            _hoverTimer.Stop();
            return;
        }

        if (PlatformServices.Current.IsPointerButtonDown())
        {
            _lastPointerPress = DateTime.UtcNow;
            _suppressAutoExpand = true;
            _hoverTimer.Stop();
            return;
        }

        DateTime now = DateTime.UtcNow;
        if (now - _lastPointerPress < TimeSpan.FromMilliseconds(ClickCooldownMs))
        {
            _hoverDwellStart = now;
            _hoverAnchor = PlatformServices.Current.GetCursorPosition() ?? _hoverAnchor;
            return;
        }

        Point? cursor = PlatformServices.Current.GetCursorPosition();
        if (cursor is not null)
        {
            if (Math.Abs(cursor.Value.X - _hoverAnchor.X) > HoverMotionTolerance ||
                Math.Abs(cursor.Value.Y - _hoverAnchor.Y) > HoverMotionTolerance)
            {
                _hoverAnchor = cursor.Value;
                _hoverDwellStart = now;
                return;
            }
        }

        if (now - _hoverDwellStart >= TimeSpan.FromMilliseconds(HoverDwellMs))
        {
            _hoverTimer.Stop();
            Expand();
        }
    }

    private void HandleHoverLeave()
    {
        if (!_hoverInside) return;
        _hoverInside = false;
        _hoverTimer.Stop();
        if (_draggingOut || _dragActive) return;
        int delay = _viewModel.HasShelfItems ? 1800 : _viewModel.AutoHideMs;
        if (delay > 0) ScheduleCollapse(delay);
    }

    private void Root_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.Source is Visual source &&
            (source.FindAncestorOfType<Button>(includeSelf: true) is not null ||
             source.FindAncestorOfType<ItemsControl>(includeSelf: true) is not null))
            return;

        _lastPointerPress = DateTime.UtcNow;
        _collapseTimer.Stop();
        if (_expanded)
        {
            if (!_viewModel.HasShelfItems && !_dragActive) Collapse(force: true);
            return;
        }

        // Quick click on the collapsed capsule should not expand it.
        // Expansion happens only after the hover dwell timer elapses.
        _suppressAutoExpand = true;
        _hoverTimer.Stop();
        _hoverDwellStart = DateTime.UtcNow;
    }

    private void Pill_PointerEntered(object? sender, PointerEventArgs e) => HandleHoverEnter();

    private void Pill_PointerExited(object? sender, PointerEventArgs e)
    {
        if (IsCursorInsidePill()) return;
        HandleHoverLeave();
    }

    private void SetClickThrough(bool enabled)
    {
        PlatformServices.Current.SetClickThrough(this, enabled);
    }

    private void UpdateAudioActivity()
        => _waveform.RenderEnabled = _expanded && !_hiddenByGame && !_manuallyHidden && _viewModel.HasMusic;

    private void SetSuspended(bool suspended)
    {
        _viewModel.SetSuspended(suspended);
        UpdateAudioActivity();
        SuspendedChanged?.Invoke(suspended);
        if (suspended)
        {
            _hoverWatchTimer.Stop();
            _hoverTimer.Stop();
            _collapseTimer.Stop();
        }
        else if (IsVisible)
        {
            _hoverWatchTimer.Start();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IslandViewModel.HasMusic)) UpdateAudioActivity();
    }

    private void OnGameWatchTick(object? sender, EventArgs e)
    {
        bool hide = _viewModel.HideInGames && PlatformServices.Current.IsForegroundFullscreen(this);
        if (hide == _hiddenByGame) return;

        _hiddenByGame = hide;
        if (hide)
        {
            _hoverInside = false;
            SetSuspended(true);
            Collapse(force: true);
            if (IsVisible) Hide();
            return;
        }

        if (_manuallyHidden) return;
        Show();
        PositionAtTopCenter();
        SetClickThrough(!_expanded);
        SetSuspended(false);
    }

    private void OnFadeOutRequested()
    {
        AnimateOpacity(_pill, 0, 400);
    }

    private void AmbientButton_Click(object? sender, RoutedEventArgs e)
        => _viewModel.AmbientColorEnabled = !_viewModel.AmbientColorEnabled;

    private void ClearShelf_Click(object? sender, RoutedEventArgs e)
    {
        _viewModel.ClearShelf();
        ScheduleCollapse(220);
    }

    private void CollapseButton_Click(object? sender, RoutedEventArgs e)
    {
        _suppressAutoExpand = true;
        _hoverTimer.Stop();
        Collapse(force: true);
    }

    private async void Previous_Click(object? sender, RoutedEventArgs e)
        => await _viewModel.Media.PreviousAsync();

    private async void PlayPause_Click(object? sender, RoutedEventArgs e)
        => await _viewModel.Media.TogglePlayPauseAsync();

    private async void Next_Click(object? sender, RoutedEventArgs e)
        => await _viewModel.Media.NextAsync();

    private void RemoveShelf_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is ShelfItem item)
            _viewModel.Remove(item);
    }

    private static string[]? GetDroppedFiles(DragEventArgs e)
    {
        IEnumerable<IStorageItem>? items = e.DataTransfer.TryGetFiles();
        if (items is null) return null;

        string[] paths = items
            .Select(item => item.TryGetLocalPath())
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .ToArray()!;
        return paths.Length == 0 ? null : paths;
    }

    private void Root_DragEnter(object? sender, DragEventArgs e)
    {
        string[]? files = GetDroppedFiles(e);
        if (files is null || files.Length == 0) return;
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;

        _dragActive = true;
        _suppressAutoExpand = false;
        _dragLeaveTimer.Stop();
        _collapseTimer.Stop();
        AnimateOpacity(_dropOutline, 0.85, 180);
        Expand();
    }

    private void Root_DragOver(object? sender, DragEventArgs e)
    {
        string[]? files = GetDroppedFiles(e);
        if (files is null || files.Length == 0) return;
        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
        _dragLeaveTimer.Stop();
        _dragActive = true;
    }

    private void Root_DragLeave(object? sender, DragEventArgs e)
    {
        if (!_dragActive) return;
        _dragLeaveTimer.Stop();
        _dragLeaveTimer.Start();
    }

    private void Root_Drop(object? sender, DragEventArgs e)
    {
        string[]? files = GetDroppedFiles(e);
        if (files is null || files.Length == 0) return;
        e.Handled = true;

        _viewModel.AddFiles(files);
        _dragActive = false;
        _dragLeaveTimer.Stop();
        AnimateOpacity(_dropOutline, 0, 220);
        ScheduleCollapse(_viewModel.HasShelfItems ? 2500 : 220);
    }

    private void Chip_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.Source is Visual source &&
            source.FindAncestorOfType<Button>(includeSelf: true) is not null)
            return;

        _dragCandidate = (sender as Control)?.DataContext as ShelfItem;
        _dragOrigin = e.GetPosition(this);
        if (sender is IInputElement element) e.Pointer.Capture(element);
    }

    private async void Chip_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragCandidate is null || _draggingOut ||
            !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        Point current = e.GetPosition(this);
        if (Math.Abs(current.X - _dragOrigin.X) < 6 && Math.Abs(current.Y - _dragOrigin.Y) < 6)
            return;

        ShelfItem item = _dragCandidate;
        _dragCandidate = null;
        _draggingOut = true;
        _collapseTimer.Stop();
        e.Pointer.Capture(null);

        try
        {
            IStorageItem? storage = item.IsFolder
                ? await StorageProvider.TryGetFolderFromPathAsync(item.Path)
                : await StorageProvider.TryGetFileFromPathAsync(item.Path);
            if (storage is null) return;

            var transfer = new DataTransfer();
            transfer.Add(DataTransferItem.CreateFile(storage));
            DragDropEffects effect = await DragDrop.DoDragDropAsync(
                e, transfer, DragDropEffects.Copy | DragDropEffects.Move);
            if (effect != DragDropEffects.None) _viewModel.Remove(item);
        }
        catch
        {
        }
        finally
        {
            _draggingOut = false;
            ScheduleCollapse(_viewModel.HasShelfItems ? 1800 : 220);
        }
    }

    private void Chip_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragCandidate = null;
        e.Pointer.Capture(null);
    }

    public void ToggleVisibility()
    {
        if (IsVisible)
        {
            _manuallyHidden = true;
            SetSuspended(true);
            Hide();
            return;
        }

        _manuallyHidden = false;
        _hiddenByGame = false;
        Show();
        PositionAtTopCenter();
        _suppressAutoExpand = false;
        SetClickThrough(!_expanded);
        SetSuspended(false);
        Expand();
    }

    public void Exit()
    {
        _exitRequested = true;
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
        else
            Close();
    }

    private void Cleanup()
    {
        if (_cleanedUp) return;
        _cleanedUp = true;

        _hoverTimer.Stop();
        _hoverWatchTimer.Stop();
        _collapseTimer.Stop();
        _dragLeaveTimer.Stop();
        _gameWatchTimer.Stop();
        _sheenTimer.Stop();
        UpdateManager.FadeOutRequested -= OnFadeOutRequested;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.Dispose();
    }
}
