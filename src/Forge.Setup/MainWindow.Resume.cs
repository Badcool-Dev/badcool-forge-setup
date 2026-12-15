using System.Diagnostics;
using System.IO;
using System.Windows;
using BadcoolForge.Setup.Core;
using Microsoft.Win32;

namespace BadcoolForge.Setup;

/// <summary>
/// 0.4 (D-023): resume after reboot, and installing winget when a PC doesn't have it.
/// </summary>
public partial class MainWindow
{
    private const string RunOnceKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce";
    private const string RunOnceName = "BadcoolForgeSetup";
    private static readonly Uri GetWinget = new("https://aka.ms/getwinget");
    private ResumeState? resumeState;
    private System.Windows.Threading.DispatcherTimer? resumeTimer;
    private int resumeSecondsLeft;
    private string countdownVerb = "Carrying on";

    /// <summary>True while the "carrying on in N s" countdown is showing (the self-check shows it without letting it fire).</summary>
    internal bool ResumeCountdownShown { get; private set; }

    internal string ResumeFile => paths.Resume;

    /// <summary>Real runs only: saves what's left and asks Windows to open Forge once at the next sign-in.</summary>
    private void BeginResume(IEnumerable<AppEntry> pickedApps, IEnumerable<TweakEntry> pickedTweaks, IEnumerable<BloatEntry> remove, bool upgradeAll)
    {
        if (testMode || mode is not SetupMode m || App.SelfCheckFolder is not null)
        {
            return;
        }

        resumeState = new ResumeState
        {
            Mode = ModeKeys.Of(m),
            Apps = pickedApps.Where(a => !a.Id.Contains(':')).Select(a => a.Id).ToList(),
            Settings = pickedTweaks.Select(t => t.Id).ToList(),
            Remove = remove.Select(b => b.Id).ToList(),
            UpgradeAll = upgradeAll,
            Started = DateTimeOffset.Now,
        };
        try
        {
            resumeState.Save(paths.Resume);
            SetRunOnce(true);
        }
        catch (Exception ex)
        {
            log.Write("Couldn't set up resume after restart: " + ex.Message);
        }
    }

    private void ResumeItemFinished(PlanItem item)
    {
        if (resumeState is null)
        {
            return;
        }

        resumeState.Finished(item);
        try
        {
            resumeState.Save(paths.Resume);
        }
        catch
        {
            // Best effort; the worst case is offering an item that already finished.
        }
    }

    private void EndResume()
    {
        resumeState = null;
        try
        {
            ResumeState.Clear(paths.Resume);
            SetRunOnce(false);
        }
        catch (Exception ex)
        {
            log.Write("Couldn't clear the resume note: " + ex.Message);
        }
    }

    private static void SetRunOnce(bool on)
    {
        if (Environment.ProcessPath is not { } exe || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        using var key = Registry.LocalMachine.CreateSubKey(RunOnceKey, writable: true);
        if (on)
        {
            key.SetValue(RunOnceName, $"\"{exe}\" --resume", RegistryValueKind.String);
        }
        else
        {
            key.DeleteValue(RunOnceName, throwOnMissingValue: false);
        }
    }

    /// <summary>At start: a run that didn't finish is put back on the run step, ticked. It never installs by itself.</summary>
    internal async Task<bool> CheckResumeAsync()
    {
        var state = ResumeState.Load(paths.Resume);
        if (state is null)
        {
            return false;
        }

        if (state.IsStale(DateTimeOffset.Now) || state.IsEmpty || state.ModeValue is not SetupMode m)
        {
            log.Write("An old unfinished run was found and dropped: it's more than 3 days old or had nothing left.");
            EndResume();
            return false;
        }

        try
        {
            SetRunOnce(false);
        }
        catch
        {
            // Not fatal: it's set again when the run starts.
        }

        ChooseMode(m);
        PickOnly(state.Apps, state.Settings);
        UpgradeAllBox.IsChecked = state.UpgradeAll;
        RestoreBox.IsChecked = false;
        await RefreshBloatAsync();
        foreach (var b in bloat)
        {
            b.IsChecked = state.Remove.Contains(b.Entry.Id);
        }

        furthest = RunStep;
        GoTo(RunStep);
        ResumeChip.Visibility = Visibility.Visible;
        log.Write($"Forge stopped before it finished (a restart?). Carrying on with the {plan.Count} item(s) left in 10 seconds. Esc or any click stops the countdown.");
        StartResumeCountdown();
        return true;
    }

    /// <summary>After a restart Forge carries on by itself (owner's choice), after 10 seconds anyone at the PC can stop.</summary>
    private void StartResumeCountdown(string verb = "Carrying on", string startedLog = "Carrying on after the restart.")
    {
        countdownVerb = verb;
        resumeSecondsLeft = 10;
        ResumeCountdownShown = true;
        ShowResumeCountdown();
        if (App.SelfCheckFolder is not null)
        {
            return; // The self-check shows the countdown but never lets it install anything.
        }

        resumeTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        resumeTimer.Tick += async (_, _) =>
        {
            resumeSecondsLeft--;
            if (resumeSecondsLeft > 0)
            {
                ShowResumeCountdown();
                return;
            }

            CancelResumeCountdown(quiet: true);
            if (step == RunStep && !running && plan.Count > 0)
            {
                log.Write(startedLog);
                await RunAsync(automatic: true);
            }
        };
        resumeTimer.Start();
    }

    private void ShowResumeCountdown()
    {
        NextButton.Content = $"Forge it ({resumeSecondsLeft})";
        ResumeCountdownText.Text = $"{countdownVerb} in {resumeSecondsLeft} s. Esc or a click stops it.";
        ResumeCountdownText.Visibility = Visibility.Visible;
    }

    /// <summary>Stops the countdown and leaves the choice to the person: Esc, a click, Back, a step, Test mode.</summary>
    internal void CancelResumeCountdown(bool quiet = false)
    {
        if (!ResumeCountdownShown)
        {
            return;
        }

        resumeTimer?.Stop();
        resumeTimer = null;
        ResumeCountdownShown = false;
        ResumeCountdownText.Visibility = Visibility.Collapsed;
        if (!quiet)
        {
            unattended = false; // a person took over: the window stays open for them
            log.Write("Countdown stopped. Press Forge it when you're ready.");
        }

        UpdateButtons();
    }

    private async void OnInstallWinget(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this,
                "winget (Microsoft's App Installer) isn't working on this PC.\n\nDownload it from Microsoft (aka.ms/getwinget, about 25 MB) and install it now?",
                "Install winget", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        InstallWingetButton.IsEnabled = false;
        var file = Path.Combine(Path.GetTempPath(), $"forge-winget-{Guid.NewGuid():N}.msixbundle");
        try
        {
            InstallWingetText.Text = "Downloading winget...";
            await using (var source = await Http.GetStreamAsync(GetWinget))
            await using (var target = File.Create(file))
            {
                await source.CopyToAsync(target);
            }

            InstallWingetText.Text = "Installing winget...";
            var ps = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            var output = new List<string>();
            var code = await processes.RunAsync(ps, ["-NoProfile", "-NonInteractive", "-Command", $"Add-AppxPackage -Path '{file}' -ErrorAction Stop"],
                l => { lock (output) { output.Add(l); } }, CancellationToken.None);
            log.Write(code == 0 ? "winget installed." : "winget couldn't be installed: " + string.Join(" ", output).Trim());
        }
        catch (Exception ex)
        {
            log.Write("winget couldn't be downloaded or installed: " + ex.Message + " The Microsoft Store has it as App Installer.");
            try
            {
                Process.Start(new ProcessStartInfo("ms-windows-store://pdp/?productid=9NBLGGH4NNS1") { UseShellExecute = true });
            }
            catch
            {
                // No Store on this PC.
            }
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch
            {
                // Temp file.
            }

            InstallWingetButton.IsEnabled = true;
            InstallWingetText.Text = "Install winget";
        }

        await CheckWingetAsync();
    }
}
