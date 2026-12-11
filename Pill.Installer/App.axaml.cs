using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Pill.Installer;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }

        string[] args = desktop.Args ?? Array.Empty<string>();
        if (args.Length > 0 && args[0] == "--install")
        {
            Installer.Install(!args.Contains("--no-start"), null);
            desktop.Shutdown();
            return;
        }

        if (args.Length > 0 && args[0] == "--uninstall")
        {
            Installer.Uninstall(null);
            desktop.Shutdown();
            return;
        }

        var window = new MainWindow();
        desktop.MainWindow = window;
        window.Show();
    }
}
