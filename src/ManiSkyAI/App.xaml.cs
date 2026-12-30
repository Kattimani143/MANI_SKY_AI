using System.Windows;
using ManiSkyAI.Automation;
using ManiSkyAI.Core.Services;
using ManiSkyAI.Services;

namespace ManiSkyAI;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        Win32Native.EnableDpiAwareness();
        base.OnStartup(e);

        var settings = new SettingsService().Load();
        ThemeService.Apply(settings.Theme);

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(
                SafetyGuard.RedactSecrets(args.Exception.Message),
                "MANI SKY AI Error",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            args.Handled = true;
        };
    }
}
