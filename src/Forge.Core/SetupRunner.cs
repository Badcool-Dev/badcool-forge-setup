namespace BadcoolForge.Setup.Core;

/// <summary>Starts a program and streams its output. Real on Windows, fake in tests.</summary>
public interface IProcessRunner
{
    Task<int> RunAsync(string file, IReadOnlyList<string> args, Action<string> onLine, CancellationToken ct);
}

public enum ItemState
{
    Waiting,
    Running,
    Done,
    AlreadyThere,
    WouldRun,
    Failed,
    Skipped,
}

/// <summary>One row of the run list: an app to install or a setting to change.</summary>
public sealed record PlanItem(string Kind, string Id, string Title)
{
    public const string App = "app";
    public const string Tweak = "tweak";
    public const string Restore = "restore";
    public const string Upgrade = "upgrade";
    public const string Remove = "remove";

    public static readonly PlanItem SourceCheck = new("WinGet", "source-check", "Source check");
    public static readonly PlanItem RestorePoint = new(Restore, "restore-point", "Restore point");
    public static readonly PlanItem UpgradeAll = new(Upgrade, "upgrade-all", "Update every other app");
}

/// <summary>Optional extra steps (D-016): a restore point first, and winget upgrade --all after the apps.</summary>
/// <param name="RestorePoint">Asks Windows for a restore point; returns whether it worked and a message.</param>
/// <param name="Remove">Built-in apps to remove after the settings (D-020).</param>
/// <param name="RemoveOne">Removes one of them; returns whether it worked and a message.</param>
public sealed record RunExtras(
    bool UpgradeAll,
    Func<Task<(bool Ok, string Message)>>? RestorePoint,
    IReadOnlyList<BloatEntry>? Remove = null,
    Func<BloatEntry, Task<(bool Ok, string Message)>>? RemoveOne = null)
{
    public static readonly RunExtras None = new(false, null);
}

public sealed record RunSummary(int Done, int AlreadyThere, int WouldRun, int Failed, int Skipped, bool ExplorerRestartSuggested)
{
    public bool Stopped { get; init; }
    public string? SourceError { get; init; }
}

/// <summary>
/// Runs the plan in order: apps first (one winget install at a time, installers fight otherwise),
/// then Windows settings. Test mode runs nothing and writes nothing; it reports what it would do.
/// </summary>
public sealed class SetupRunner(IProcessRunner processes, TweakEngine tweaks, Action<string> log)
{
    /// <summary>
    /// How long to wait before trying again when winget.exe can't be started at all (D-027). The program
    /// never ran, so trying again can't install anything twice.
    /// </summary>
    public static readonly IReadOnlyList<TimeSpan> StartRetryWaits = [TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(10)];

    public event Action<PlanItem, ItemState, string>? ItemChanged;

    /// <summary>Absent for unattended runs. Never perform a repair without explicit consent.</summary>
    public Func<SourceRefresh, bool>? ConfirmSourceRefresh { get; init; }
    public TimeSpan SourceCommandTimeout { get; init; } = TimeSpan.FromSeconds(45);

    /// <summary>Arm restart recovery only after all checks have passed, never in Test mode.</summary>
    public event Action? BeforeChanges;

    /// <summary>Waits between tries. Tests replace it so they don't really wait.</summary>
    public Func<TimeSpan, Task> Wait { get; init; } = t => Task.Delay(t);

    public static IReadOnlyList<PlanItem> Plan(IEnumerable<AppEntry> apps, IEnumerable<TweakEntry> settings, RunExtras? extras = null)
    {
        extras ??= RunExtras.None;
        var plan = new List<PlanItem>();
        if (extras.RestorePoint is not null)
        {
            plan.Add(PlanItem.RestorePoint);
        }

        plan.AddRange(Winget.WingetItselfLast(apps).Select(a => new PlanItem(PlanItem.App, a.Id, a.Name)));
        if (extras.UpgradeAll)
        {
            plan.Add(PlanItem.UpgradeAll);
        }

        plan.AddRange(settings.Select(t => new PlanItem(PlanItem.Tweak, t.Id, t.Name)));
        plan.AddRange((extras.Remove ?? []).Select(b => new PlanItem(PlanItem.Remove, b.Id, "Remove " + b.Name)));
        return plan;
    }

    public async Task<RunSummary> RunAsync(
        IReadOnlyList<AppEntry> apps,
        IReadOnlyList<TweakEntry> settings,
        UndoJournal journal,
        Action saveJournal,
        Func<Task<IReadOnlySet<string>>> installedNow,
        bool testMode,
        CancellationToken ct,
        RunExtras? extras = null)
    {
        extras ??= RunExtras.None;
        int done = 0, already = 0, would = 0, failed = 0, skipped = 0;
        var explorer = false;
        log(testMode ? "Test mode: nothing will be installed or changed." : "Run started.");

        string? sourceError = null;
        if (!testMode)
        {
            var sources = new WingetSources(processes, log, SourceCommandTimeout, ConfirmSourceRefresh);
            try
            {
                sourceError = await sources.CheckAsync(apps, extras.UpgradeAll, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                log("Stopped while checking WinGet sources.");
            }

            if (sourceError is not null || ct.IsCancellationRequested)
            {
                if (sourceError is not null)
                {
                    failed++;
                    Report(PlanItem.SourceCheck, ItemState.Failed, sourceError);
                }

                foreach (var item in Plan(apps, settings, extras))
                {
                    skipped++;
                    Report(item, ItemState.Skipped, sourceError is null ? "Stopped before setup." : "Source check failed.");
                }

                return Finish();
            }

            BeforeChanges?.Invoke();
        }

        if (extras.RestorePoint is { } makeRestorePoint)
        {
            var item = PlanItem.RestorePoint;
            if (ct.IsCancellationRequested)
            {
                skipped++;
                Report(item, ItemState.Skipped, "Stopped before this one.");
            }
            else if (testMode)
            {
                would++;
                Report(item, ItemState.WouldRun, "Would ask Windows for a restore point.");
            }
            else
            {
                Report(item, ItemState.Running, "Asking Windows for a restore point...");
                (bool Ok, string Message) result;
                try
                {
                    result = await makeRestorePoint();
                }
                catch (Exception ex)
                {
                    result = (false, ex.Message);
                }

                // A missing restore point never blocks the run: every Forge setting has its own exact undo.
                if (result.Ok)
                {
                    done++;
                    Report(item, ItemState.Done, result.Message);
                }
                else
                {
                    skipped++;
                    Report(item, ItemState.Skipped, "No restore point: " + result.Message + " Settings still have their own undo.");
                }
            }
        }

        foreach (var app in Winget.WingetItselfLast(apps))
        {
            var item = new PlanItem(PlanItem.App, app.Id, app.Name);
            if (ct.IsCancellationRequested)
            {
                skipped++;
                Report(item, ItemState.Skipped, "Stopped before this one.");
                continue;
            }

            if (sourceError is not null)
            {
                skipped++;
                Report(item, ItemState.Skipped, "WinGet source unavailable.");
                continue;
            }

            var args = app.IsUpdate ? Winget.UpgradeArgs(app.Winget) : Winget.InstallArgs(app);
            if (testMode)
            {
                would++;
                Report(item, ItemState.WouldRun, "Would run: winget " + string.Join(' ', args));
                continue;
            }

            Report(item, ItemState.Running, app.IsUpdate ? $"Updating to {app.UpdateTo} with winget..." : "Installing with winget...");
            int code;
            try
            {
                code = await StartWingetAsync(args, line =>
                {
                    if (Winget.IsWorthLogging(line))
                    {
                        log($"  {app.Name}: {line.Trim()}");
                    }
                });
            }
            catch (Exception ex)
            {
                failed++;
                Report(item, ItemState.Failed, "winget couldn't start: " + ex.Message);
                continue;
            }

            if (code == 0)
            {
                done++;
                Report(item, ItemState.Done, app.IsUpdate ? $"Updated to {app.UpdateTo}." : "Installed.");
                continue;
            }

            if (Winget.IsSourceFailure(code))
            {
                sourceError = SourceLost(app.IsUpdate ? AppEntry.WingetSource : app.SourceName, code);
                failed++;
                Report(item, ItemState.Failed, sourceError);
                continue;
            }

            // An old copy is expected during upgrades. Presence cannot prove the update succeeded.
            if (app.IsUpdate)
            {
                failed++;
                Report(item, ItemState.Failed, $"Update could not be confirmed ({Winget.Hex(code)}). Check the installed version.");
                continue;
            }

            // winget has many non-zero codes, some of which still leave the app installed.
            // Ask Windows what is really installed instead of guessing from the code.
            var nowInstalled = await SafeInstalled(installedNow);
            if (nowInstalled.Contains(app.Winget))
            {
                already++;
                Report(item, ItemState.AlreadyThere, $"Installed (winget said {Winget.Hex(code)}).");
            }
            else
            {
                failed++;
                Report(item, ItemState.Failed, $"winget returned {Winget.Hex(code)}. Look it up: {Winget.ReturnCodesDoc}");
            }
        }

        if (extras.UpgradeAll)
        {
            var item = PlanItem.UpgradeAll;
            var args = Winget.UpgradeAllArgs();
            if (ct.IsCancellationRequested)
            {
                skipped++;
                Report(item, ItemState.Skipped, "Stopped before this one.");
            }
            else if (sourceError is not null)
            {
                skipped++;
                Report(item, ItemState.Skipped, "WinGet source unavailable.");
            }
            else if (testMode)
            {
                would++;
                Report(item, ItemState.WouldRun, "Would run: winget " + string.Join(' ', args));
            }
            else
            {
                Report(item, ItemState.Running, "Updating every app winget knows...");
                int code;
                try
                {
                    code = await StartWingetAsync(args, line =>
                    {
                        if (Winget.IsWorthLogging(line))
                        {
                            log("  update: " + line.Trim());
                        }
                    });
                }
                catch (Exception ex)
                {
                    code = -1;
                    log("winget couldn't start: " + ex.Message);
                }

                if (code == 0)
                {
                    done++;
                    Report(item, ItemState.Done, "Every app winget can update is up to date.");
                }
                else
                {
                    failed++;
                    if (Winget.IsSourceFailure(code))
                    {
                        sourceError = SourceLost(AppEntry.WingetSource, code);
                    }

                    Report(item, ItemState.Failed, sourceError ?? $"winget returned {Winget.Hex(code)}; some apps may not have updated. See the activity log.");
                }
            }
        }

        foreach (var t in settings)
        {
            var item = new PlanItem(PlanItem.Tweak, t.Id, t.Name);
            if (ct.IsCancellationRequested)
            {
                skipped++;
                Report(item, ItemState.Skipped, "Stopped before this one.");
                continue;
            }

            var result = tweaks.Apply(t, journal, testMode);
            switch (result.Outcome)
            {
                case TweakOutcome.Applied:
                    done++;
                    explorer |= t.RestartExplorer;
                    saveJournal();
                    Report(item, ItemState.Done, result.Message);
                    break;
                case TweakOutcome.AlreadySet:
                    already++;
                    Report(item, ItemState.AlreadyThere, result.Message);
                    break;
                case TweakOutcome.WouldApply:
                    would++;
                    Report(item, ItemState.WouldRun, result.Message);
                    break;
                default:
                    failed++;
                    Report(item, ItemState.Failed, result.Message);
                    break;
            }
        }

        foreach (var b in extras.Remove ?? [])
        {
            var item = new PlanItem(PlanItem.Remove, b.Id, "Remove " + b.Name);
            if (ct.IsCancellationRequested)
            {
                skipped++;
                Report(item, ItemState.Skipped, "Stopped before this one.");
                continue;
            }

            if (testMode || extras.RemoveOne is null)
            {
                would++;
                Report(item, ItemState.WouldRun, $"Would remove {b.Package} for this account.");
                continue;
            }

            Report(item, ItemState.Running, "Removing...");
            (bool Ok, string Message) result;
            try
            {
                result = await extras.RemoveOne(b);
            }
            catch (Exception ex)
            {
                result = (false, ex.Message);
            }

            if (result.Ok)
            {
                done++;
                Report(item, ItemState.Done, result.Message);
            }
            else
            {
                failed++;
                Report(item, ItemState.Failed, result.Message);
            }
        }

        return Finish();

        RunSummary Finish()
        {
            var stopped = ct.IsCancellationRequested && skipped > 0;
            log($"{(stopped ? "Stopped" : "Finished")}: {done} done, {already} already there, {would} in test mode, {failed} failed, {skipped} skipped.");
            return new RunSummary(done, already, would, failed, skipped, explorer)
            {
                Stopped = stopped,
                SourceError = sourceError,
            };
        }

        static string SourceLost(string source, int code) =>
            $"WinGet lost access to '{source}' ({Winget.Hex(code)}). Check source access and review what installed before trying again.";
    }

    /// <summary>
    /// Runs winget. If Windows can't start winget.exe (Win32Exception: the program never ran), waits and tries
    /// again, up to StartRetryWaits.Count more times. Any other error is passed on at once.
    /// </summary>
    private async Task<int> StartWingetAsync(IReadOnlyList<string> args, Action<string> onLine)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                // Never kill an installer halfway (that can leave an app broken).
                // Stop takes effect between items, so no cancellation token is passed on here.
                return await processes.RunAsync(Winget.Exe, args, onLine, CancellationToken.None);
            }
            catch (System.ComponentModel.Win32Exception ex) when (attempt < StartRetryWaits.Count)
            {
                var wait = StartRetryWaits[attempt];
                log($"winget couldn't start ({ex.Message}). Trying again in {(int)wait.TotalSeconds} s.");
                await Wait(wait);
            }
        }
    }

    private void Report(PlanItem item, ItemState state, string detail)
    {
        log($"{item.Title}: {detail}");
        ItemChanged?.Invoke(item, state, detail);
    }

    private static async Task<IReadOnlySet<string>> SafeInstalled(Func<Task<IReadOnlySet<string>>> installedNow)
    {
        try
        {
            return await installedNow();
        }
        catch
        {
            return new HashSet<string>();
        }
    }
}
