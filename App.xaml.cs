using System.Windows;
using Rdr2ModManager.Services;

namespace Rdr2ModManager;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        var config = ConfigService.Load();
        var theme = config.Theme;
        ThemeService.Apply(string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase)
            ? AppTheme.Light
            : AppTheme.Dark);
        Loc.Apply(config.Language);

        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            DialogWindow.Info(Current.MainWindow, Loc.T("出错了"), args.Exception.Message);
            args.Handled = true;
        };
    }
}
