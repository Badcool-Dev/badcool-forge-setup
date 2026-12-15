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
Check("Live run checks the source once and installs each app once", fakeProc.Calls.Count == pick.Count + 1
    && fakeProc.Calls[0].Args[0] == "search" && fakeProc.Calls.Skip(1).All(c => c.Args[0] == "install")
    && fakeProc.Calls.All(c => c.File == Winget.Exe));
Check("Live run applies the settings and saves the journal each time", liveSummary.Done == pick.Count + pickTweaks.Count && saved == pickTweaks.Count && liveJournal.Entries.Count == pickTweaks.Count);

await SourceTests.RunAsync(pick, apps.Apps.First(a => a.IsStore), pickTweaks, (name, ok) => Check(name, ok));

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

// ---------- winget updating itself, protected settings, update names (D-027) ----------
var appInstaller = AppEntry.ForUpdate("App Installer", "Microsoft.AppInstaller", "1.28.0", "1.29.380");
var otherUpdate = AppEntry.ForUpdate("DYMO Connect", "DYMO.DYMOConnect", "1.4.6.37", "1.6.4.6");
var orderIn = new List<AppEntry> { pick[0], appInstaller, otherUpdate, pick[1] };
var ordered = Winget.WingetItselfLast(orderIn);
Check("winget's own update runs after every other app", ordered[^1].Winget == "Microsoft.AppInstaller" && ordered.Count == 4);
Check("The other apps keep their order", ordered.Take(3).Select(a => a.Id).SequenceEqual(new[] { pick[0].Id, otherUpdate.Id, pick[1].Id }));
Check("The plan shows winget's own update last too", SetupRunner.Plan(orderIn, []).Last().Id == appInstaller.Id);
Check("winget itself is recognised in any case", Winget.IsWingetItself("microsoft.appinstaller") && !Winget.IsWingetItself("Microsoft.AppInstallerFileBuilder"));

var orderProc = new FakeProcesses();
await new SetupRunner(orderProc, new TweakEngine(new FakeRegistry()), _ => { })
    .RunAsync(orderIn, [], new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), false, CancellationToken.None);
Check("A real run starts winget for App Installer last", orderProc.Calls.Count == 5 && orderProc.Calls[^1].Args.Contains("Microsoft.AppInstaller"));

var waits = new List<TimeSpan>();
var flaky = new FlakyProcesses(failures: 1);
var flakyLog = new List<string>();
var flakyRun = await new SetupRunner(flaky, new TweakEngine(new FakeRegistry()), flakyLog.Add) { Wait = t => { waits.Add(t); return Task.CompletedTask; } }
    .RunAsync([otherUpdate], [], new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), false, CancellationToken.None);
Check("winget that can't start once is tried again and the app is done", flakyRun.Done == 1 && flakyRun.Failed == 0 && flaky.Tries == 2 && waits.Count == 1);
Check("The retry is in the log", flakyLog.Any(l => l.Contains("Trying again", StringComparison.Ordinal)));

var dead = new FlakyProcesses(failures: 99);
var deadRun = await new SetupRunner(dead, new TweakEngine(new FakeRegistry()), _ => { }) { Wait = _ => Task.CompletedTask }
    .RunAsync([otherUpdate], [], new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), false, CancellationToken.None);
Check("winget that never starts fails after a few tries, not forever", deadRun.Failed == 1 && dead.Tries == 1 + SetupRunner.StartRetryWaits.Count);

var broken = new FlakyProcesses(failures: 99) { Error = new InvalidOperationException("not a start problem") };
var brokenRun = await new SetupRunner(broken, new TweakEngine(new FakeRegistry()), _ => { }) { Wait = _ => Task.CompletedTask }
    .RunAsync([otherUpdate], [], new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), false, CancellationToken.None);
Check("Only a failed start is retried (an installer is never run twice)", brokenRun.Failed == 1 && broken.Tries == 1);

var widgets = tweaks.Tweaks.Single(t => t.Id == "widgets");
var protectedReg = new FakeRegistry { FailOnName = "AllowNewsAndInterests" };
var protectedResult = new TweakEngine(protectedReg).Apply(widgets, new UndoJournal(), false);
Check("A protected setting says Windows won't allow it, and where to change it by hand",
    protectedResult.Outcome == TweakOutcome.Failed && protectedResult.Message.Contains("won't let", StringComparison.Ordinal)
    && protectedResult.Message.Contains("Settings > Personalization > Taskbar", StringComparison.Ordinal), protectedResult.Message);
Check("Other failures keep the plain message", TweakEngine.NotChangedMessage(widgets, new IOException("disk")).StartsWith("Couldn't change it", StringComparison.Ordinal));
Check("Every by-hand hint is short and has no markup", tweaks.Tweaks.All(t => t.ByHand is null || (t.ByHand.Length < 200 && !t.ByHand.Contains('<'))));

Check("Update name loses the installed version at the end", Winget.NameWithoutVersion("Linkus Desktop Client 1.17.4", "1.17.4") == "Linkus Desktop Client");
Check("Update name loses ' - version' when winget's version is longer",
    Winget.NameWithoutVersion("Microsoft Visual C++ v14 Redistributable (x64) - 14.50.35719", "14.50.35719.0") == "Microsoft Visual C++ v14 Redistributable (x64)");
Check("A version inside the name stays", Winget.NameWithoutVersion("Microsoft Windows Desktop Runtime - 8.0.30 (x64)", "8.0.30") == "Microsoft Windows Desktop Runtime - 8.0.30 (x64)");
Check("A number that isn't the installed version stays", Winget.NameWithoutVersion("Office 2016", "16.0.4266") == "Office 2016"
    && Winget.NameWithoutVersion("Python 3.12", "3.13.1") == "Python 3.12");
Check("A name that is only a version stays", Winget.NameWithoutVersion("1.2.3", "1.2.3") == "1.2.3");

// ---------- versions and updates (D-012) ----------
Check("v1.2.3 parses", AppVersion.TryParse("v1.2.3", out var v123) && v123 == new AppVersion(1, 2, 3));
Check("1.2 parses as 1.2.0", AppVersion.TryParse("1.2", out var v12) && v12 == new AppVersion(1, 2, 0));
Check("v0.1.0-preview is not a release version", !AppVersion.TryParse("v0.1.0-preview", out _));
Check("Garbage is not a version", !AppVersion.TryParse("latest", out _) && !AppVersion.TryParse("", out _));
Check("0.3.0 is a newer feature release than 0.2.7", new AppVersion(0, 3, 0).IsNewerFeatureThan(new AppVersion(0, 2, 7)));
Check("1.0.0 is newer than 0.9.9", new AppVersion(1, 0, 0).IsNewerFeatureThan(new AppVersion(0, 9, 9)));
Check("0.2.7 is NOT offered over 0.2.0 (patches are ignored)", !new AppVersion(0, 2, 7).IsNewerFeatureThan(new AppVersion(0, 2, 0)));
Check("The same version is not newer", !new AppVersion(0, 2, 0).IsNewerFeatureThan(new AppVersion(0, 2, 0)));

var feed = Updates.ParseReleases("""
[
  { "tag_name": "v0.4.0", "prerelease": true,  "draft": false, "body": "test", "html_url": "u4", "assets": [ { "name": "BadcoolForgeSetup.exe", "browser_download_url": "https://x/4", "size": 5, "digest": "sha256:AA" } ] },
  { "tag_name": "v0.3.1", "prerelease": false, "draft": false, "body": "fix",  "html_url": "u31", "assets": [ { "name": "BadcoolForgeSetup.exe", "browser_download_url": "https://x/31", "size": 7, "digest": "sha256:BBBB" } ] },
  { "tag_name": "v0.3.0", "prerelease": false, "draft": false, "body": "new",  "html_url": "u3", "assets": [ { "name": "BadcoolForgeSetup.exe", "browser_download_url": "https://x/3", "size": 6 } ] },
  { "tag_name": "v0.5.0", "prerelease": false, "draft": true,  "body": "draft","html_url": "u5", "assets": [ { "name": "BadcoolForgeSetup.exe", "browser_download_url": "https://x/5", "size": 6 } ] },
  { "tag_name": "v0.6.0", "prerelease": false, "draft": false, "body": "noexe","html_url": "u6", "assets": [] },
  { "tag_name": "v0.1.0-preview", "prerelease": true, "draft": false, "body": "", "html_url": "u1", "assets": [] }
]
""");
Check("Release list is read", feed.Count == 6 && feed[1].Exe is { Size: 7, Sha256: "bbbb" });
var offered = Updates.PickUpdate(new AppVersion(0, 2, 0), feed);
Check("Updater skips pre-releases, drafts and releases without the exe", offered?.Tag == "v0.3.1", offered?.Tag ?? "none");
Check("Updater offers nothing when already on that feature version", Updates.PickUpdate(new AppVersion(0, 3, 0), feed) is null);
Check("Updater ignores an empty or broken list", Updates.ParseReleases("{}").Count == 0);
Check("A hash is found in SHA256SUMS.txt", Updates.HashFromSums("e638abc0e638abc0e638abc0e638abc0e638abc0e638abc0e638abc0e638abc0  BadcoolForgeSetup.exe\n", "BadcoolForgeSetup.exe") == "e638abc0e638abc0e638abc0e638abc0e638abc0e638abc0e638abc0e638abc0");
Check("A missing file has no hash", Updates.HashFromSums("abc  other.exe", "BadcoolForgeSetup.exe") is null);
Check("SHA-256 is computed correctly", Updates.Sha256Hex(new MemoryStream("abc"u8.ToArray())) == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");

// ---------- loadouts (D-013) ----------
var lo = Loadout.Create("Gaming rig", SetupMode.Personal, ["7zip", "steam", "nope"], ["file-extensions", "ghost"], "0.2.0");
var lo2 = Loadout.Parse(lo.ToJson());
Check("A loadout survives save and load", lo2.Name == "Gaming rig" && lo2.ModeValue == SetupMode.Personal && lo2.Apps.Count == 3 && lo2.Settings.Count == 2);
var (loErr, loUnknown) = lo2.Check(apps, tweaks);
Check("A valid loadout has no errors", loErr.Count == 0, string.Join(" | ", loErr));
Check("Unknown apps and settings are listed, not fatal", loUnknown.Contains("app nope") && loUnknown.Contains("setting ghost") && loUnknown.Count == 2, string.Join(",", loUnknown));
Check("A business loadout never carries settings", Loadout.Create("Office", SetupMode.Business, ["chrome"], ["file-extensions"], "0.2.0").Settings.Count == 0);
var badLo = Loadout.Parse("""{ "schema": 1, "name": "x", "mode": "business", "apps": ["steam"], "settings": ["file-extensions"] }""");
var (badErr, badUnknown) = badLo.Check(apps, tweaks);
Check("A business loadout with settings is refused", badErr.Any(e => e.Contains("business")));
Check("A personal-only app in a business loadout is reported", badUnknown.Contains("app steam"));
Check("An unknown mode is refused", Loadout.Parse("""{ "schema": 1, "name": "x", "mode": "gaming", "apps": [], "settings": [] }""").Check(apps, tweaks).Errors.Count > 0);

// ---------- local stats ----------
var st = new ForgeStats();
Check("First real run is a personal best", st.RecordRun(200));
Check("A slower run is not a best", !st.RecordRun(250) && st.BestSeconds == 200);
Check("A faster run is a new best", st.RecordRun(150) && st.BestSeconds == 150 && st.Runs == 3);
st.Used("enter"); st.Used("enter");
Check("A shortcut isn't learned after 2 uses", !st.Learned("enter"));
st.Used("enter");
Check("A shortcut is learned after 3 uses", st.Learned("enter"));
Check("Durations read like a person wrote them", ForgeStats.Duration(192) == "3 min 12 s" && ForgeStats.Duration(48.4) == "48 s");
var statsFile = Path.Combine(Path.GetTempPath(), "forge-stats-" + Guid.NewGuid().ToString("N") + ".json");
st.Save(statsFile);
var st2 = ForgeStats.Load(statsFile);
Check("Stats survive save and load", st2.Runs == 3 && st2.BestSeconds == 150 && st2.Learned("enter"));
File.WriteAllText(statsFile, "{ broken");
Check("Broken stats start fresh instead of crashing", ForgeStats.Load(statsFile).Runs == 0);
File.Delete(statsFile);

// ---------- restore point and update-all (D-016) ----------
var restoreCalls = 0;
var extras = new RunExtras(true, () => { restoreCalls++; return Task.FromResult((true, "Restore point made.")); });
var planX = SetupRunner.Plan(pick2(), pickTweaks, extras);
Check("Plan order: restore point, apps, update all, settings",
    planX[0].Kind == PlanItem.Restore && planX[planX.Count - pickTweaks.Count - 1].Kind == PlanItem.Upgrade && planX[^1].Kind == PlanItem.Tweak);
var procX = new FakeProcesses();
var runX = new SetupRunner(procX, new TweakEngine(new FakeRegistry()), _ => { });
var testX = await runX.RunAsync(pick2(), pickTweaks, new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), true, CancellationToken.None, extras);
Check("Test mode makes no restore point and updates nothing", restoreCalls == 0 && procX.Calls.Count == 0 && testX.WouldRun == pick2().Count + pickTweaks.Count + 2);
var liveX = await runX.RunAsync(pick2(), pickTweaks, new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), false, CancellationToken.None, extras);
Check("Live run makes the restore point once", restoreCalls == 1);
Check("Live run calls winget upgrade --all once, after the installs", procX.Calls.Count == pick2().Count + 2 && procX.Calls[^1].Args.SequenceEqual(Winget.UpgradeAllArgs()));
var noRestore = new RunExtras(false, () => Task.FromResult((false, "System Restore is off.")));
var liveY = await new SetupRunner(new FakeProcesses(), new TweakEngine(new FakeRegistry()), _ => { })
    .RunAsync([], pickTweaks, new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), false, CancellationToken.None, noRestore);
Check("A failed restore point doesn't stop the settings", liveY.Skipped == 1 && liveY.Done == pickTweaks.Count);

IReadOnlyList<AppEntry> pick2() => business.Where(a => a.RecommendedFor(SetupMode.Business)).Take(2).ToList();

// ---------- Microsoft Store apps (roadmap step 1) ----------
var store = apps.Apps.Where(a => a.IsStore).ToList();
Check("The catalog has Microsoft Store apps", store.Count >= 5, $"{store.Count}");
Check("Store apps install from the msstore source",
    store.All(a => Winget.InstallArgs(a).SequenceEqual(new[] { "install", "--id", a.Winget, "--exact", "--source", "msstore", "--silent", "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity" })));
Check("winget apps still install from the winget source", Winget.InstallArgs(apps.Apps.First(a => a.Id == "7zip")).Contains("winget"));
Check("Popular launchers are in the catalog", new[] { "steam", "epic", "battlenet", "valorant-eu", "xbox", "revo" }.All(id => apps.Apps.Any(a => a.Id == id)));
var badStore = AppCatalog.Parse("""
{ "schema": 1, "apps": [
  { "id": "s1", "name": "S", "winget": "Not.AStoreId", "source": "msstore", "category": "C", "modes": ["personal"], "recommended": [], "licence": "free", "about": "a" },
  { "id": "s2", "name": "S", "winget": "9NKSQGP7F2NH", "category": "C", "modes": ["personal"], "recommended": [], "licence": "free", "about": "a" },
  { "id": "s3", "name": "S", "winget": "9NKSQGP7F2NX", "source": "steam", "category": "C", "modes": ["personal"], "recommended": [], "licence": "free", "about": "a" }
]}
""").Validate();
Check("A winget ID marked msstore is refused", badStore.Any(p => p.StartsWith("s1:") && p.Contains("Microsoft Store")));
Check("A Store ID without source msstore is refused", badStore.Any(p => p.StartsWith("s2:") && p.Contains("winget ID")));
Check("An unknown source is refused", badStore.Any(p => p.StartsWith("s3:") && p.Contains("source")));
var storeRefused = false;
try
{
    Winget.InstallArgs("9NKSQGP7F2NH;calc", AppEntry.StoreSource);
}
catch (ArgumentException)
{
    storeRefused = true;
}

Check("A Store ID with extra characters is refused", storeRefused);
Check("Installed-app detection reads every source", !Winget.ExportArgs("x.json").Contains("--source"));

// ---------- setting ratings and AI controls (roadmap step 2) ----------
Check("Every setting has a known rating", tweaks.Tweaks.All(x => Ratings.All.Contains(x.Rating)));
Check("Every non-safe setting explains why", tweaks.Tweaks.Where(x => x.Rating != Ratings.Safe).All(x => !string.IsNullOrWhiteSpace(x.Why)));
Check("Only safe settings are recommended", tweaks.Tweaks.Where(x => x.Recommended).All(x => x.Rating == Ratings.Safe));
Check("Recall, Paint AI and companion-app settings exist", new[] { "recall-snapshots", "recall-remove", "paint-ai", "companion-apps" }.All(id => tweaks.Tweaks.Any(x => x.Id == id)));
Check("Paint's policy key is allowed (Windows' own policy tree)", tweaks.Validate().Count == 0);
var badRating = TweakCatalog.Parse("""
{ "schema": 1, "tweaks": [
  { "id": "r1", "name": "R", "category": "C", "modes": ["personal"], "windows": "10+", "kind": "setting", "recommended": false, "restartExplorer": false, "about": "a", "rating": "spicy",
    "set": [ { "hive": "HKCU", "key": "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "name": "X", "dword": 1 } ] },
  { "id": "r2", "name": "R", "category": "C", "modes": ["personal"], "windows": "10+", "kind": "setting", "recommended": true, "restartExplorer": false, "about": "a", "rating": "care",
    "set": [ { "hive": "HKCU", "key": "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "name": "Y", "dword": 1 } ] },
  { "id": "r3", "name": "R", "category": "C", "modes": ["personal"], "windows": "10+", "kind": "setting", "recommended": false, "restartExplorer": false, "about": "a",
    "set": [ { "hive": "HKLM", "key": "Software\\Microsoft\\Windows\\CurrentVersion\\Run", "name": "Z", "text": "evil.exe" } ] }
]}
""").Validate();
Check("An unknown rating is refused", badRating.Any(p => p.StartsWith("r1:") && p.Contains("rating")));
Check("A care rating without a why is refused", badRating.Any(p => p.StartsWith("r2:") && p.Contains("needs a why")));
Check("A non-safe setting can't be recommended", badRating.Any(p => p.StartsWith("r2:") && p.Contains("only safe")));
Check("The Run key (start-up programs) is still refused", badRating.Any(p => p.StartsWith("r3:") && p.Contains("outside the allowed")));
Check("A missing rating counts as safe", TweakCatalog.Parse("""{ "schema": 1, "tweaks": [ { "id": "d", "name": "D", "category": "C", "modes": ["personal"], "windows": "10+", "kind": "setting", "recommended": false, "restartExplorer": false, "about": "a", "set": [ { "hive": "HKCU", "key": "Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "name": "X", "dword": 1 } ] } ] }""").Tweaks[0].Rating == Ratings.Safe);

// ---------- keep my settings (roadmap step 3) ----------
var driftReg = new FakeRegistry();
var driftEngine = new TweakEngine(driftReg);
var driftJournal = new UndoJournal();
var driftCatalog = new TweakCatalog(1, null, [tweak]);
Check("Nothing is drifted before Forge changed anything", driftEngine.Drifted(driftCatalog, driftJournal).Count == 0);
driftEngine.Apply(tweak, driftJournal, false);
Check("Nothing is drifted right after applying", driftEngine.Drifted(driftCatalog, driftJournal).Count == 0);
driftReg.Set("HKCU", @"Software\Test", "Existing", new RegValue(true, 9, null));
Check("A value changed back is found", driftEngine.Drifted(driftCatalog, driftJournal).Select(d => d.Id).SequenceEqual(["t1"]));
driftEngine.Apply(tweak, driftJournal, false);
Check("Re-applying clears it", driftEngine.Drifted(driftCatalog, driftJournal).Count == 0);
Check("Re-applying keeps the very first old value for undo", driftJournal.Entries.Count == 1 && !driftJournal.Find("t1")!.Before[0].Existed);
var untouched = new FakeRegistry();
Check("Settings Forge never set are never reported", new TweakEngine(untouched).Drifted(tweaks, new UndoJournal()).Count == 0);

// ---------- remove built-in apps (roadmap step 4) ----------
var bloatCat = BloatCatalog.Parse(File.ReadAllText(RepoFile("catalog/bloat.json")));
Check("Built-in app list loads", bloatCat.Apps.Count >= 8, $"{bloatCat.Apps.Count}");
Check("Built-in app list has no problems", bloatCat.Validate().Count == 0, string.Join(" | ", bloatCat.Validate()));
Check("Every built-in app can be reinstalled from the Store", bloatCat.Apps.All(a => a.Store.Length == 12));
Check("The Copilot app is on the list and rated care", bloatCat.Apps.Any(a => a.Package == "Microsoft.Copilot" && a.Rating == Ratings.Care));
Check("Remove command targets exactly one package", AppxRemover.RemoveArgs("Clipchamp.Clipchamp")[^1] == "Get-AppxPackage -Name 'Clipchamp.Clipchamp' | Remove-AppxPackage -ErrorAction Stop");
var appxRefused = false;
try
{
    AppxRemover.RemoveArgs("Microsoft.*'; Remove-Item C:\\ -Recurse; '");
}
catch (ArgumentException)
{
    appxRefused = true;
}

Check("A package name with wildcards or quotes is refused", appxRefused);
Check("Wildcards can't sneak in through the catalog", BloatCatalog.Parse("""{ "schema": 1, "apps": [ { "id": "x", "name": "X", "package": "Microsoft.*", "store": "9NBLGGH4R32N", "rating": "safe", "about": "a" } ] }""").Validate().Count > 0);
var listProc = new ListingProcesses(["Clipchamp.Clipchamp", "Microsoft.BingNews", "garbage line with spaces"]);
var listed = await new AppxRemover(listProc, "powershell.exe").InstalledAsync();
Check("Installed built-in apps are read, junk lines ignored", listed.Count == 2 && listed.Contains("microsoft.bingnews"));
var removeCalls = new List<string>();
var bloatExtras = new RunExtras(false, null, bloatCat.Apps.Take(2).ToList(), b => { removeCalls.Add(b.Id); return Task.FromResult((true, "Removed.")); });
var bloatPlan = SetupRunner.Plan([], [], bloatExtras);
Check("Removals are planned after everything else", bloatPlan.Count == 2 && bloatPlan.All(p => p.Kind == PlanItem.Remove));
var bloatRunner = new SetupRunner(new FakeProcesses(), new TweakEngine(new FakeRegistry()), _ => { });
var bloatTest = await bloatRunner.RunAsync([], [], new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), true, CancellationToken.None, bloatExtras);
Check("Test mode removes nothing", removeCalls.Count == 0 && bloatTest.WouldRun == 2);
var bloatLive = await bloatRunner.RunAsync([], [], new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), false, CancellationToken.None, bloatExtras);
Check("A real run removes each picked app once", removeCalls.Count == 2 && bloatLive.Done == 2);
var journalWithRemoved = new UndoJournal();
journalWithRemoved.RemovedApps.Add(new RemovedApp("news", "Microsoft.BingNews", "9WZDNCRFHVFW", DateTimeOffset.Now));
var tmpJ = Path.Combine(Path.GetTempPath(), "forge-j-" + Guid.NewGuid().ToString("N") + ".json");
journalWithRemoved.Save(tmpJ);
Check("Removed apps survive in the undo journal", UndoJournal.Load(tmpJ).RemovedApps.Single().Store == "9WZDNCRFHVFW");
File.Delete(tmpJ);

// ---------- search all of winget, updates, copy as script (roadmap steps 5 and 6) ----------
var searchOut = "   - \r   \\ \r" + """
Name                Id                          Version  Match              Source
----------------------------------------------------------------------------------
Visual Studio Code  Microsoft.VisualStudioCode  1.96.0   Moniker: vscode    winget
VSCodium            VSCodium.VSCodium           1.95.3   Tag: vscode        winget
Very Long Name App  Some.Publisher.VeryLongPac…  2.0                         winget
""";
var found = Winget.Packages(searchOut);
Check("winget search table is read", found.Count == 2 && found[0].Id == "Microsoft.VisualStudioCode" && found[1].Name == "VSCodium", string.Join(",", found.Select(f => f.Id)));
Check("A cut-off ID (ends in …) is dropped, never guessed", found.All(f => !f.Id.EndsWith('…')));
var upgradeOut = """
Name               Id                Version   Available  Source
-----------------------------------------------------------------
Mozilla Firefox    Mozilla.Firefox   133.0     134.0.1    winget
7-Zip              7zip.7zip         23.01     24.09      winget
2 upgrades available.
""";
var ups = Winget.Packages(upgradeOut);
Check("winget upgrade table is read with versions", ups.Count == 2 && ups[0].Available == "134.0.1" && ups[1].Version == "23.01");
Check("Nothing is read from output without a table", Winget.Packages("No installed package found matching input criteria.").Count == 0);
Check("Search is one argument, never shell text", Winget.SearchArgs("visual studio code")[1] == "visual studio code");
var tooShort = false;
try
{
    Winget.SearchArgs("a");
}
catch (ArgumentException)
{
    tooShort = true;
}

Check("A one-letter search is refused", tooShort);
Check("Update uses winget upgrade", Winget.UpgradeArgs("Mozilla.Firefox").Take(4).SequenceEqual(new[] { "upgrade", "--id", "Mozilla.Firefox", "--exact" }));
var upd = AppEntry.ForUpdate("Mozilla Firefox", "Mozilla.Firefox", "133.0", "134.0.1");
var updProc = new FakeProcesses();
await new SetupRunner(updProc, new TweakEngine(new FakeRegistry()), _ => { }).RunAsync([upd], [], new UndoJournal(), () => { }, () => Task.FromResult<IReadOnlySet<string>>(new HashSet<string>()), false, CancellationToken.None);
Check("An update row runs winget upgrade, not install", updProc.Calls.Select(c => c.Args[0]).SequenceEqual(["search", "upgrade"]));
Check("Update rows carry no licence badge", Licences.Label(upd.Licence) == "" && !Licences.NeedsBusinessCheck(upd.Licence));
var srch = AppEntry.FromSearch("VSCodium", "VSCodium.VSCodium");
Check("Search results are marked not reviewed", Licences.Label(srch.Licence) == "Not reviewed by Forge");
Check("The catalog file can't use the not-reviewed licence", AppCatalog.Parse("""{ "schema": 1, "apps": [ { "id": "x", "name": "X", "winget": "A.B", "category": "C", "modes": ["personal"], "recommended": [], "licence": "unknown", "about": "a" } ] }""").Validate().Any(p => p.Contains("licence")));
var script = Scripts.ToPowerShell([apps.Apps.First(a => a.Id == "7zip"), apps.Apps.First(a => a.Id == "whatsapp"), upd], [tweaks.Tweaks[0]], "Forge Setup test", DateTimeOffset.Now);
Check("Script installs winget apps", script.Contains("@{ Verb = 'install'; Id = '7zip.7zip'; Source = 'winget' }"));
Check("Script installs Store apps from msstore", script.Contains("Id = '9NKSQGP7F2NH'; Source = 'msstore'"));
Check("Script upgrades update rows", script.Contains("@{ Verb = 'upgrade'; Id = 'Mozilla.Firefox'"));
Check("Script lists settings as comments only", script.Contains("#   " + tweaks.Tweaks[0].Name) && !script.Contains("reg add"));
var evil = false;
try
{
    Scripts.ToPowerShell([new AppEntry("e", "E", "A.B'; Remove-Item C:\\ -Recurse; '", "C", ["personal"], [], "free", "a")], [], "t", DateTimeOffset.Now);
}
catch (ArgumentException)
{
    evil = true;
}

Check("A quote in an ID can't break out of the script", evil);

// ---------- clean uninstall and 14-day quarantine (0.4, D-022) ----------
var npp = new InstalledProgram(@"HKLM\X", "Notepad++ (64-bit x64)", "Notepad++ Team", "8.9", @"C:\Program Files\Notepad++", "\"C:\\Program Files\\Notepad++\\uninstall.exe\"", "\"C:\\Program Files\\Notepad++\\uninstall.exe\" /S", null);
Check("Quiet uninstall is preferred", npp.UninstallCommand() is { Quiet: true, File: @"C:\Program Files\Notepad++\uninstall.exe", Arguments: "/S" });
var msi = npp with { MsiProductCode = "{23170F69-40C1-2702-2409-000001000000}" };
Check("MSI products use msiexec /x quietly", msi.UninstallCommand() is { File: "msiexec.exe", Arguments: "/x {23170F69-40C1-2702-2409-000001000000} /qn /norestart" });
Check("Unquoted commands split at .exe", CommandLine.Split(@"C:\Program Files (x86)\App\unins000.exe /SILENT") is { File: @"C:\Program Files (x86)\App\unins000.exe", Arguments: "/SILENT" });
Check("A program name loses versions and bitness", LeftoverRules.Stem("Notepad++ (64-bit x64)") == "notepad++" && LeftoverRules.Stem("7-Zip 24.09 (x64)") == "7zip" && LeftoverRules.Stem("VLC media player") == "vlcmediaplayer");
Check("Its own folder matches", LeftoverRules.FolderMatches("Notepad++", npp));
Check("A general folder never matches", !LeftoverRules.FolderMatches("Microsoft", npp) && !LeftoverRules.FolderMatches("Google", npp) && !LeftoverRules.FolderMatches("Temp", npp));
Check("A short or unrelated folder doesn't match", !LeftoverRules.FolderMatches("Not", npp) && !LeftoverRules.FolderMatches("Paint.NET", npp));
var vlc = new InstalledProgram(@"HKLM\Y", "VLC media player", "VideoLAN", "3.0", null, null, null, null);
Check("A word-start of the name matches (vlc for VLC media player)", LeftoverRules.FolderMatches("vlc", vlc) is false && LeftoverRules.FolderMatches("VLC media", vlc));
var win = new KnownRoots(@"C:\Windows", @"C:\Program Files", @"C:\Program Files (x86)", @"C:\ProgramData", @"C:\Users", @"C:\Users\me", @"C:\Users\me\AppData\Roaming", @"C:\Users\me\AppData\Local");
Check("Windows is protected", LeftoverRules.IsProtected(@"C:\Windows\System32\drivers", win));
Check("Program Files itself is protected", LeftoverRules.IsProtected(@"C:\Program Files", win) && LeftoverRules.IsProtected(@"C:\Program Files\", win));
Check("Common Files, Microsoft folders and WindowsApps are protected", LeftoverRules.IsProtected(@"C:\Program Files\Common Files\Thing", win) && LeftoverRules.IsProtected(@"C:\Program Files\Microsoft Office", win) && LeftoverRules.IsProtected(@"C:\Program Files\WindowsApps\x", win));
Check("A whole user profile and network paths are protected", LeftoverRules.IsProtected(@"C:\Users\someone", win) && LeftoverRules.IsProtected(@"\\server\share\x", win) && LeftoverRules.IsProtected(@"D:\", win));
Check("A program's own folder is not protected", !LeftoverRules.IsProtected(@"C:\Program Files\Notepad++", win) && !LeftoverRules.IsProtected(@"C:\Users\me\AppData\Roaming\Notepad++", win));
Check("Program files are safe, personal data needs care", LeftoverRules.Rate(FindKind.Folder, @"C:\Program Files\Notepad++", win, false).Rating == Ratings.Safe && LeftoverRules.Rate(FindKind.Folder, @"C:\Users\me\AppData\Roaming\Notepad++", win, false).Rating == Ratings.Care && LeftoverRules.Rate(FindKind.RegistryKey, @"HKCU\Software\X", win, false).Rating == Ratings.Care);

Check("Notepad++ never matches Windows' own Notepad", !LeftoverRules.FolderMatches("Notepad", npp) && LeftoverRules.FolderMatches("Notepad++", npp));
Check("A program's Start menu shortcut is not protected", !LeftoverRules.IsProtected(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Notepad++.lnk", win));
Check("Microsoft's own Start menu shortcuts stay protected", LeftoverRules.IsProtected(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Microsoft Edge.lnk", win) && LeftoverRules.IsProtected(@"C:\ProgramData\Microsoft\Windows\Start Menu\Programs", win));
// The quarantine itself, on real folders in a temp directory.
var qBase = Path.Combine(Path.GetTempPath(), "forge-q-" + Guid.NewGuid().ToString("N"));
var fakeRoots = new KnownRoots(Path.Combine(qBase, "Windows"), Path.Combine(qBase, "PF"), null, Path.Combine(qBase, "PD"), Path.Combine(qBase, "Users"), Path.Combine(qBase, "Users", "me"), Path.Combine(qBase, "Users", "me", "Roaming"), Path.Combine(qBase, "Users", "me", "Local"));
var leftoverDir = Path.Combine(fakeRoots.AppData, "Notepad++");
Directory.CreateDirectory(leftoverDir);
File.WriteAllText(Path.Combine(leftoverDir, "config.xml"), "<settings/>");
var shortcut = Path.Combine(qBase, "Start", "Notepad++.lnk");
Directory.CreateDirectory(Path.GetDirectoryName(shortcut)!);
File.WriteAllText(shortcut, "lnk");
var winDir = Path.Combine(fakeRoots.Windows, "System32");
Directory.CreateDirectory(winDir);
var regFake = new FakeRegBackup();
regFake.Keys.Add(@"HKCU\Software\Notepad++");
var qstore = new QuarantineStore(Path.Combine(qBase, "Q"), regFake);
var t0 = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
var (batch, problems) = qstore.Add("Notepad++", [
    new Leftover(FindKind.Folder, leftoverDir, Ratings.Care, "", 0),
    new Leftover(FindKind.Shortcut, shortcut, Ratings.Safe, "", 0),
    new Leftover(FindKind.RegistryKey, @"HKCU\Software\Notepad++", Ratings.Care, "", 0),
    new Leftover(FindKind.Folder, winDir, Ratings.Safe, "", 0)], fakeRoots, t0);
Check("Leftovers move into quarantine", !Directory.Exists(leftoverDir) && !File.Exists(shortcut) && batch.Items.Count == 3);
Check("Registry keys are exported before they're deleted", regFake.Exported.Count == 1 && !regFake.Keys.Contains(@"HKCU\Software\Notepad++"));
Check("A protected path is refused even if a scan offered it", Directory.Exists(winDir) && problems.Any(p => p.Contains("protected")));
Check("A batch is kept for 14 days", batch.Expires == t0.AddDays(14));
var store2 = new QuarantineStore(Path.Combine(qBase, "Q"), regFake);
store2.Load();
Check("Quarantine survives a restart of the app", store2.Batches.Single().Items.Count == 3);
Check("Nothing is purged before day 14", store2.Purge(t0.AddDays(13)) == 0 && store2.Batches.Count == 1);
var restoreProblems = store2.Restore(batch.Id);
Check("Restore puts files, shortcuts and registry back", restoreProblems.Count == 0 && File.Exists(Path.Combine(leftoverDir, "config.xml")) && File.Exists(shortcut) && regFake.Keys.Contains(@"HKCU\Software\Notepad++"));
Check("A restored batch leaves the quarantine", store2.Batches.Count == 0);
var (batch2, _) = store2.Add("Notepad++", [new Leftover(FindKind.Folder, leftoverDir, Ratings.Care, "", 0)], fakeRoots, t0);
Check("On day 14 the next start deletes it for good", store2.Purge(t0.AddDays(14)) == 1 && !Directory.Exists(Path.Combine(qBase, "Q", batch2.Id)) && !Directory.Exists(leftoverDir));
Directory.Delete(qBase, recursive: true);

// ---------- resume after reboot (0.4, D-023) ----------
var rs = new ResumeState { Mode = ModeKeys.Personal, Apps = ["7zip", "vlc"], Settings = ["file-extensions"], Remove = ["news"], UpgradeAll = true, Started = t0 };
var rsFile = Path.Combine(Path.GetTempPath(), "forge-resume-" + Guid.NewGuid().ToString("N") + ".json");
rs.Save(rsFile);
var rs2 = ResumeState.Load(rsFile)!;
Check("Resume state survives a restart", rs2.Apps.SequenceEqual(["7zip", "vlc"]) && rs2.Settings.Count == 1 && rs2.Remove.Count == 1 && rs2.UpgradeAll && rs2.ModeValue == SetupMode.Personal);
rs2.Finished(new PlanItem(PlanItem.App, "7zip", "7-Zip"));
rs2.Finished(new PlanItem(PlanItem.Tweak, "file-extensions", "x"));
rs2.Finished(PlanItem.UpgradeAll);
Check("Finished items are never resumed", rs2.Apps.SequenceEqual(["vlc"]) && rs2.Settings.Count == 0 && !rs2.UpgradeAll && !rs2.IsEmpty);
rs2.Finished(new PlanItem(PlanItem.App, "vlc", "VLC"));
rs2.Finished(new PlanItem(PlanItem.Remove, "news", "Remove News"));
Check("Nothing left means nothing to resume", rs2.IsEmpty);
Check("A run that stopped days ago isn't resumed", rs.IsStale(t0.AddDays(4)) && !rs.IsStale(t0.AddHours(30)));
File.WriteAllText(rsFile, "{ broken");
Check("A broken resume file is ignored, not a crash", ResumeState.Load(rsFile) is null);
ResumeState.Clear(rsFile);
Check("Clearing removes the file", !File.Exists(rsFile) && ResumeState.Load(rsFile) is null);

// ---------- unattended mode (0.5, D-024) ----------
var so = StartOptions.Parse(["--loadout", "office.forge.json", "--run", "--yes", "--exit"]);
Check("--loadout --run --yes --exit is read", so.Loadout == "office.forge.json" && so.Run && so.Yes && so.Exit && !so.Test && so.Unattended, string.Join(" ", so.Problems));
Check("Options are not case sensitive", StartOptions.Parse(["--LOADOUT", "a.json", "--Run", "--TEST"]) is { Run: true, Test: true, Unattended: true });
Check("--run without a loadout is refused", StartOptions.Parse(["--run"]) is { Unattended: false, Problems.Count: 1 });
Check("--yes or --exit without --run is refused", StartOptions.Parse(["--loadout", "a.json", "--yes"]).Problems.Count == 1 && StartOptions.Parse(["--exit"]).Problems.Count == 1);
Check("--loadout without a file is refused", StartOptions.Parse(["--loadout", "--run"]).Problems.Any(p => p.Contains("needs a file")));
Check("An unknown option is reported, not ignored", StartOptions.Parse(["--loadout", "a.json", "--run", "--yse"]) is { Unattended: false } u && u.Problems.Any(p => p.Contains("--yse")));
Check("--run never works with --selfcheck", !StartOptions.Parse(["--selfcheck", "out", "--loadout", "a.json", "--run"]).Unattended);
Check("--selfcheck and --resume still work", StartOptions.Parse(["--selfcheck", "out"]) is { SelfCheck: "out", Problems.Count: 0 } && StartOptions.Parse(["--selfcheck"]).SelfCheck == "selfcheck" && StartOptions.Parse(["--resume"]) is { Resume: true, Problems.Count: 0 });
Check("No options is a normal start", StartOptions.Parse([]) is { Run: false, Problems.Count: 0 });
Check("Exit codes: 0 clean, 1 a failure", ExitCodes.For(new RunSummary(3, 1, 0, 0, 0, false)) == 0 && ExitCodes.For(new RunSummary(3, 1, 0, 1, 0, false)) == 1 && ExitCodes.Refused == 2);

var ciLoadout = Loadout.Parse("""{ "schema": 1, "name": "CI office", "mode": "business", "apps": ["7zip", "vlc"], "settings": [] }""");
Check("The CI unattended loadout loads cleanly", ciLoadout.Check(apps, tweaks) is { Errors.Count: 0, Unknown.Count: 0 } && ciLoadout.MadeWith is null);

// ---------- hand-over report (0.5, D-025) ----------
var rep = new HandOverReport("0.5.0", "PC<1>", "Windows 11 Pro 24H2", @"PC1\anna", "Business", false, true,
    t0, t0.AddMinutes(7).AddSeconds(5),
    [
        new ReportLine(PlanItem.App, "7-Zip", ItemState.Done, "Installed."),
        new ReportLine(PlanItem.App, "Chrome", ItemState.AlreadyThere, ""),
        new ReportLine(PlanItem.App, "Zoom <script>", ItemState.Failed, "winget 0x8a15000f & more"),
        new ReportLine(PlanItem.Tweak, "File extensions", ItemState.Waiting, ""),
    ],
    ["A restart is needed to finish."]);
var needs = rep.NeedsAPerson();
Check("Report lists what still needs a person", needs.Count == 3 && needs[0].Contains("Zoom") && needs[1].Contains("not finished") && needs[2].Contains("restart"), string.Join(" | ", needs));
var html = rep.ToHtml();
Check("Report escapes names (no HTML from app names)", !html.Contains("<script>") && html.Contains("Zoom &lt;script&gt;") && html.Contains("0x8a15000f &amp; more"));
Check("Report has no scripts or outside links", !html.Contains("<script") && !html.Contains("http://") && !html.Contains("https://") && html.Contains("default-src 'none'"));
Check("Report shows counts, time and unattended", html.Contains("<b>1</b><span>done</span>") && html.Contains("7 min 5 s") && html.Contains("unattended"));
Check("Report file name is safe and dated", rep.FileName == $"Forge report PC_1_ {t0.AddMinutes(7).AddSeconds(5).ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture)}.html" && rep.FileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0, rep.FileName);
var testRep = rep with { TestMode = true, Lines = [new ReportLine(PlanItem.App, "7-Zip", ItemState.WouldRun, "")], Notes = [] };
Check("A test report says nothing was changed", testRep.ToHtml().Contains("nothing was installed or changed") && testRep.FileName.EndsWith("(test).html") && testRep.NeedsAPerson().Count == 0);
Check("Two runs in the same minute get two reports (D-027)", rep.FileName != (rep with { Finished = rep.Finished.AddSeconds(3) }).FileName);
Check("Text report has every item", rep.ToText().Contains("Failed") && rep.ToText().Contains("Already there") && rep.ToText().Contains("Still needs a person"));

// ---------- my apps (D-026) ----------
var mine = new MyAppList();
Check("A winget app can be added to My apps", mine.Add(new MyApp("Vencord.Vesktop", " Vesktop "), out _) && mine.Apps[0].Name == "Vesktop");
Check("The same app isn't added twice (any case)", !mine.Add(new MyApp("vencord.vesktop", "Vesktop"), out var dupWhy) && dupWhy.Contains("already"));
Check("Store IDs are accepted", mine.Add(new MyApp("9NKSQGP7F2NH", "WhatsApp", AppEntry.StoreSource), out _));
foreach (var notId in new[] { "", "-e", "--override", "a b", "x;calc", "..\\evil", "a..b", "Pub/App", new string('a', 130) })
{
    Check($"Not a package ID, refused: '{(notId.Length > 20 ? notId[..20] + "..." : notId)}'", !mine.Add(new MyApp(notId, "X"), out _));
}

Check("A strange source is refused", !mine.Add(new MyApp("Some.App", "X", "https://evil"), out _));
var myEntry = mine.Apps[0].ToEntry();
Check("My app shows as Not reviewed, in both modes", myEntry.Id == "my:Vencord.Vesktop" && myEntry.Licence == Licences.Unknown && myEntry.Category == "My apps"
    && myEntry.ShownIn(SetupMode.Business) && myEntry.ShownIn(SetupMode.Personal) && myEntry.Source is null);
Check("A Store app keeps its source", mine.Apps[1].ToEntry().IsStore);
Check("Install args for my app are a plain winget install", string.Join(" ", Winget.InstallArgs(myEntry)).Contains("Vencord.Vesktop"));
var myFile = Path.Combine(Path.GetTempPath(), "forge-myapps-" + Guid.NewGuid().ToString("N") + ".json");
mine.Save(myFile);
Check("My apps survive a restart", MyAppList.Load(myFile).Apps.Count == 2);
File.WriteAllText(myFile, """{ "schema": 1, "apps": [ { "winget": "Good.App", "name": "Good" }, { "winget": "--force", "name": "Bad" }, { "winget": "Good.App", "name": "Twice" } ] }""");
Check("A hand-edited file only keeps valid, unique apps", MyAppList.Load(myFile).Apps is [{ Winget: "Good.App" }]);
File.WriteAllText(myFile, "{ broken");
Check("A broken My apps file is ignored, not a crash", MyAppList.Load(myFile).Apps.Count == 0);
File.Delete(myFile);
Check("Removing an app works", mine.Remove("VENCORD.VESKTOP") && !mine.Contains("Vencord.Vesktop"));

var withMine = Loadout.Create("Mine", SetupMode.Business, ["chrome", "my:Vencord.Vesktop"], [], "test", [new MyApp("Vencord.Vesktop", "Vesktop")]);
var withMineBack = Loadout.Parse(withMine.ToJson());
Check("A loadout carries your own apps", withMineBack.MyApps is [{ Winget: "Vencord.Vesktop" }] && withMineBack.Check(apps, tweaks) is { Errors.Count: 0, Unknown.Count: 0 },
    string.Join(" ", withMineBack.Check(apps, tweaks).Unknown));
Check("A loadout without own apps has no MyApps field", !Loadout.Create("Plain", SetupMode.Business, ["chrome"], [], "t").ToJson().Contains("myApps", StringComparison.OrdinalIgnoreCase)
    || Loadout.Create("Plain", SetupMode.Business, ["chrome"], [], "t").MyApps is null);
var badMine = Loadout.Parse("""{ "schema": 1, "name": "x", "mode": "business", "apps": ["my:--force"], "settings": [], "myApps": [ { "winget": "--force", "name": "x" } ] }""");
Check("A loadout with a bad own app is refused", badMine.Check(apps, tweaks).Errors.Count == 1);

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
        return Task.FromResult(args[0] == "search" ? 0 : ExitCode);
    }
}

/// <summary>Throws instead of starting winget the first few times, like Windows does while App Installer updates.</summary>
internal sealed class FlakyProcesses(int failures) : IProcessRunner
{
    public int Tries { get; private set; }

    public Exception Error { get; init; } = new System.ComponentModel.Win32Exception(1920, "The file cannot be accessed by the system.");

    public Task<int> RunAsync(string file, IReadOnlyList<string> args, Action<string> onLine, CancellationToken ct)
    {
        if (args[0] == "search")
        {
            return Task.FromResult(0);
        }

        Tries++;
        if (Tries <= failures)
        {
            throw Error;
        }

        onLine("Successfully installed");
        return Task.FromResult(0);
    }
}

internal sealed class ListingProcesses(IReadOnlyList<string> lines) : IProcessRunner
{
    public Task<int> RunAsync(string file, IReadOnlyList<string> args, Action<string> onLine, CancellationToken ct)
    {
        foreach (var l in lines)
        {
            onLine(l);
        }

        return Task.FromResult(0);
    }
}

internal sealed class FakeRegBackup : IRegistryBackup
{
    public HashSet<string> Keys { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Exported { get; } = [];

    public bool Exists(string keyPath) => Keys.Contains(keyPath);

    public void Export(string keyPath, string regFile)
    {
        File.WriteAllText(regFile, keyPath);
        Exported.Add(keyPath);
    }

    public void Delete(string keyPath) => Keys.Remove(keyPath);

    public void Import(string regFile) => Keys.Add(File.ReadAllText(regFile));
}
