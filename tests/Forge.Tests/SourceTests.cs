using BadcoolForge.Setup.Core;

/// <summary>Issue #1. Simulate the WinGet executable, never launch software or change the PC.</summary>
internal static class SourceTests
{
    private const int Missing = unchecked((int)0x8A15000F);
    private const int CannotOpen = unchecked((int)0x8A150045);

    public static async Task RunAsync(IReadOnlyList<AppEntry> apps, AppEntry store, IReadOnlyList<TweakEntry> settings,
        Action<string, bool> check)
    {
        var mixed = new[] { apps[0], apps[1], store };
        var update = AppEntry.ForUpdate("Test", apps[0].Winget, "1.0", "2.0");

        var unattended = new Scenario(0, Missing);
        var version = await unattended.RunAsync(Winget.Exe, Winget.VersionArgs(), _ => { }, CancellationToken.None);
        var blocked = await unattended.RunPlan(mixed, settings, true, true);
        check("Working --version plus broken catalog blocks all changes without consent",
            version == 0 && unattended.Verbs == "--version search" && unattended.Changes == 0
            && blocked.Failed == 1 && blocked.Skipped == mixed.Length + settings.Count + 2 && ExitCodes.For(blocked) == 1);
        check("One actionable source failure reaches the activity log and report",
            unattended.Log.Any(l => l.Contains("0x8A15000F") && l.Contains("winget"))
            && unattended.Rows.Count(r => r.State == ItemState.Failed) == 1
            && unattended.Rows.Count(r => r.State == ItemState.Skipped) == blocked.Skipped
            && unattended.Report.Contains("0x8A15000F") && unattended.Report.Contains("winget"));

        var decline = new Scenario(0, CannotOpen) { Consent = false };
        var declined = await decline.RunPlan(mixed, settings, true, true);
        check("Second source can block the whole plan before resume, restore, installs or settings",
            decline.Verbs == "search search" && declined.Failed == 1 && decline.Changes == 0
            && decline.Prompts is [{ Source: "msstore", Code: CannotOpen, Command: "winget source update --name msstore --disable-interactivity" }]
            && declined.SourceError!.Contains("declined"));

        var healthy = new Scenario();
        var all = await healthy.RunPlan(mixed, settings, true, true);
        check("Each required source is checked once, before any changes",
            healthy.Verbs == "search search install install install upgrade" && all.Failed == 0
            && healthy.FirstChangeAt == 2 && healthy.Calls[0].SequenceEqual(Lookup(apps[0]))
            && healthy.Calls[1].SequenceEqual(Lookup(store)));
        var storeOnly = new Scenario();
        await storeOnly.RunPlan([store]);
        check("Store-only runs never probe winget", storeOnly.Verbs == "search install"
            && storeOnly.Calls[0].SequenceEqual(Lookup(store)));
        var upgrades = new Scenario();
        await upgrades.RunPlan([], upgradeAll: true);
        check("Update all alone checks winget with a known ID", upgrades.Verbs == "search upgrade"
            && upgrades.Calls[0].Contains("7zip.7zip") && upgrades.Calls[0].Contains("winget"));
        var storePlus = new Scenario(0, Missing);
        await storePlus.RunPlan([store], upgradeAll: true);
        check("Store installation waits for update-all source", storePlus.Verbs == "search search"
            && storePlus.Calls[1].Contains("7zip.7zip") && storePlus.Changes == 0);
        var settingsOnly = new Scenario();
        var tweaks = await settingsOnly.RunPlan([], settings);
        check("Settings alone do not probe any sources", settingsOnly.Calls.Count == 0 && tweaks.Done == settings.Count);

        var missingPackage = new Scenario(Winget.PackageNotFound) { Consent = true };
        var miss = await missingPackage.RunPlan([apps[0]]);
        check("A missing package proves a response and never offers repair", missingPackage.Verbs == "search install"
            && missingPackage.Prompts.Count == 0 && miss.SourceError is null);

        var repair = new Scenario(Missing, 0, 0, 0) { Consent = true };
        var fixedRun = await repair.RunPlan(mixed);
        check("One approved refresh rechecks the affected source, then checks the other before installing",
            repair.Verbs == "search source search search install install install" && repair.FirstChangeAt == 4
            && repair.Calls[0].SequenceEqual(repair.Calls[2]) && repair.Calls[3].SequenceEqual(Lookup(store))
            && repair.Prompts.Count == 1 && repair.Prompts[0].Command == "winget " + string.Join(' ', repair.Calls[1])
            && fixedRun.Done == mixed.Length && fixedRun.Failed == 0);
        var rejected = new Scenario(Missing, 17) { Consent = true };
        var failedRefresh = await rejected.RunPlan(apps);
        check("A failed update cannot launch a recheck or install", rejected.Verbs == "search source"
            && rejected.Changes == 0 && failedRefresh.SourceError!.Contains("0x00000011"));
        var recheck = new Scenario(CannotOpen, 0, Missing) { Consent = true };
        var stillBroken = await recheck.RunPlan([store]);
        check("A failed recheck stops after a single Store repair", recheck.Verbs == "search source search"
            && recheck.Prompts.Count == 1 && recheck.Calls[1].Contains("msstore") && recheck.Changes == 0
            && stillBroken.SourceError!.Contains("0x8A15000F"));
        var twice = new Scenario(Missing, 0, 0, CannotOpen) { Consent = true };
        var second = await twice.RunPlan(mixed);
        check("Two bad catalogs do not cause repeated prompts", twice.Verbs == "search source search search"
            && twice.Prompts.Count == 1 && second.Failed == 1 && twice.Changes == 0);
        var other = new Scenario(5) { Consent = true };
        var unexpected = await other.RunPlan(apps);
        check("Other lookup errors stop without offering repair", unexpected.Failed == 1 && other.Prompts.Count == 0
            && other.Verbs == "search" && other.Changes == 0);

        var timeout = new Scenario { WaitOn = "search" };
        var expired = await timeout.RunPlan(apps);
        check("Timed out lookup blocks changes", expired.Failed == 1 && timeout.Changes == 0
            && expired.SourceError!.Contains("timed out") && !expired.Stopped);
        var timeoutRefresh = new Scenario(Missing) { Consent = true, WaitOn = "source" };
        var stalled = await timeoutRefresh.RunPlan(apps);
        check("Timed out refresh retains the original error", stalled.Failed == 1 && timeoutRefresh.Changes == 0
            && stalled.SourceError!.Contains("0x8A15000F") && timeoutRefresh.Verbs == "search source");
        using var stop = new CancellationTokenSource();
        var cancel = new Scenario { StopDuring = stop };
        var stopped = await cancel.RunPlan(mixed, settings, true, true, ct: stop.Token);
        check("Stop interrupts a lookup with a non-success status", cancel.Verbs == "search" && cancel.Changes == 0
            && stopped.Stopped && stopped.Skipped == mixed.Length + settings.Count + 2 && ExitCodes.For(stopped) == 1);

        var mid = new Scenario(0, Missing) { Consent = true };
        var failed = await mid.RunPlan([apps[0], update, apps[1]], upgradeAll: true);
        check("A lost catalog skips every later install and upgrade without retry or inventory fallback",
            mid.Verbs == "search install" && failed.Failed == 1 && failed.Skipped == 3 && mid.Prompts.Count == 0
            && mid.InventoryCalls == 0 && failed.SourceError!.Contains("0x8A15000F"));
        var old = new Scenario(0, 5);
        var outdated = await old.RunPlan([update]);
        check("Old installed version cannot mask upgrade failure", old.Verbs == "search upgrade"
            && outdated.Failed == 1 && outdated.AlreadyThere == 0 && old.InventoryCalls == 0);
        var preview = new Scenario(Missing) { Consent = true };
        var test = await preview.RunPlan(mixed, settings, true, true, test: true);
        check("Test mode skips checks, repairs, resume, and all changes", preview.Calls.Count == 0
            && preview.Changes == 0 && preview.Prompts.Count == 0 && test.WouldRun == mixed.Length + settings.Count + 2);
    }

    private static string[] Lookup(AppEntry app) =>
        ["search", "--id", app.Winget, "--exact", "--source", app.SourceName, "--accept-source-agreements", "--disable-interactivity"];

    private sealed class Scenario(params int[] codes) : IProcessRunner
    {
        private readonly FakeRegistry registry = new();
        private int changes;
        public int Changes => changes + registry.Writes;
        public int FirstChangeAt { get; private set; } = -1;
        public int InventoryCalls { get; private set; }
        public List<IReadOnlyList<string>> Calls { get; } = [];
        public string Verbs => string.Join(' ', Calls.Select(c => c[0]));
        public List<ReportLine> Rows { get; } = [];
        public List<SourceRefresh> Prompts { get; } = [];
        public List<string> Log { get; } = [];
        public bool? Consent { get; init; }
        public string? WaitOn { get; init; }
        public CancellationTokenSource? StopDuring { get; init; }
        public string Report => new HandOverReport("test", "pc", "11", "user", "Business", false, true,
            DateTimeOffset.Now, DateTimeOffset.Now, Rows, []).ToHtml();

        public async Task<int> RunAsync(string file, IReadOnlyList<string> args, Action<string> onLine, CancellationToken ct)
        {
            Calls.Add(args);
            if (args[0] == WaitOn || StopDuring is not null)
            {
                StopDuring?.Cancel();
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }

            return Calls.Count <= codes.Length ? codes[Calls.Count - 1] : 0;
        }

        public Task<RunSummary> RunPlan(IReadOnlyList<AppEntry> apps, IReadOnlyList<TweakEntry>? settings = null,
            bool upgradeAll = false, bool restore = false, bool test = false, CancellationToken ct = default)
        {
            var runner = new SetupRunner(this, new TweakEngine(registry), Log.Add)
            {
                SourceCommandTimeout = TimeSpan.FromMilliseconds(100),
                ConfirmSourceRefresh = Consent is bool allow ? prompt => { Prompts.Add(prompt); return allow; } : null,
            };
            runner.BeforeChanges += () => { FirstChangeAt = Calls.Count; changes++; };
            runner.ItemChanged += (item, state, detail) =>
            {
                if (state != ItemState.Running)
                {
                    Rows.Add(new ReportLine(item.Kind, item.Title, state, detail));
                }
            };
            var extras = new RunExtras(upgradeAll, restore ? () => { changes++; return Task.FromResult((true, "OK")); } : null);
            return runner.RunAsync(apps, settings ?? [], new UndoJournal(), () => changes++, () =>
            {
                InventoryCalls++;
                return Task.FromResult<IReadOnlySet<string>>(apps.Select(a => a.Winget).ToHashSet());
            }, test, ct, extras);
        }
    }
}
