using System.Windows;
using System.Windows.Threading;

namespace BadcoolForge.Setup;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandled;
        base.OnStartup(e);
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            "Something went wrong that Forge Setup didn't expect:\n\n" + e.Exception.Message +
            "\n\nNothing else will run. The log folder is C:\\ProgramData\\BadcoolForge\\Setup\\Logs.",
            "Badcool Forge Setup",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }
}
