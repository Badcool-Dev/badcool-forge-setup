using System.Diagnostics;
using System.IO;
using System.Windows;
using BadcoolForge.Setup.Core;

namespace BadcoolForge.Setup;

/// <summary>
/// Unattended mode for IT (0.5, D-024) and the hand-over report written after every run (D-025).
/// </summary>
public partial class MainWindow
{
    /// <summary>True while this run was started from the command line and nobody has taken over.</summary>
    private bool unattended;

    /// <summary>The newest hand-over report on this PC, for the Open report button and the self-check.</summary>
    internal string? LastReportPath { get; private set; }

    /// <summary>At start: report command-line problems. Returns false when Forge should stop here.</summary>
    private bool CheckCommandLine()
    {
        var o = App.Options;
        foreach (var p in o.Problems)
        {
            log.Write("Command line: " + p);
        }

        if (o.Run && o.Problems.Count > 0)
        {
            log.Write("Nothing runs by itself because of the problem(s) above.");
            if (o.Exit)
            {
                ExitWith(ExitCodes.Refused);
                return false;
            }
        }

        return true;
    }

    /// <summary><c>--loadout x --run</c>: go to the run step and start after a countdown (or at once with --yes).</summary>
    private async Task StartUnattendedAsync(bool loaded)
    {
        var o = App.Options;
        if (!loaded)
        {
            log.Write("The loadout couldn't be used, so nothing runs by itself.");
            if (o.Exit)
            {
                ExitWith(ExitCodes.Refused);
            }

            return;
        }

        if (o.Test)
        {
            TestModeBox.IsChecked = true;
        }

        furthest = RunStep;
        GoTo(RunStep);
        if (plan.Count == 0)
        {
            log.Write("The loadout has nothing to run on this PC.");
            if (o.Exit)
            {
                ExitWith(ExitCodes.Refused);
            }

            return;
        }

        if (!SystemInfo.IsAdmin)
        {
            log.Write("Unattended run without administrator rights: installs for all users will fail.");
        }

        unattended = true;
        if (o.Yes)
        {
            log.Write($"Unattended run{(testMode ? " in Test mode" : "")}: starting now (--yes).");
            await RunAsync();
        }
        else
        {
            log.Write($"Unattended run{(testMode ? " in Test mode" : "")}: starting in 10 seconds. Esc or any click stops the countdown.");
            StartResumeCountdown("Starting", "Unattended run started.");
        }
    }

    /// <summary>After every run: write the report, then close if --exit asked for it.</summary>
    private void AfterRun(RunSummary s)
    {
        WriteReport(s);
        if (unattended && App.Options.Exit)
        {
            ExitWith(ExitCodes.For(s));
        }

        unattended = false;
    }

    private void WriteReport(RunSummary s)
    {
        LastReportPath = null;
        ReportButton.Visibility = Visibility.Collapsed;
        var notes = new List<string>();
        if (s.Stopped)
        {
            notes.Add("Setup was stopped before the plan finished.");
        }

        if (!SystemInfo.IsAdmin)
        {
            notes.Add("Forge didn't run as administrator, so installs for all users may be missing.");
        }

        if (s.SourceError is null && !wingetOk && plan.Any(r => r.Item.Kind is PlanItem.App or PlanItem.Upgrade))
        {
            notes.Add("winget wasn't working on this PC, so apps couldn't be installed.");
        }

        if (!testMode && s.ExplorerRestartSuggested)
        {
            notes.Add("Sign out and back in (or restart) so the taskbar and Start settings show.");
        }

        var report = new HandOverReport(
            Version,
            Environment.MachineName,
            SystemInfo.WindowsName(),
            SystemInfo.Account,
            ModeChipText.Text,
            testMode,
            unattended,
            new DateTimeOffset(runStarted),
            DateTimeOffset.Now,
            plan.Select(r => new ReportLine(r.Item.Kind, r.Title, r.State, r.Detail)).ToList(),
            notes);
        try
        {
            var file = Path.Combine(paths.Reports, report.FileName);
            LocalPath.Require(file);
            Directory.CreateDirectory(paths.Reports);
            File.WriteAllText(file, report.ToHtml());
            LastReportPath = file;
            ReportButton.Visibility = Visibility.Visible;
            log.Write($"Hand-over report: {file}");
        }
        catch (Exception ex)
        {
            log.Write("The hand-over report couldn't be saved: " + ex.Message);
        }
    }

    private void OnOpenReport(object sender, RoutedEventArgs e)
    {
        if (LastReportPath is not { } file || !File.Exists(file))
        {
            log.Write("No report to open yet.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo { FileName = file, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            log.Write("Couldn't open the report: " + ex.Message);
        }
    }

    private void ExitWith(int code)
    {
        log.Write($"Closing (--exit), exit code {code}.");
        Application.Current.Shutdown(code);
    }
}
