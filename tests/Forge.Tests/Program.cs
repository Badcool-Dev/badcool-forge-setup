using BadcoolForge.Setup.Core;

// Self-tests for Badcool Forge Setup. Run: dotnet run --project tests/Forge.Tests
// Every bug that can be tested without installing anything gets a test here.

var pass = 0;
var fail = 0;

void Check(string name, bool ok, string detail = "")
{
    if (ok)
    {
        pass++;
        Console.WriteLine($"PASS  {name}");
    }
    else
    {
        fail++;
        Console.WriteLine($"FAIL  {name}{(detail.Length > 0 ? "  -> " + detail : "")}");
    }
}

string RepoFile(string relative)
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "catalog", "apps.json")))
    {
        dir = dir.Parent;
    }

    return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("Repo root not found."), relative);
}

// ---------- app catalog ----------
var apps = AppCatalog.Load(RepoFile("catalog/apps.json"));
var appProblems = apps.Validate();
Check("App catalog loads and has apps", apps.Apps.Count >= 50, $"{apps.Apps.Count} apps");
Check("App catalog has no structure problems", appProblems.Count == 0, string.Join(" | ", appProblems));

var business = apps.ForMode(SetupMode.Business);
var personal = apps.ForMode(SetupMode.Personal);
Check("Business mode hides games", business.All(a => a.Category != "Gaming"));
Check("Personal mode shows games", personal.Any(a => a.Category == "Gaming"));
Check("Business mode hides personal-only-licence apps that are personal-mode-only", !business.Any(a => a.Id == "wiztree"));
Check("Every recommended app is shown in its mode", apps.Apps.All(a => a.Recommended.All(a.Modes.Contains)));
Check("Business has a few recommended apps", business.Count(a => a.RecommendedFor(SetupMode.Business)) is >= 5 and <= 15);
Check("Personal has a few recommended apps", personal.Count(a => a.RecommendedFor(SetupMode.Personal)) is >= 5 and <= 15);
Check("Licence label is empty for free apps", Licences.Label(Licences.Free) == "");
Check("Licence label warns for home-only apps", Licences.Label(Licences.PersonalOnly).Contains("home", StringComparison.OrdinalIgnoreCase));

var badCatalog = AppCatalog.Parse("""
{ "schema": 1, "apps": [
  { "id": "x", "name": "X", "winget": "Bad Id", "category": "C", "modes": ["business"], "recommended": ["personal"], "licence": "cheap", "about": "a" },
  { "id": "x", "name": "Y", "winget": "A.B", "category": "C", "modes": ["office"], "recommended": [], "licence": "free", "about": "b" },
  { "id": "z", "name": "Z", "winget": "Z.Z", "category": "C", "modes": ["business"], "recommended": ["business"], "licence": "personal-only", "about": "c" }
]}
""");
var bad = badCatalog.Validate();
Check("Validation catches a bad winget ID", bad.Any(p => p.Contains("winget ID")));
Check("Validation catches a duplicate id", bad.Any(p => p.Contains("duplicate")));
Check("Validation catches an unknown licence", bad.Any(p => p.Contains("licence")));
Check("Validation catches an unknown mode", bad.Any(p => p.Contains("modes must be")));
Check("Validation catches recommended outside modes", bad.Any(p => p.Contains("recommended for a mode")));
Check("Validation catches a home-only licence recommended for business", bad.Any(p => p.Contains("personal-only licence")));

// ---------- tweak catalog ----------
var tweaks = TweakCatalog.Load(RepoFile("catalog/tweaks.json"));
var tweakProblems = tweaks.Validate();
Check("Tweak catalog loads", tweaks.Tweaks.Count >= 8, $"{tweaks.Tweaks.Count} tweaks");
Check("Tweak catalog has no problems", tweakProblems.Count == 0, string.Join(" | ", tweakProblems));
Check("Business mode gets no tweaks (D-004)", tweaks.ForMode(SetupMode.Business, 26100).Count == 0);
Check("Windows 11-only tweaks are hidden on Windows 10", tweaks.ForMode(SetupMode.Personal, 19045).All(t => t.Windows != "11"));
Check("Windows 11-only tweaks are shown on Windows 11", tweaks.ForMode(SetupMode.Personal, 26100).Any(t => t.Windows == "11"));
Check("No tweak touches OneDrive", tweaks.Tweaks.SelectMany(t => t.Set).All(s => !s.Key.Contains("OneDrive", StringComparison.OrdinalIgnoreCase)));

var badTweaks = TweakCatalog.Parse("""
{ "schema": 1, "tweaks": [
  { "id": "evil", "name": "E", "category": "C", "modes": ["business"], "windows": "10+", "kind": "setting", "recommended": false, "restartExplorer": false, "about": "a",
    "set": [ { "hive": "HKLM", "key": "SYSTEM\\CurrentControlSet\\Services\\Something", "name": "Start", "dword": 4 } ] },
  { "id": "both", "name": "B", "category": "C", "modes": ["personal"], "windows": "10+", "kind": "policy", "recommended": false, "restartExplorer": false, "about": "a",
    "set": [ { "hive": "HKCU", "key": "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "name": "X", "dword": 1, "text": "y" } ] }
]}
""");
var badT = badTweaks.Validate();
Check("Tweak validation refuses business tweaks", badT.Any(p => p.Contains("personal-only")));
Check("Tweak validation refuses registry outside the allowed areas", badT.Any(p => p.Contains("outside the allowed")));
Check("Tweak validation refuses machine-wide non-policy values", badT.Any(p => p.Contains("machine-wide")));
Check("Tweak validation refuses a value with both dword and text", badT.Any(p => p.Contains("exactly one")));
Check("Tweak validation refuses a policy outside SOFTWARE\\Policies", badT.Any(p => p.Contains("must write under")));

// ---------- tweak engine: apply and exact undo ----------
var tweak = new TweakEntry("t1", "Test tweak", "Privacy", ["personal"], "10+", "setting", true, false, "a", null,
[
    new RegSetting("HKCU", @"Software\Test", "Existing", 0, null),
    new RegSetting("HKCU", @"Software\Test", "Missing", 1, null),
]);

var reg = new FakeRegistry();
reg.Set("HKCU", @"Software\Test", "Existing", new RegValue(true, 7, null));
var engine = new TweakEngine(reg);
var journal = new UndoJournal();

var testRun = engine.Apply(tweak, journal, testMode: true);
Check("Test mode reports what it would do", testRun.Outcome == TweakOutcome.WouldApply);
Check("Test mode writes nothing to the registry", reg.Writes == 0 && reg.Get("HKCU", @"Software\Test", "Existing").Dword == 7);
Check("Test mode adds nothing to the undo journal", journal.Entries.Count == 0);

var applied = engine.Apply(tweak, journal, testMode: false);
Check("Apply changes the values", applied.Outcome == TweakOutcome.Applied && reg.Get("HKCU", @"Software\Test", "Existing").Dword == 0 && reg.Get("HKCU", @"Software\Test", "Missing").Dword == 1);
Check("Apply records the old values", journal.Find("t1") is { Before.Count: 2 } e && e.Before[0].Existed && e.Before[0].Dword == 7 && !e.Before[1].Existed);
Check("IsApplied sees the change", engine.IsApplied(tweak));
Check("Applying twice says already set", engine.Apply(tweak, journal, false).Outcome == TweakOutcome.AlreadySet);

var undone = engine.Undo("t1", journal, testMode: false);
Check("Undo puts back the old value", undone.Outcome == TweakOutcome.Undone && reg.Get("HKCU", @"Software\Test", "Existing").Dword == 7);
Check("Undo deletes a value that didn't exist before", !reg.Get("HKCU", @"Software\Test", "Missing").Exists);
Check("Undo clears the journal entry", journal.Find("t1") is null);
Check("Undo without a journal entry changes nothing", engine.Undo("t1", journal, false).Outcome == TweakOutcome.NothingToUndo);

// Applied, changed by hand, applied again: Undo still returns to the very first state.
engine.Apply(tweak, journal, false);
reg.Set("HKCU", @"Software\Test", "Existing", new RegValue(true, 5, null));
engine.Apply(tweak, journal, false);
engine.Undo("t1", journal, false);
Check("Undo returns to the state before Forge first touched it", reg.Get("HKCU", @"Software\Test", "Existing").Dword == 7);

// A value of an unexpected type is never overwritten.
var reg2 = new FakeRegistry();
reg2.Set("HKCU", @"Software\Test", "Existing", new RegValue(true, null, null, "Binary"));
var r2 = new TweakEngine(reg2).Apply(tweak, new UndoJournal(), false);
Check("A value with an unexpected type is left alone", r2.Outcome == TweakOutcome.Failed && reg2.Writes == 0);

// A write that fails half-way rolls back what was already written.
var reg3 = new FakeRegistry { FailOnName = "Missing" };
reg3.Set("HKCU", @"Software\Test", "Existing", new RegValue(true, 7, null));
var j3 = new UndoJournal();
var r3 = new TweakEngine(reg3).Apply(tweak, j3, false);
Check("A failed write rolls back the earlier values", r3.Outcome == TweakOutcome.Failed && reg3.Get("HKCU", @"Software\Test", "Existing").Dword == 7);
Check("A failed apply leaves no journal entry", j3.Entries.Count == 0);

// ---------- journal file ----------
var tmpDir = Path.Combine(Path.GetTempPath(), "forge-tests-" + Guid.NewGuid().ToString("N"));
var journalFile = Path.Combine(tmpDir, "undo-journal.json");
var j4 = new UndoJournal();
new TweakEngine(new FakeRegistry()).Apply(tweak, j4, false);
j4.Save(journalFile);
var j5 = UndoJournal.Load(journalFile);
Check("Journal survives save and load", j5.Find("t1") is { Before.Count: 2 });
Check("Journal save leaves no temp file", !File.Exists(journalFile + ".tmp"));
Check("A missing journal loads as empty", UndoJournal.Load(Path.Combine(tmpDir, "nope.json")).Entries.Count == 0);
Directory.Delete(tmpDir, recursive: true);

// ---------- local paths only ----------
Check("Network paths are refused", !LocalPath.IsSafe(@"\\server\share\file.txt", out _));
Check("Forward-slash network paths are refused", !LocalPath.IsSafe("//server/share/file.txt", out _));
Check("Relative paths are refused", !LocalPath.IsSafe(@"logs\file.txt", out _));
var threw = false;
try
{
    new UndoJournal().Save(@"\\server\share\undo.json");
}
catch (InvalidOperationException)
{
    threw = true;
}

Check("Saving the journal to a network path is blocked", threw);

// ---------- winget ----------
var install = Winget.InstallArgs("7zip.7zip");
Check("Install uses the exact ID", install.SequenceEqual(new[] { "install", "--id", "7zip.7zip", "--exact", "--source", "winget", "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity" }));
var refused = false;
try
{
    Winget.InstallArgs("evil.app & del C:");
}
catch (ArgumentException)
{
    refused = true;
}

Check("Install refuses an ID with shell characters", refused);
var exported = Winget.ParseExport("""
{ "Sources": [ { "Packages": [ { "PackageIdentifier": "7zip.7zip" }, { "PackageIdentifier": "Mozilla.Firefox" } ], "SourceDetails": { "Name": "winget" } } ], "WinGetVersion": "1.12" }
""");
Check("winget export is read", exported.Contains("7zip.7zip") && exported.Contains("mozilla.firefox"));
Check("An empty export gives no apps", Winget.ParseExport("{}").Count == 0);
Check("Exit codes show as hex", Winget.Hex(unchecked((int)0x8A150101)) == "0x8A150101");
Check("Progress-bar lines are not logged", !Winget.IsWorthLogging("  ██████▒▒▒▒  12 MB / 40 MB"));
Check("Spinner lines are not logged", !Winget.IsWorthLogging(@"   \ "));
Check("Real lines are logged", Winget.IsWorthLogging("Successfully installed"));

// ---------- runner ----------
var fakeProc = new FakeProcesses();
var runReg = new FakeRegistry();
var runner = new SetupRunner(fakeProc, new TweakEngine(runReg), _ => { });
var states = new List<(string, ItemState)>();
runner.ItemChanged += (item, state, _) => states.Add((item.Id, state));
var pick = business.Where(a => a.RecommendedFor(SetupMode.Business)).Take(2).ToList();
var pickTweaks = tweaks.ForMode(SetupMode.Personal, 26100).Take(2).ToList();

var testSummary = await runner.RunAsync(pick, pickTweaks, new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), testMode: true, CancellationToken.None);
Check("Test mode starts no programs", fakeProc.Calls.Count == 0);
Check("Test mode writes no registry values", runReg.Writes == 0);
Check("Test mode reports every item as would-run", testSummary.WouldRun == pick.Count + pickTweaks.Count && testSummary.Done == 0);

var saved = 0;
var liveJournal = new UndoJournal();
var liveSummary = await runner.RunAsync(pick, pickTweaks, liveJournal, () => saved++, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), testMode: false, CancellationToken.None);
Check("Live run calls winget once per app", fakeProc.Calls.Count == pick.Count && fakeProc.Calls.All(c => c.File == Winget.Exe));
Check("Live run applies the settings and saves the journal each time", liveSummary.Done == pick.Count + pickTweaks.Count && saved == pickTweaks.Count && liveJournal.Entries.Count == pickTweaks.Count);

var failing = new FakeProcesses { ExitCode = unchecked((int)0x8A150101) };
var r4 = new SetupRunner(failing, new TweakEngine(new FakeRegistry()), _ => { });
var s4 = await r4.RunAsync(pick.Take(1).ToList(), [], new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), false, CancellationToken.None);
Check("A non-zero exit with the app missing is a failure", s4.Failed == 1);
var s5 = await r4.RunAsync(pick.Take(1).ToList(), [], new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { pick[0].Winget }), false, CancellationToken.None);
Check("A non-zero exit with the app installed counts as installed", s5.AlreadyThere == 1 && s5.Failed == 0);

using var cts = new CancellationTokenSource();
cts.Cancel();
var s6 = await runner.RunAsync(pick, pickTweaks, new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), false, cts.Token);
Check("Stop skips everything not started", s6.Skipped == pick.Count + pickTweaks.Count);

Console.WriteLine();
Console.WriteLine($"{pass} PASS, {fail} FAIL");
return fail == 0 ? 0 : 1;

internal sealed class FakeRegistry : IRegistryStore
{
    private readonly Dictionary<string, RegValue> values = new(StringComparer.OrdinalIgnoreCase);

    public int Writes { get; private set; }

    public string? FailOnName { get; init; }

    public void Set(string hive, string key, string name, RegValue value) => values[$@"{hive}\{key}\{name}"] = value;

    public RegValue Get(string hive, string key, string name) => Read(hive, key, name);

    public RegValue Read(string hive, string key, string name) =>
        values.TryGetValue($@"{hive}\{key}\{name}", out var v) ? v : RegValue.Missing;

    public void WriteDword(string hive, string key, string name, int value)
    {
        Fail(name);
        Writes++;
        Set(hive, key, name, new RegValue(true, value, null));
    }

    public void WriteText(string hive, string key, string name, string value)
    {
        Fail(name);
        Writes++;
        Set(hive, key, name, new RegValue(true, null, value));
    }

    public void Delete(string hive, string key, string name)
    {
        Writes++;
        values.Remove($@"{hive}\{key}\{name}");
    }

    private void Fail(string name)
    {
        if (name == FailOnName)
        {
            throw new UnauthorizedAccessException("Access denied (test).");
        }
    }
}

internal sealed class FakeProcesses : IProcessRunner
{
    public List<(string File, IReadOnlyList<string> Args)> Calls { get; } = [];

    public int ExitCode { get; init; }

    public Task<int> RunAsync(string file, IReadOnlyList<string> args, Action<string> onLine, CancellationToken ct)
    {
        Calls.Add((file, args));
        onLine("Successfully installed");
        return Task.FromResult(ExitCode);
    }
}
