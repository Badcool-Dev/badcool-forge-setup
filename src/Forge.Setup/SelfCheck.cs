using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BadcoolForge.Setup.Core;

namespace BadcoolForge.Setup;

/// <summary>
/// <c>BadcoolForgeSetup.exe --selfcheck &lt;folder&gt;</c>: the real window drives itself on a throwaway PC
/// (GitHub Actions). It screenshots every screen in both modes, does a REAL run (3 small apps, 3 settings),
/// checks they landed, undoes the settings, checks they are gone, writes report.md and exits 0 (all passed) or 1.
/// Never run it on a PC you care about: it really installs and changes things.
/// </summary>
internal static class SelfCheck
{
    private static readonly string[] Apps = ["7zip", "notepadpp", "vlc"];
    private static readonly string[] Settings = ["file-extensions", "language-list", "advertising-id"];

    public static async Task RunAsync(MainWindow w, string folder)
    {
        var report = new StringBuilder();
        var pass = 0;
        var fail = 0;

        void Check(string name, bool ok, string detail = "")
        {
            if (ok)
            {
                pass++;
            }
            else
            {
                fail++;
            }

            report.AppendLine($"| {(ok ? "PASS" : "**FAIL**")} | {name} | {detail} |");
        }

        report.AppendLine("# Forge Setup self-check");
        report.AppendLine();
        report.AppendLine($"PC: `{Environment.MachineName}`, {SystemInfo.WindowsName()} (build {SystemInfo.Build}), {DateTime.Now:yyyy-MM-dd HH:mm}");
        report.AppendLine();
        report.AppendLine("| Result | Check | Detail |");
        report.AppendLine("|---|---|---|");

        var exit = 1;
        try
        {
            await w.Ready;
            Check("Window opened, catalog loaded and checked", true);
            Check("winget works", w.WingetOk);
            Check("Update check ran without crashing", w.UpdateCheckAnswered is not null,
                w.UpdateCheckAnswered == true ? $"GitHub answered; offered: {w.OfferedUpdate?.Tag ?? "nothing newer"}" : "offline or rate-limited");

            // ---- business mode: screens only
            w.ChooseMode(SetupMode.Business);
            await Shot(w, folder, "01-business-who");
            w.Show(MainWindow.StepApps);
            await Shot(w, folder, "02-business-apps");
            Check("Business mode hides games", w.AppItems.All(a => a.Category != "Gaming"));
            w.SelectedOnly.IsChecked = true;
            Check("Selected only matches the plan", w.AppList.Items.Count == w.AppItems.Count(a => a.IsChecked));
            w.SearchBox.Text = "NoSuchApp-152549543";
            Check("Unmatched search shows no apps", w.AppList.Items.Count == 0);
            w.SelectedOnly.IsChecked = false;
            w.SearchBox.Clear();
            Check("Clearing filters restores the catalog", w.AppList.Items.Count == w.AppItems.Count());
            w.Show(MainWindow.StepSettings);
            await Shot(w, folder, "03-business-settings");
            Check("Business mode offers no Windows settings", w.TweakItems.Count == 0);
            w.SetTestMode(true);
            w.Show(MainWindow.StepRun);
            await Shot(w, folder, "04-business-review");

            // ---- personal mode: screens, then a real run
            w.Show(MainWindow.StepMode);
            w.ChooseMode(SetupMode.Personal);
            await Shot(w, folder, "05-personal-who");
            w.Show(MainWindow.StepApps);
            w.PickOnly(Apps, Settings);
            await Shot(w, folder, "06-personal-apps");

            var loadoutFile = Path.Combine(folder, "selfcheck.forge.json");
            Check("Loadout saved", w.SaveLoadoutTo(loadoutFile) && File.Exists(loadoutFile));
            w.PickOnly([], []);
            Check("Loadout loaded back", w.LoadLoadoutFrom(loadoutFile)
                && w.AppItems.Count(a => a.IsChecked) == Apps.Length && w.TweakItems.Count(t => t.IsChecked) == Settings.Length);

            await w.SearchAllAsync("notepad");
            Check("Search all of winget finds apps outside the catalog", w.SearchResultCount > 0, $"{w.SearchResultCount} found");
            await Shot(w, folder, "06b-winget-search");
            var found = w.AppItems.FirstOrDefault(a => a.IsSearchResult);
            Check("A search result can be added to My apps", found is not null && w.AddToMyApps(found) && w.MyAppCount == 1, found?.Entry.Winget ?? "no result");
            var mine = w.AppItems.FirstOrDefault(a => a.IsMine);
            if (mine is not null)
            {
                mine.IsChecked = true;
                var myLoadout = Path.Combine(folder, "my-apps.forge.json");
                Check("A loadout carries My apps", w.SaveLoadoutTo(myLoadout) && File.ReadAllText(myLoadout).Contains(mine.Entry.Winget, StringComparison.Ordinal));
                w.ShowCategory(MyApp.Category);
                await Shot(w, folder, "06d-my-apps");
                w.ShowCategory("All");
                Check("Remove takes it off My apps", w.RemoveFromMyApps(mine) && w.MyAppCount == 0);
            }
            await w.CheckUpdatesAsync();
            Check("Update list read from winget", true, $"{w.UpdateCount} updates on this machine");
            await Shot(w, folder, "06c-updates");
            Check("Personal mode shows games", w.AppItems.Any(a => a.Category == "Gaming"));
            w.Show(MainWindow.StepSettings);
            await Shot(w, folder, "07-personal-settings");
            Check("Personal mode offers Windows settings", w.TweakItems.Count > 0, $"{w.TweakItems.Count} settings");
            for (var wait = 0; wait < 40 && !w.BuiltInApplistReady; wait++)
            {
                await Task.Delay(250);
            }

            Check("Built-in app list read from Windows", w.BuiltInApplistReady);
            w.ShowBloatTab();
            await Shot(w, folder, "07b-built-in-apps");

            w.SetTestMode(true);
            w.Show(MainWindow.StepRun);
            await w.RunPlanAsync();
            await Shot(w, folder, "08-test-mode-done");
            Check("Test mode installed nothing and changed nothing",
                w.PlanRows.All(r => r.State is ItemState.WouldRun or ItemState.AlreadyThere) && w.JournalCount == 0);

            w.SetTestMode(false);
            w.Show(MainWindow.StepRun);
            await Shot(w, folder, "09-real-review");
            Check("Plan starts with a restore point when settings are picked", w.PlanRows.FirstOrDefault()?.Item.Kind == PlanItem.Restore);
            var running = w.RunPlanAsync();
            await Task.Delay(3500);
            await Shot(w, folder, "10a-heating");
            await running;
            await Shot(w, folder, "10-real-done");
            Check("Progress includes successful steps", w.RunProgress.Value == w.PlanRows.Count
                && w.RunProgress.Value == w.RunProgress.Maximum && w.PlanRows.Any(r => r.State == ItemState.Done));
            var restoreRow = w.PlanRows.FirstOrDefault(r => r.Item.Kind == PlanItem.Restore);
            Check("Restore point handled without failing the run", restoreRow?.State is ItemState.Done or ItemState.Skipped,
                $"{restoreRow?.StateText}: {restoreRow?.Detail}");

            var installed = await w.InstalledAppsAsync();
            foreach (var id in Apps)
            {
                var app = w.AppItems.First(a => a.Entry.Id == id).Entry;
                Check($"Installed for real: {app.Name}", installed.Contains(app.Winget), app.Winget);
            }

            foreach (var id in Settings)
            {
                var t = w.TweakItems.First(x => x.Entry.Id == id).Entry;
                Check($"Setting applied: {t.Name}", w.IsApplied(t));
            }

            Check("Undo journal has the 3 settings", w.JournalCount == Settings.Length, $"{w.JournalCount} entries");
            var handOver = w.LastReportPath is { } rp && File.Exists(rp) ? File.ReadAllText(rp) : "";
            Check("A hand-over report was written with every item", handOver.Contains("Hand-over report") && w.PlanRows.All(r => handOver.Contains(System.Net.WebUtility.HtmlEncode(r.Title))),
                w.LastReportPath ?? "none");
            if (w.LastReportPath is { } reportFile)
            {
                File.Copy(reportFile, Path.Combine(folder, "hand-over-report.html"), overwrite: true);
            }

            Check("No settings changed back right after the run", w.CheckDrift() == 0);

            // Keep my settings: change one value back like a Windows update would, and see that Forge notices.
            new WindowsRegistryStore().WriteDword("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 1);
            Check("A setting changed back is noticed", w.CheckDrift() == 1);
            w.Show(MainWindow.StepSettings);
            await Shot(w, folder, "11-settings-after-run");
            w.UndoAll();
            await Shot(w, folder, "12-after-undo-all");
            foreach (var id in Settings)
            {
                var t = w.TweakItems.First(x => x.Entry.Id == id).Entry;
                Check($"Undo put back: {t.Name}", !w.IsApplied(t));
            }

            Check("Undo journal is empty after Undo all", w.JournalCount == 0);

            // ---- 0.4 Clean uninstall with the 14-day quarantine, on a real program
            var fakeLeftover = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Notepad++");
            Directory.CreateDirectory(fakeLeftover);
            File.WriteAllText(Path.Combine(fakeLeftover, "selfcheck-settings.xml"), "<forge-selfcheck/>");
            w.OpenUninstall();
            await Shot(w, folder, "13-uninstall-programs");
            Check("Installed programs are listed", w.ProgramCount > 0, $"{w.ProgramCount} programs");
            var npp = w.ProgramItems.FirstOrDefault(p => p.Name.StartsWith("Notepad++", StringComparison.OrdinalIgnoreCase));
            Check("Notepad++ (installed by this run) is in the list", npp is not null);
            if (npp is not null)
            {
                await w.UninstallAndScanAsync(npp);
                await Shot(w, folder, "14-uninstall-leftovers");
                Check("Uninstall finished and leftovers were found", w.LeftoverCount > 0, string.Join(" | ", w.LeftoverItems.Select(l => l.Path)));
                Check("Its settings folder in AppData is found and rated care", w.LeftoverItems.Any(l => l.Path.Equals(fakeLeftover, StringComparison.OrdinalIgnoreCase) && l.Rating == Ratings.Care));
                w.TickAllLeftovers();
                var moved = w.QuarantinePicked();
                await Shot(w, folder, "15-quarantine");
                Check("Leftovers moved to quarantine", moved > 0 && !Directory.Exists(fakeLeftover) && w.BatchCount == 1, $"{moved} moved");
                if (w.BatchItems.FirstOrDefault() is { } batch)
                {
                    var problems = w.RestoreBatch(batch.Batch.Id);
                    await Shot(w, folder, "16-quarantine-restored");
                    Check("Restore puts the leftovers back", problems.Count == 0 && File.Exists(Path.Combine(fakeLeftover, "selfcheck-settings.xml")) && w.BatchCount == 0,
                        string.Join(" ", problems));
                }
            }
            // ---- 0.4 resume after reboot: a run that stopped halfway comes back ticked, never auto-run
            new ResumeState { Mode = ModeKeys.Personal, Apps = ["7zip"], Settings = ["end-task"], Started = DateTimeOffset.Now }.Save(w.ResumeFile);
            var resumed = await w.CheckResumeAsync();
            await Shot(w, folder, "17-resume-after-restart");
            Check("An unfinished run comes back on the run step with the leftover items", resumed && w.PlanRows.Any(r => r.Item.Id == "7zip"),
                string.Join(", ", w.PlanRows.Select(r => r.Item.Id)));
            Check("It shows the carry-on countdown", w.ResumeCountdownShown);
            w.CancelResumeCountdown();
            Check("Esc or a click stops the countdown", !w.ResumeCountdownShown && w.PlanRows.All(r => r.State == ItemState.Waiting));
            ResumeState.Clear(w.ResumeFile);

            exit = fail == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Check("Self-check finished without an error", false, ex.Message.ReplaceLineEndings(" "));
            File.WriteAllText(Path.Combine(folder, "crash.txt"), ex.ToString());
        }

        report.AppendLine();
        report.AppendLine($"**{pass} PASS, {fail} FAIL**");
        File.WriteAllText(Path.Combine(folder, "report.md"), report.ToString());
        if (w.LogFile is { } logFile && File.Exists(logFile))
        {
            File.Copy(logFile, Path.Combine(folder, "session.log"), overwrite: true);
        }

        Application.Current.Shutdown(exit);
    }

    /// <summary>Lets the window finish layout, then saves it as a PNG.</summary>
    private static async Task Shot(Window w, string folder, string name)
    {
        await Task.Delay(400);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        w.UpdateLayout();
        if (w.Content is not FrameworkElement root || root.ActualWidth < 1)
        {
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(w);
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(root.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(root.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX,
            dpi.PixelsPerInchY,
            PixelFormats.Pbgra32);
        bitmap.Render(root);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
