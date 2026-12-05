using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace BadcoolForge.Setup;

public partial class App : Application
{
    /// <summary>Set by <c>--selfcheck &lt;folder&gt;</c>: the window drives itself and writes screenshots and a report there.</summary>
    internal static string? SelfCheckFolder { get; private set; }

    /// <summary>Set by <c>--loadout &lt;file.forge.json&gt;</c>: those picks are loaded at start (D-013).</summary>
    internal static string? StartupLoadout { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        var args = e.Args;
        var i = Array.FindIndex(args, a => a.Equals("--selfcheck", StringComparison.OrdinalIgnoreCase));
        if (i >= 0)
        {
            SelfCheckFolder = Path.GetFullPath(i + 1 < args.Length ? args[i + 1] : "selfcheck");
            Directory.CreateDirectory(SelfCheckFolder);
        }

        var l = Array.FindIndex(args, x => x.Equals("--loadout", StringComparison.OrdinalIgnoreCase));
        if (l >= 0 && l + 1 < args.Length)
        {
            StartupLoadout = Path.GetFullPath(args[l + 1]);
        }

        DispatcherUnhandledException += OnUnhandled;
        base.OnStartup(e);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (SelfCheckFolder is { } folder)
        {
            // No pop-ups in a self-check: nobody is there to click them.
            File.WriteAllText(Path.Combine(folder, "crash.txt"), e.Exception.ToString());
            Shutdown(3);
            return;
        }

        MessageBox.Show(
            "Something went wrong that Forge Setup didn't expect:\n\n" + e.Exception.Message +
            "\n\nNothing else will run. The log folder is C:\\ProgramData\\BadcoolForge\\Setup\\Logs.",
            "Badcool Forge Setup",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}
