using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Pill.Installer;

public partial class MainWindow : Window
{
    private bool _confirmingUninstall;
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        PathText.Text = Installer.AppDirectory;
        VersionText.Text = "Version " + Installer.Version;
        Opened += OnOpened;
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        IntPtr hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (hwnd != IntPtr.Zero) WindowEffects.Apply(hwnd);
    }

    private async void InstallButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;
        SetBusy(true);
        StatusText.Text = "Installing…";
        var progress = new Progress<double>(value => Progress.Value = value);
        try
        {
            await Task.Run(() => Installer.Install(true, progress));
            Progress.Value = 1;
            StatusText.Text = "Installed. Pill is starting.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Failed: " + ex.Message;
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void UninstallButton_Click(object? sender, RoutedEventArgs e)
    {
        if (_busy) return;

        // The first click only asks for confirmation inline, the second one
        // removes the installation.
        if (!_confirmingUninstall)
        {
            _confirmingUninstall = true;
            InstallButton.IsVisible = false;
            CancelButton.IsVisible = true;
            UninstallButton.Content = "Yes, uninstall";
            StatusText.Text = "Uninstall Pill? Settings will be kept.";
            return;
        }

        SetBusy(true);
        StatusText.Text = "Uninstalling…";
        var progress = new Progress<double>(value => Progress.Value = value);
        try
        {
            await Task.Run(() => Installer.Uninstall(progress));
            Progress.Value = 1;
            StatusText.Text = "Uninstalled. Files will be removed after exit.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Failed: " + ex.Message;
        }
        finally
        {
            _confirmingUninstall = false;
            InstallButton.IsVisible = true;
            CancelButton.IsVisible = false;
            UninstallButton.Content = "Uninstall";
            SetBusy(false);
        }
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        _confirmingUninstall = false;
        InstallButton.IsVisible = true;
        CancelButton.IsVisible = false;
        UninstallButton.Content = "Uninstall";
        StatusText.Text = "Ready";
    }

    private void CloseButton_Click(object? sender, RoutedEventArgs e) => Close();

    private void SetBusy(bool busy)
    {
        _busy = busy;
        InstallButton.IsEnabled = !busy;
        UninstallButton.IsEnabled = !busy;
        CancelButton.IsEnabled = !busy;
        CloseButton.IsEnabled = !busy;
    }
}
