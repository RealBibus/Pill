using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Pill.Avalonia.Platform;
using Pill.Avalonia.Services;
using Pill.Avalonia.ViewModels;

namespace Pill.Avalonia.Views;

public partial class TrayMenuWindow : Window
{
    private static readonly Color DefaultAccent = Color.FromRgb(0x5B, 0x8C, 0xFF);
    private static readonly IBrush ActiveText = new SolidColorBrush(Color.FromArgb(255, 12, 16, 28));
    private static readonly IBrush IdleText = new SolidColorBrush(Color.FromArgb(242, 255, 255, 255));

    private readonly IslandViewModel _viewModel;
    private readonly MainWindow _mainWindow;
    private readonly DispatcherTimer _outsideTimer;
    private readonly DispatcherTimer _weatherTimer;
    private readonly TranslateTransform _rootShift = new(0, 8);

    private Border _rootBorder = null!;
    private Border _ambientCard = null!;
    private Border _weatherCard = null!;
    private Border _systemCard = null!;
    private Border _updatesCard = null!;
    private Border _updateCard = null!;
    private Border _ambientHit = null!;
    private Border _checkUpdateHit = null!;
    private TextBlock _ambientValue = null!;
    private TextBlock _accentValue = null!;
    private TextBlock _weatherLocationText = null!;
    private TextBlock _weatherValueText = null!;
    private TextBlock _updateStatusValue = null!;
    private TextBlock _updateVersionText = null!;
    private TextBlock _updateNotesText = null!;
    private TextBox _weatherCityBox = null!;
    private TextBox _weatherCountryBox = null!;
    private ToggleButton _deviceLocationToggle = null!;
    private ToggleButton _autoStartToggle = null!;
    private ToggleButton _autoUpdateToggle = null!;
    private ToggleButton _hideInGamesToggle = null!;
    private ToggleButton _betaToggle = null!;
    private Button _celsiusButton = null!;
    private Button _fahrenheitButton = null!;
    private Button _detectLocationButton = null!;
    private Button _updateNowButton = null!;
    private Button _deferButton = null!;
    private ProgressBar _updateProgress = null!;

    private bool _initializing = true;
    private bool _effectsApplied;
    private bool _closing;
    private bool _checking;

    public TrayMenuWindow(IslandViewModel viewModel, MainWindow mainWindow)
    {
        _viewModel = viewModel;
        _mainWindow = mainWindow;
        InitializeComponent();
        DataContext = viewModel;
        ResolveControls();

        _outsideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _outsideTimer.Tick += OnOutsideTimerTick;

        _weatherTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _weatherTimer.Tick += OnWeatherTimerTick;

        _rootBorder.RenderTransform = _rootShift;
        InitializeState();
        WireEvents();

        Opened += OnOpened;
        Deactivated += Window_Deactivated;
        KeyDown += Window_KeyDown;
        Closed += OnClosed;
    }

    private void ResolveControls()
    {
        _rootBorder = this.FindControl<Border>("RootBorder")!;
        _ambientCard = this.FindControl<Border>("AmbientCard")!;
        _weatherCard = this.FindControl<Border>("WeatherCard")!;
        _systemCard = this.FindControl<Border>("SystemCard")!;
        _updatesCard = this.FindControl<Border>("UpdatesCard")!;
        _updateCard = this.FindControl<Border>("UpdateCard")!;
        _ambientHit = this.FindControl<Border>("AmbientHit")!;
        _checkUpdateHit = this.FindControl<Border>("CheckUpdateHit")!;
        _ambientValue = this.FindControl<TextBlock>("AmbientValue")!;
        _accentValue = this.FindControl<TextBlock>("AccentValue")!;
        _weatherLocationText = this.FindControl<TextBlock>("WeatherLocationText")!;
        _weatherValueText = this.FindControl<TextBlock>("WeatherValueText")!;
        _updateStatusValue = this.FindControl<TextBlock>("UpdateStatusValue")!;
        _updateVersionText = this.FindControl<TextBlock>("UpdateVersionText")!;
        _updateNotesText = this.FindControl<TextBlock>("UpdateNotesText")!;
        _weatherCityBox = this.FindControl<TextBox>("WeatherCityBox")!;
        _weatherCountryBox = this.FindControl<TextBox>("WeatherCountryBox")!;
        _deviceLocationToggle = this.FindControl<ToggleButton>("DeviceLocationToggle")!;
        _autoStartToggle = this.FindControl<ToggleButton>("AutoStartToggle")!;
        _autoUpdateToggle = this.FindControl<ToggleButton>("AutoUpdateToggle")!;
        _hideInGamesToggle = this.FindControl<ToggleButton>("HideInGamesToggle")!;
        _betaToggle = this.FindControl<ToggleButton>("BetaToggle")!;
        _celsiusButton = this.FindControl<Button>("CelsiusButton")!;
        _fahrenheitButton = this.FindControl<Button>("FahrenheitButton")!;
        _detectLocationButton = this.FindControl<Button>("DetectLocationButton")!;
        _updateNowButton = this.FindControl<Button>("UpdateNowButton")!;
        _deferButton = this.FindControl<Button>("DeferButton")!;
        _updateProgress = this.FindControl<ProgressBar>("UpdateProgress")!;
    }

    private void InitializeState()
    {
        _autoStartToggle.IsChecked = _viewModel.AutoStart;
        _autoUpdateToggle.IsChecked = _viewModel.AutoUpdate;
        _betaToggle.IsChecked = _viewModel.UpdateChannel == "beta";
        _hideInGamesToggle.IsChecked = _viewModel.HideInGames;
        _weatherCityBox.Text = _viewModel.WeatherCity;
        _weatherCountryBox.Text = _viewModel.WeatherCountry;
        _deviceLocationToggle.IsChecked = _viewModel.UseDeviceLocation;
        RefreshAccent();
        UpdateUnitButtons();
        RefreshWeatherText();
        _initializing = false;
    }

    private void WireEvents()
    {
        _autoStartToggle.IsCheckedChanged += (_, _) =>
        {
            if (!_initializing) _viewModel.AutoStart = _autoStartToggle.IsChecked == true;
        };
        _autoUpdateToggle.IsCheckedChanged += (_, _) =>
        {
            if (!_initializing) _viewModel.AutoUpdate = _autoUpdateToggle.IsChecked == true;
        };
        _betaToggle.IsCheckedChanged += (_, _) =>
        {
            if (!_initializing) _viewModel.UpdateChannel = _betaToggle.IsChecked == true ? "beta" : "stable";
        };
        _hideInGamesToggle.IsCheckedChanged += (_, _) =>
        {
            if (!_initializing) _viewModel.HideInGames = _hideInGamesToggle.IsChecked == true;
        };
        _deviceLocationToggle.IsCheckedChanged += (_, _) =>
        {
            if (!_initializing) _viewModel.UseDeviceLocation = _deviceLocationToggle.IsChecked == true;
        };

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.Weather.PropertyChanged += OnWeatherPropertyChanged;

        UpdateManager.UpdateAvailable += OnUpdateAvailable;
        UpdateManager.StageProgress += OnStageProgress;
        UpdateManager.StageCompleted += OnStageCompleted;

        if (UpdateManager.Pending is not null) ShowUpdateCard(UpdateManager.Pending);
    }

    public void ShowNearTray()
    {
        _closing = false;
        _outsideTimer.Stop();
        _rootShift.X = 0;
        _rootShift.Y = 8;
        _rootBorder.Opacity = 0;

        Show();
        Activate();
        Focus();

        Dispatcher.UIThread.Post(() =>
        {
            PlaceAtCursor();
            PlayEntrance();
        }, DispatcherPriority.Loaded);
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        if (_effectsApplied) return;
        _effectsApplied = true;
        PlatformServices.Current.ApplyWindowEffects(this);
    }

    private void PlayEntrance()
    {
        _rootBorder.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(190),
                Easing = new CubicEaseOut()
            }
        };
        _rootShift.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(190),
                Easing = new CubicEaseOut()
            }
        };
        _rootBorder.Opacity = 1;
        _rootShift.Y = 0;

        AnimateCard(_ambientCard, 0);
        AnimateCard(_weatherCard, 30);
        AnimateCard(_systemCard, 60);
        AnimateCard(_updatesCard, 90);
    }

    private static void AnimateCard(Border card, int delayMs)
    {
        var shift = new TranslateTransform(0, 8);
        card.RenderTransform = shift;
        card.Opacity = 0;
        card.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(200),
                Delay = TimeSpan.FromMilliseconds(delayMs),
                Easing = new CubicEaseOut()
            }
        };
        shift.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(200),
                Delay = TimeSpan.FromMilliseconds(delayMs),
                Easing = new CubicEaseOut()
            }
        };
        card.Opacity = 1;
        shift.Y = 0;
    }

    private static void AnimateReveal(Border card, int delayMs)
    {
        var shift = new TranslateTransform(0, 6);
        card.RenderTransform = shift;
        card.Opacity = 0;
        card.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = OpacityProperty,
                Duration = TimeSpan.FromMilliseconds(180),
                Delay = TimeSpan.FromMilliseconds(delayMs),
                Easing = new CubicEaseOut()
            }
        };
        shift.Transitions = new Transitions
        {
            new DoubleTransition
            {
                Property = TranslateTransform.YProperty,
                Duration = TimeSpan.FromMilliseconds(180),
                Delay = TimeSpan.FromMilliseconds(delayMs),
                Easing = new CubicEaseOut()
            }
        };
        card.Opacity = 1;
        shift.Y = 0;
    }

    private void PlaceAtCursor()
    {
        Point? cursor = PlatformServices.Current.GetCursorPosition();
        Screen? screen = cursor is null
            ? Screens.Primary
            : Screens.ScreenFromPoint(new PixelPoint((int)cursor.Value.X, (int)cursor.Value.Y)) ?? Screens.Primary;
        if (screen is null) return;

        PixelRect area = screen.WorkingArea;
        double scale = RenderScaling <= 0 ? 1 : RenderScaling;
        int width = (int)Math.Round(Bounds.Width * scale);
        int height = (int)Math.Round(Bounds.Height * scale);

        int x;
        int y;
        if (cursor is null)
        {
            x = area.X + area.Width - width - 12;
            y = area.Y + area.Height - height - 12;
        }
        else
        {
            x = (int)cursor.Value.X - width;
            y = (int)cursor.Value.Y - height;
        }

        int maxX = Math.Max(area.X, area.X + area.Width - width);
        int maxY = Math.Max(area.Y, area.Y + area.Height - height);
        Position = new PixelPoint(
            Math.Clamp(x, area.X, maxX),
            Math.Clamp(y, area.Y, maxY));
    }

    private void RefreshAccent()
    {
        Color accent = SafeAccent(_viewModel.AmbientColor);
        _accentValue.Text = $"#{accent.R:X2}{accent.G:X2}{accent.B:X2}";
        _ambientValue.Text = _viewModel.AmbientColorEnabled ? "On" : "Off";
        UpdateUnitButtons();
    }

    private Color SafeAccent(Color color)
    {
        if (!_viewModel.AmbientColorEnabled) return DefaultAccent;

        double r = color.R / 255d;
        double g = color.G / 255d;
        double b = color.B / 255d;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double lightness = (max + min) / 2d;
        double saturation = max - min < 0.0001
            ? 0d
            : (max - min) / (1d - Math.Abs(2d * lightness - 1d));

        if (saturation < 0.35 || lightness < 0.22 || lightness > 0.78) return DefaultAccent;
        return color;
    }

    private void RefreshWeatherText()
    {
        _weatherValueText.Text = _viewModel.Weather.Temperature + " " + _viewModel.Weather.Condition;
        string name = _viewModel.Weather.LocationName;
        _weatherLocationText.Text = string.IsNullOrWhiteSpace(name)
            ? _viewModel.Weather.LocationStatus
            : name;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IslandViewModel.AmbientColor) or nameof(IslandViewModel.AmbientColorEnabled))
        {
            RefreshAccent();
        }
        else if (e.PropertyName == nameof(IslandViewModel.AutoStart))
        {
            _autoStartToggle.IsChecked = _viewModel.AutoStart;
        }
        else if (e.PropertyName == nameof(IslandViewModel.AutoUpdate))
        {
            _autoUpdateToggle.IsChecked = _viewModel.AutoUpdate;
        }
        else if (e.PropertyName == nameof(IslandViewModel.UpdateChannel))
        {
            _betaToggle.IsChecked = _viewModel.UpdateChannel == "beta";
        }
        else if (e.PropertyName == nameof(IslandViewModel.HideInGames))
        {
            _hideInGamesToggle.IsChecked = _viewModel.HideInGames;
        }
        else if (e.PropertyName == nameof(IslandViewModel.WeatherUnit))
        {
            UpdateUnitButtons();
        }
        else if (e.PropertyName is nameof(IslandViewModel.WeatherCity) or nameof(IslandViewModel.WeatherCountry))
        {
            _initializing = true;
            if (!_weatherCityBox.IsFocused) _weatherCityBox.Text = _viewModel.WeatherCity;
            if (!_weatherCountryBox.IsFocused) _weatherCountryBox.Text = _viewModel.WeatherCountry;
            _initializing = false;
        }
    }

    private void OnWeatherPropertyChanged(object? sender, PropertyChangedEventArgs e)
        => Dispatcher.UIThread.Post(RefreshWeatherText);

    private void WeatherField_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_initializing) return;
        if (ReferenceEquals(sender, _weatherCityBox))
            _viewModel.WeatherCity = _weatherCityBox.Text ?? "";
        else
            _viewModel.WeatherCountry = _weatherCountryBox.Text ?? "";

        _weatherTimer.Stop();
        _weatherTimer.Start();
    }

    private void OnWeatherTimerTick(object? sender, EventArgs e)
    {
        _weatherTimer.Stop();
        _viewModel.Weather.Reload();
    }

    private void UnitButton_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.Tag is string unit)
            _viewModel.WeatherUnit = unit;
        UpdateUnitButtons();
    }

    private void UpdateUnitButtons()
    {
        bool celsius = _viewModel.WeatherUnit != "F";
        _celsiusButton.Background = celsius ? _viewModel.AccentBrush : Brushes.Transparent;
        _fahrenheitButton.Background = celsius ? Brushes.Transparent : _viewModel.AccentBrush;
        _celsiusButton.Foreground = celsius ? ActiveText : IdleText;
        _fahrenheitButton.Foreground = celsius ? IdleText : ActiveText;
    }

    private async void DetectLocationButton_Click(object? sender, RoutedEventArgs e)
    {
        _detectLocationButton.IsEnabled = false;
        _weatherLocationText.Text = "Requesting location…";
        bool found = await _viewModel.Weather.RequestDeviceLocationAsync();
        _weatherLocationText.Text = found ? "Location updated" : "Location unavailable";
        _detectLocationButton.IsEnabled = true;
    }

    private void AmbientHit_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        _viewModel.AmbientColorEnabled = !_viewModel.AmbientColorEnabled;
    }

    private void ResetAccentButton_Click(object? sender, RoutedEventArgs e)
        => _viewModel.AmbientColorEnabled = false;

    private void ShowHideButton_Click(object? sender, RoutedEventArgs e)
    {
        _mainWindow.ToggleVisibility();
        HideMenu();
    }

    private void ClearShelfButton_Click(object? sender, RoutedEventArgs e) => _viewModel.ClearShelf();

    private void QuitButton_Click(object? sender, RoutedEventArgs e)
    {
        _closing = true;
        _mainWindow.Exit();
    }

    private async void CheckUpdateHit_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (_checking) return;

        if (!UpdateManager.UpdatesEnabled)
        {
            _updateStatusValue.Text = "Only in installed builds";
            return;
        }

        _checking = true;
        _updateStatusValue.Text = "Checking…";
        bool found = await _viewModel.CheckForUpdatesAsync();
        if (!found) _updateStatusValue.Text = "Up to date";
        else if (UpdateManager.IsStaged) _updateStatusValue.Text = "Ready · installs on shutdown";
        _checking = false;
    }

    private void OnUpdateAvailable(UpdateInfo info)
        => Dispatcher.UIThread.Post(() => ShowUpdateCard(info));

    private void OnStageProgress(double value)
        => Dispatcher.UIThread.Post(() => _updateProgress.Value = value);

    private void OnStageCompleted() => Dispatcher.UIThread.Post(() =>
    {
        _updateProgress.Value = 1;
        _updateStatusValue.Text = "Ready · installs on shutdown";
        _updateNotesText.Text = "The update is downloaded. It will be installed automatically when you exit Pill.";
    });

    private void ShowUpdateCard(UpdateInfo info)
    {
        _updateVersionText.Text = "Version " + info.Manifest.Version;
        _updateNotesText.Text = string.IsNullOrWhiteSpace(info.Manifest.ReleaseNotes)
            ? "No release notes."
            : UpdateService.PlainNotes(info.Manifest.ReleaseNotes);
        _updateStatusValue.Text = UpdateManager.IsStaged
            ? "Ready · installs on shutdown"
            : "Downloading in background…";
        _updateCard.IsVisible = true;
        AnimateReveal(_updateCard, 120);
    }

    private async void UpdateNowButton_Click(object? sender, RoutedEventArgs e)
    {
        _updateNowButton.IsEnabled = false;
        _deferButton.IsEnabled = false;
        _updateStatusValue.Text = "Downloading…";
        try
        {
            await UpdateManager.StagePendingAsync();
            await UpdateManager.RestartWithVeilAsync();
        }
        catch
        {
            _updateStatusValue.Text = "Failed";
            _updateNowButton.IsEnabled = true;
            _deferButton.IsEnabled = true;
        }
    }

    private async void DeferButton_Click(object? sender, RoutedEventArgs e)
    {
        _updateNowButton.IsEnabled = false;
        _deferButton.IsEnabled = false;
        _updateStatusValue.Text = "Downloading…";
        try
        {
            await UpdateManager.StagePendingAsync();
            UpdateManager.MarkDeferred();
            _updateStatusValue.Text = "On shutdown";
        }
        catch
        {
            _updateStatusValue.Text = "Failed";
            _updateNowButton.IsEnabled = true;
            _deferButton.IsEnabled = true;
        }
    }

    private void Window_Deactivated(object? sender, EventArgs e) => ScheduleOutsideClose();

    private void ScheduleOutsideClose()
    {
        if (_closing) return;
        _outsideTimer.Stop();
        _outsideTimer.Start();
    }

    private void OnOutsideTimerTick(object? sender, EventArgs e)
    {
        _outsideTimer.Stop();
        if (!_closing && IsVisible) HideMenu();
    }

    private void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        HideMenu();
    }

    private void HideMenu()
    {
        _outsideTimer.Stop();
        _weatherTimer.Stop();
        Hide();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _closing = true;
        _outsideTimer.Stop();
        _weatherTimer.Stop();
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.Weather.PropertyChanged -= OnWeatherPropertyChanged;
        UpdateManager.UpdateAvailable -= OnUpdateAvailable;
        UpdateManager.StageProgress -= OnStageProgress;
        UpdateManager.StageCompleted -= OnStageCompleted;
    }
}
