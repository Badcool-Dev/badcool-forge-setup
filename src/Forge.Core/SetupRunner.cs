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
}

public sealed record RunSummary(int Done, int AlreadyThere, int WouldRun, int Failed, int Skipped, bool ExplorerRestartSuggested);

/// <summary>
/// Runs the plan in order: apps first (one winget install at a time, installers fight otherwise),
/// then Windows settings. Test mode runs nothing and writes nothing; it reports what it would do.
/// </summary>
public sealed class SetupRunner(IProcessRunner processes, TweakEngine tweaks, Action<string> log)
{
    public event Action<PlanItem, ItemState, string>? ItemChanged;

    public static IReadOnlyList<PlanItem> Plan(IEnumerable<AppEntry> apps, IEnumerable<TweakEntry> settings) =>
        apps.Select(a => new PlanItem(PlanItem.App, a.Id, a.Name))
            .Concat(settings.Select(t => new PlanItem(PlanItem.Tweak, t.Id, t.Name)))
            .ToList();

    public async Task<RunSummary> RunAsync(
        IReadOnlyList<AppEntry> apps,
        IReadOnlyList<TweakEntry> settings,
        UndoJournal journal,
        Action saveJournal,
        Func<Task<IReadOnlySet<string>>> installedNow,
        bool testMode,
        CancellationToken ct)
    {
        int done = 0, already = 0, would = 0, failed = 0, skipped = 0;
        var explorer = false;
        log(testMode ? "Test mode: nothing will be installed or changed." : "Run started.");

        foreach (var app in apps)
        {
            var item = new PlanItem(PlanItem.App, app.Id, app.Name);
            if (ct.IsCancellationRequested)
            {
                skipped++;
                Report(item, ItemState.Skipped, "Stopped before this one.");
                continue;
            }

            var args = Winget.InstallArgs(app.Winget);
            if (testMode)
            {
                would++;
                Report(item, ItemState.WouldRun, "Would run: winget " + string.Join(' ', args));
                continue;
            }

            Report(item, ItemState.Running, "Installing with winget...");
            int code;
            try
            {
                // Never kill an installer halfway (that can leave an app broken).
                // Stop takes effect between items, so the token isn't passed on here.
                code = await processes.RunAsync(Winget.Exe, args, line =>
                {
                    if (Winget.IsWorthLogging(line))
                    {
                        log($"  {app.Name}: {line.Trim()}");
                    }
                }, CancellationToken.None);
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
                Report(item, ItemState.Done, "Installed.");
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

        var summary = new RunSummary(done, already, would, failed, skipped, explorer);
        log($"Finished: {done} done, {already} already there, {would} in test mode, {failed} failed, {skipped} skipped.");
        return summary;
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
