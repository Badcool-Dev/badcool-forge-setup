using System.IO;
using System.Windows;
using System.Windows.Threading;
using BadcoolForge.Setup.Core;

namespace BadcoolForge.Setup;

public partial class App : Application
{
    /// <summary>Set by <c>--selfcheck &lt;folder&gt;</c>: the window drives itself and writes screenshots and a report there.</summary>
    internal static string? SelfCheckFolder { get; private set; }

    /// <summary>Set by <c>--loadout &lt;file.forge.json&gt;</c>: those picks are loaded at start (D-013).</summary>
    internal static string? StartupLoadout { get; private set; }

    /// <summary>Everything the command line asked for, including unattended mode (D-024).</summary>
    internal static StartOptions Options { get; private set; } = StartOptions.None;

    protected override void OnStartup(StartupEventArgs e)
    {
        Options = StartOptions.Parse(e.Args);
        if (Options.SelfCheck is { } check)
        {
            SelfCheckFolder = Path.GetFullPath(check);
            Directory.CreateDirectory(SelfCheckFolder);
        }

        if (Options.Loadout is { } loadout)
        {
            StartupLoadout = Path.GetFullPath(loadout);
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
            Shutdown(ExitCodes.Crashed);
            return;
        }

        if (Options.Unattended && Options.Exit)
        {
            // An unattended run has nobody to read a pop-up: close with the crash code for the script.
            Shutdown(ExitCodes.Crashed);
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
