using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BadcoolForge.Setup.Core;

namespace BadcoolForge.Setup;

public partial class MainWindow : Window
{
    private const int ModeStep = 0;
    private const int AppsStep = 1;
    private const int SettingsStep = 2;
    private const int RunStep = 3;
    private const int DoneStep = 4;
    private const string AllCategories = "All";

    private readonly ForgePaths paths = ForgePaths.Default();
    private readonly SessionLog log;
    private readonly IProcessRunner processes = new ProcessRunner();
    private readonly TweakEngine engine = new(new WindowsRegistryStore());

    private readonly ObservableCollection<StepItem> steps =
    [
        new(ModeStep, "Who it's for"),
        new(AppsStep, "Apps"),
        new(SettingsStep, "Windows settings"),
        new(RunStep, "Review and run"),
        new(DoneStep, "Done"),
    ];

    private readonly ObservableCollection<AppItem> apps = [];
    private readonly ObservableCollection<TweakItem> tweaks = [];
    private readonly ObservableCollection<CategoryChip> chips = [];
    private readonly ObservableCollection<PlanRow> plan = [];
    private readonly ObservableCollection<string> logLines = [];

    private AppCatalog? appCatalog;
    private TweakCatalog? tweakCatalog;
    private UndoJournal journal = new();
    private IReadOnlySet<string> installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private ICollectionView? appsView;
    private SetupMode? mode;
    private RunSummary? lastSummary;
    private CancellationTokenSource? stopper;
    private string category = AllCategories;
    private int step;
    private int furthest;
    private bool wingetOk;
    private bool testMode;
    private bool running;

    public MainWindow()
    {
        InitializeComponent();
        log = new SessionLog(SafeLogFolder());
        log.Line += line => Dispatcher.InvokeAsync(() => AddLogLine(line));

        StepRail.ItemsSource = steps;
        CategoryChips.ItemsSource = chips;
        PlanList.ItemsSource = plan;
        LogList.ItemsSource = logLines;
    }

    private static string Version => typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "0.1.0";

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeMethods.DarkTitleBar(new WindowInteropHelper(this).Handle);
    }

    // ---------------------------------------------------------------- start

    /// <summary>Finishes when start-up checks are done (catalog, winget, installed apps).</summary>
    internal Task Ready { get; private set; } = Task.CompletedTask;

    private bool? showActivity;

    private void OnWorkspaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsLoaded)
        {
            LayoutWorkspace();
        }
    }

    private void OnToggleActivity(object sender, RoutedEventArgs e)
    {
        showActivity = ActivityPanel.Visibility != Visibility.Visible;
        LayoutWorkspace();
    }

    private void LayoutWorkspace()
    {
        var visible = showActivity ?? ActualWidth >= 1150;
        ActivityPanel.Visibility = Vis(visible);
        RailPanel.Visibility = Vis(ActualWidth >= (visible ? 1080 : 920));
        LogToggle.Content = visible ? "Hide activity" : "Show activity";
        KeysHint.Visibility = Vis(ActualWidth >= 1030);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        LayoutWorkspace();
        Ready = StartAsync();
        if (App.SelfCheckFolder is { } folder)
        {
            _ = SelfCheck.RunAsync(this, folder);
        }
    }

    private async Task StartAsync()
    {
        VersionText.Text = $"Forge Setup {Version}\nFSL-1.1-ALv2";
        PcName.Text = Environment.MachineName;
        PcDetails.Text = $"{SystemInfo.WindowsName()}   ·   {SystemInfo.Account}";
        DiskChipText.Text = SystemInfo.FreeSpace();

        try
        {
            appCatalog = AppCatalog.Parse(ReadCatalog("apps.json"));
            tweakCatalog = TweakCatalog.Parse(ReadCatalog("tweaks.json"));
            bloatCatalog = BloatCatalog.Parse(ReadCatalog("bloat.json"));
        }
        catch (Exception ex)
        {
            Fatal("The catalog can't be read:\n\n" + ex.Message);
            return;
        }

        var problems = appCatalog.Validate().Concat(tweakCatalog.Validate()).Concat(bloatCatalog.Validate()).ToList();
        if (problems.Count > 0)
        {
            Fatal("The catalog has problems, so nothing will run:\n\n" + string.Join("\n", problems.Take(10)));
            return;
        }

        journal = LoadJournal();
        log.Write($"Forge Setup {Version} on {Environment.MachineName}, {SystemInfo.WindowsName()} (build {SystemInfo.Build}).");
        log.Write($"Catalog: {appCatalog.Apps.Count} apps, {tweakCatalog.Tweaks.Count} Windows settings.");
        if (journal.Entries.Count > 0)
        {
            log.Write($"{journal.Entries.Count} earlier Forge change(s) can be undone in Windows settings.");
        }

        if (!SystemInfo.IsAdmin)
        {
            log.Write("Not running as administrator: installs for all users and machine settings will fail.");
        }

        LoadStats();
        LoadMyApps();
        CheckDrift();
        PurgeQuarantine();
        GoTo(ModeStep);
        BusinessCard.Focus();
        await CheckWingetAsync();
        _ = CleanUpOldExeAsync();
        await CheckForUpdateAsync();
        if (!CheckCommandLine())
        {
            return;
        }

        if (App.StartupLoadout is { } loadoutFile)
        {
            var loaded = LoadLoadoutFrom(loadoutFile);
            if (App.Options.Unattended)
            {
                await StartUnattendedAsync(loaded);
            }
        }
        else if (App.SelfCheckFolder is null)
        {
            await CheckResumeAsync();
        }
    }

    /// <summary>
    /// A catalog folder next to the exe wins (lets lists be updated without a rebuild);
    /// otherwise the copy built into the exe is used, so the exe works on its own.
    /// </summary>
    private string ReadCatalog(string file)
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "catalog", file);
        if (File.Exists(beside))
        {
            log.Write($"Using {beside}.");
            return File.ReadAllText(beside);
        }

        using var stream = typeof(MainWindow).Assembly.GetManifestResourceStream("catalog." + file)
            ?? throw new FileNotFoundException("The built-in catalog is missing: " + file);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private string? SafeLogFolder()
    {
        try
        {
            Directory.CreateDirectory(paths.Logs);
            return paths.Logs;
        }
        catch
        {
            return null;
        }
    }

    private UndoJournal LoadJournal()
    {
        try
        {
            return UndoJournal.Load(paths.Journal);
        }
        catch (Exception ex)
        {
            // Keep the unreadable file instead of overwriting it, so nothing needed for an undo is lost.
            var aside = paths.Journal + ".unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            try
            {
                LocalPath.Require(aside);
                File.Move(paths.Journal, aside);
                log.Write($"The undo journal couldn't be read ({ex.Message}). It was kept as {aside}.");
            }
            catch
            {
                log.Write($"The undo journal couldn't be read: {ex.Message}");
            }

            return new UndoJournal();
        }
    }

    private void Fatal(string message)
    {
        if (App.SelfCheckFolder is not null)
        {
            throw new InvalidOperationException(message);
        }

        MessageBox.Show(this, message, "Badcool Forge Setup", MessageBoxButton.OK, MessageBoxImage.Error);
        Close();
    }

    private async Task CheckWingetAsync()
    {
        var lines = new List<string>();
        try
        {
            var code = await processes.RunAsync(Winget.Exe, Winget.VersionArgs(), l => { lock (lines) { lines.Add(l); } }, CancellationToken.None);
            wingetOk = code == 0;
        }
        catch
        {
            wingetOk = false;
        }

        string first;
        lock (lines)
        {
            first = lines.FirstOrDefault(l => l.Trim().Length > 0)?.Trim() ?? "";
        }

        WingetChipText.Text = wingetOk ? $"winget {first}" : "winget missing";
        WingetChip.BorderBrush = (Brush)FindResource(wingetOk ? "Line" : "BadFg");
        InstallWingetButton.Visibility = Vis(!wingetOk);
        if (!wingetOk)
        {
            log.Write("winget isn't working. Install or update App Installer from the Microsoft Store, then open Forge Setup again.");
            UpdateButtons();
            return;
        }

        await RefreshInstalledAsync();
    }

    private async Task RefreshInstalledAsync()
    {
        log.Write("Checking which apps are already installed...");
        installed = await InstalledNowAsync();
        foreach (var a in apps)
        {
            a.IsInstalled = installed.Contains(a.Entry.Winget);
        }

        log.Write($"{installed.Count} installed apps known to winget.");
        UpdateCounts();
    }

    private async Task<IReadOnlySet<string>> InstalledNowAsync()
    {
        var file = Path.Combine(Path.GetTempPath(), $"forge-export-{Guid.NewGuid():N}.json");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            var code = await processes.RunAsync(Winget.Exe, Winget.ExportArgs(file), _ => { }, timeout.Token);
            if (code != 0 || !File.Exists(file))
            {
                log.Write(code != 0
                    ? $"WinGet export failed ({Winget.Hex(code)}). Installed app inventory is unavailable."
                    : "WinGet export produced no inventory file.");
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            return Winget.ParseExport(await File.ReadAllTextAsync(file));
        }
        catch (Exception ex)
        {
            log.Write("Couldn't read the installed apps: " + ex.Message);
            return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch
            {
                // Temp file; Windows cleans it up eventually.
            }
        }
    }

    // ---------------------------------------------------------------- mode

    private void OnModeChecked(object sender, RoutedEventArgs e)
    {
        var chosen = ReferenceEquals(sender, BusinessCard) ? SetupMode.Business : SetupMode.Personal;
        if (mode == chosen || appCatalog is null)
        {
            return;
        }

        mode = chosen;
        LoadMode(chosen);
        ModeChip.Visibility = Visibility.Visible;
        ModeChipText.Text = chosen == SetupMode.Business ? "Business PC" : "Personal PC";
        log.Write($"Mode: {ModeChipText.Text}.");
        furthest = AppsStep;
        lastSummary = null;
        UpdateRail();
        UpdateButtons();
    }

    private void LoadMode(SetupMode m)
    {
        apps.Clear();
        foreach (var entry in appCatalog!.ForMode(m))
        {
            var isInstalled = installed.Contains(entry.Winget);
            var item = new AppItem(entry) { IsInstalled = isInstalled, IsChecked = entry.RecommendedFor(m) && !isInstalled };
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(AppItem.IsChecked))
                {
                    UpdateCounts();
                }
            };
            apps.Add(item);
        }

        AddMyAppItems();
        appsView = CollectionViewSource.GetDefaultView(apps);
        appsView.GroupDescriptions.Clear();
        appsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(AppItem.Category)));
        SelectedOnly.IsChecked = false;
        category = AllCategories;
        appsView.Filter = o => o is AppItem a && (SelectedOnly.IsChecked != true || a.IsChecked)
            && a.Matches(SearchBox.Text.Trim()) && (category == AllCategories || a.Category == category);
        if (appsView is ICollectionViewLiveShaping { CanChangeLiveFiltering: true } view)
        {
            view.LiveFilteringProperties.Clear();
            view.LiveFilteringProperties.Add(nameof(AppItem.IsChecked));
            view.IsLiveFiltering = true;
        }
        AppList.ItemsSource = appsView;

        chips.Clear();
        chips.Add(new CategoryChip(AllCategories) { IsChecked = true });
        foreach (var c in apps.Select(a => a.Category).Distinct())
        {
            chips.Add(new CategoryChip(c));
        }

        tweaks.Clear();
        foreach (var t in tweakCatalog!.ForMode(m, SystemInfo.Build))
        {
            var applied = SafeIsApplied(t);
            var canUndo = journal.Find(t.Id) is not null;
            var item = new TweakItem(t) { IsApplied = applied, CanUndo = canUndo, IsDrifted = canUndo && !applied, IsChecked = t.Recommended && !applied };
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(TweakItem.IsChecked))
                {
                    UpdateCounts();
                }
            };
            tweaks.Add(item);
        }

        var tweaksView = CollectionViewSource.GetDefaultView(tweaks);
        tweaksView.GroupDescriptions.Clear();
        tweaksView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(TweakItem.Category)));
        TweakList.ItemsSource = tweaksView;

        var business = m == SetupMode.Business;
        BusinessNoTweaks.Visibility = Vis(business);
        SettingsTabs.Visibility = Vis(!business);
        SettingsTab.IsChecked = true;
        TweakList.Visibility = Vis(!business);
        BloatList.Visibility = Visibility.Collapsed;
        BloatList.ItemsSource = bloat;
        _ = RefreshBloatAsync();
        TweaksRecommendedButton.Visibility = Vis(!business);
        AccountNote.Text = business
            ? ""
            : $"Settings for you apply to the account running Forge Setup ({SystemInfo.Account}). Microsoft policies apply to the whole PC, and Windows Settings then says some settings are managed by your organization.";
        SearchBox.Text = "";
        RefreshUndoAll();
        UpdateCounts();
    }

    private bool SafeIsApplied(TweakEntry t)
    {
        try
        {
            return engine.IsApplied(t);
        }
        catch
        {
            return false;
        }
    }

    // ---------------------------------------------------------------- apps

    private void OnFilterChanged(object sender, RoutedEventArgs e) => appsView?.Refresh();

    private void OnResetFilters(object sender, RoutedEventArgs e)
    {
        SelectedOnly.IsChecked = false;
        SearchBox.Clear();
        SelectCategory(AllCategories);
        SearchBox.Focus();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        appsView?.Refresh();
        OnSearchTextChanged();
    }

    private void OnCategoryChecked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: CategoryChip chip })
        {
            category = chip.Name;
            appsView?.Refresh();
        }
    }

    private void OnSelectRecommended(object sender, RoutedEventArgs e)
    {
        foreach (var a in apps)
        {
            a.IsChecked = mode is SetupMode m && a.Entry.RecommendedFor(m) && !a.IsInstalled;
        }
    }

    private void OnSelectNone(object sender, RoutedEventArgs e)
    {
        foreach (var a in apps)
        {
            a.IsChecked = false;
        }
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space || sender is not ListBox list)
        {
            return;
        }

        switch (list.SelectedItem)
        {
            case AppItem a:
                UsedShortcut("space");
                a.IsChecked = !a.IsChecked;
                e.Handled = true;
                break;
            case TweakItem t:
                UsedShortcut("space");
                t.IsChecked = !t.IsChecked;
                e.Handled = true;
                break;
            case BloatItem b when b.CanTick:
                UsedShortcut("space");
                b.IsChecked = !b.IsChecked;
                e.Handled = true;
                break;
        }
    }

    // ---------------------------------------------------------------- settings

    private void OnTweaksRecommended(object sender, RoutedEventArgs e)
    {
        foreach (var t in tweaks)
        {
            t.IsChecked = t.Entry.Recommended && !t.IsApplied;
        }
    }

    private void OnUndoTweak(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: TweakItem item })
        {
            return;
        }

        var result = engine.Undo(item.Entry.Id, journal, testMode);
        log.Write($"{item.Name}: {result.Message}");
        if (result.Outcome == TweakOutcome.Undone)
        {
            SaveJournal();
        }

        RefreshTweakStates();
    }

    private void OnUndoAll(object sender, RoutedEventArgs e)
    {
        var count = journal.Entries.Count;
        if (count == 0)
        {
            return;
        }

        var answer = MessageBox.Show(this,
            $"Put back the old value of all {count} setting(s) Forge changed on this PC?" + (testMode ? "\n\nTest mode is on: nothing will change." : ""),
            "Undo all Forge changes", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        UndoAll();
    }

    internal void UndoAll()
    {
        foreach (var entry in journal.Entries.ToList())
        {
            var result = engine.Undo(entry.TweakId, journal, testMode);
            log.Write($"{entry.TweakId}: {result.Message}");
        }

        if (!testMode)
        {
            SaveJournal();
        }

        RefreshTweakStates();
    }

    private void RefreshTweakStates()
    {
        foreach (var t in tweaks)
        {
            t.IsApplied = SafeIsApplied(t.Entry);
            t.CanUndo = journal.Find(t.Entry.Id) is not null;
            t.IsDrifted = t.CanUndo && !t.IsApplied;
        }

        RefreshUndoAll();
        CheckDrift();
    }

    private IReadOnlyList<TweakEntry> drifted = [];

    /// <summary>Roadmap step 3: settings Forge applied that something changed back. Shows a chip; never changes anything by itself.</summary>
    internal int CheckDrift()
    {
        if (tweakCatalog is null)
        {
            return 0;
        }

        var before = drifted.Count;
        drifted = engine.Drifted(tweakCatalog, journal);
        DriftChip.Visibility = Vis(drifted.Count > 0);
        DriftChipText.Text = drifted.Count == 1 ? "1 setting changed back" : $"{drifted.Count} settings changed back";
        if (drifted.Count > 0 && drifted.Count != before)
        {
            log.Write($"Changed back since Forge set them: {string.Join(", ", drifted.Select(d => d.Name))}. Click the chip at the top to put them back.");
        }

        return drifted.Count;
    }

    private void OnDriftClick(object sender, RoutedEventArgs e)
    {
        if (running || drifted.Count == 0)
        {
            return;
        }

        if (mode != SetupMode.Personal)
        {
            ChooseMode(SetupMode.Personal);
        }

        foreach (var t in tweaks)
        {
            t.IsDrifted = drifted.Any(d => d.Id == t.Entry.Id);
            t.IsChecked = t.IsDrifted;
        }

        foreach (var a in apps)
        {
            a.IsChecked = false;
        }

        furthest = Math.Max(furthest, SettingsStep);
        GoTo(SettingsStep);
        log.Write("Ticked the changed-back settings. Press Enter twice, then Forge it, to put them back.");
    }

    private void RefreshUndoAll() => UndoAllButton.Visibility = Vis(journal.Entries.Count > 0);

    private void SaveJournal()
    {
        try
        {
            journal.Save(paths.Journal);
        }
        catch (Exception ex)
        {
            log.Write("Couldn't save the undo journal: " + ex.Message);
        }
    }

    // ---------------------------------------------------------------- run

    private void BuildPlan()
    {
        var pickedApps = apps.Where(a => a.IsChecked).Select(a => a.Entry).ToList();
        var pickedTweaks = mode == SetupMode.Personal ? tweaks.Where(t => t.IsChecked).Select(t => t.Entry).ToList() : [];
        var changesWindows = pickedTweaks.Count > 0 || PickedBloat().Count > 0;
        RestoreBox.Visibility = Vis(changesWindows);
        plan.Clear();
        foreach (var item in SetupRunner.Plan(pickedApps, pickedTweaks, CurrentExtras(changesWindows)))
        {
            var row = new PlanRow(item);
            if (item.Kind == PlanItem.App && apps.FirstOrDefault(a => a.Entry.Id == item.Id) is { } picked)
            {
                if (picked.Entry.IsUpdate)
                {
                    row.Detail = $"Update {picked.UpdateLabel}.";
                }
                else if (picked.IsInstalled)
                {
                    row.Detail = "Already installed. winget checks for a newer version.";
                }
                else if (picked.Entry.Licence == Licences.Unknown)
                {
                    row.Detail = "Found on winget, not reviewed by Forge.";
                }
            }

            plan.Add(row);
        }

        RunProgress.Value = 0;
        RunProgress.Maximum = Math.Max(1, plan.Count);
        RunHeading.Text = "Review and run";
        RunCount.Text = plan.Count switch { 0 => "", 1 => "1 step", _ => $"{plan.Count} steps" };
        RunSub.Text = plan.Count == 0
            ? "Select apps, settings or updates to start."
            : $"{pickedApps.Count} apps and updates   ·   {pickedTweaks.Count} settings   ·   {PickedBloat().Count} removals"
                + (UpgradeAllBox.IsChecked == true ? "   ·   Update all" : "");
        if (!wingetOk && (pickedApps.Count > 0 || UpgradeAllBox.IsChecked == true))
        {
            RunSub.Text += " winget isn't working on this PC, so apps can't be installed.";
        }
    }

    private bool ConfirmSourceRefresh(SourceRefresh request) =>
        MessageBox.Show(this,
            $"WinGet couldn't read the '{request.Source}' catalog ({Winget.Hex(request.Code)}).\n\n" +
            $"Refresh this source once and check it again?\n\n{request.Command}\n\n" +
            "Choose No to stop setup. Forge will not reset sources or change policies.",
            "Refresh WinGet source?", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;

    private async Task RunAsync(bool automatic = false)
    {
        var pickedApps = plan.Where(p => p.Item.Kind == PlanItem.App)
            .Select(p => apps.First(a => a.Entry.Id == p.Item.Id).Entry).ToList();
        var pickedTweaks = plan.Where(p => p.Item.Kind == PlanItem.Tweak)
            .Select(p => tweaks.First(t => t.Entry.Id == p.Item.Id).Entry).ToList();
        if (plan.Count == 0)
        {
            return;
        }

        var extras = CurrentExtras(pickedTweaks.Count > 0 || PickedBloat().Count > 0);
        ResumeChip.Visibility = Visibility.Collapsed;
        CancelResumeCountdown(quiet: true);
        running = true;
        runStarted = DateTime.Now;
        stopper = new CancellationTokenSource();
        TestModeBox.IsEnabled = RestoreBox.IsEnabled = UpgradeAllBox.IsEnabled = false;
        RunHeading.Text = testMode ? "Previewing setup" : "Running setup";
        RunCount.Text = $"0 / {plan.Count}";
        if (!testMode && (pickedApps.Count > 0 || extras.UpgradeAll))
        {
            RunSub.Text = "Checking WinGet sources… Stop cancels these checks.";
        }

        UpdateRail();
        UpdateButtons();

        var finished = 0;
        var runner = new SetupRunner(processes, engine, log.Write)
        {
            ConfirmSourceRefresh = unattended || automatic || App.SelfCheckFolder is not null ? null : ConfirmSourceRefresh,
        };
        runner.BeforeChanges += () => BeginResume(pickedApps, pickedTweaks, extras.Remove ?? [], extras.UpgradeAll);
        runner.ItemChanged += (item, state, detail) => Dispatcher.Invoke(() =>
        {
            if (item == PlanItem.SourceCheck)
            {
                plan.Insert(0, new PlanRow(item) { State = state, Detail = detail });
                return;
            }

            var row = plan.FirstOrDefault(r => r.Item == item);
            if (row is null)
            {
                return;
            }

            row.State = state;
            row.Detail = detail;
            if (state == ItemState.Running)
            {
                RunSub.Text = $"{item.Title}  ·  Stop takes effect after this step.";
                PlanList.ScrollIntoView(row);
                return;
            }

            if (state != ItemState.WouldRun)
            {
                ResumeItemFinished(item);
            }

            RunProgress.Value = ++finished;
            RunCount.Text = $"{finished} / {RunProgress.Maximum}";
            if (state == ItemState.Done)
            {
                Dispatcher.InvokeAsync(() => Sparks(FindInRow(PlanList, row, "Dot"), 12), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        });

        RunSummary summary;
        try
        {
            summary = await runner.RunAsync(pickedApps, pickedTweaks, journal, SaveJournal, InstalledNowAsync, testMode, stopper.Token,
                extras);
            if (resumeState is not null)
            {
                EndResume();
            }

            NextButton.IsEnabled = false;
            RunSub.Text = "Preparing the report…";
            if (!testMode && !summary.Stopped && summary.SourceError is null && pickedApps.Count > 0)
            {
                await RefreshInstalledAsync();
            }

            RefreshTweakStates();
            if (plan.Any(r => r.Item.Kind == PlanItem.Remove && r.State is ItemState.Done or ItemState.Failed))
            {
                await RefreshBloatAsync();
            }
        }
        finally
        {
            running = false;
            TestModeBox.IsEnabled = RestoreBox.IsEnabled = UpgradeAllBox.IsEnabled = true;
            stopper.Dispose();
            stopper = null;
        }

        ShowDone(summary);
        AfterRun(summary);
    }

    private void ShowDone(RunSummary s)
    {
        lastSummary = s;
        var incomplete = s.Stopped || s.Failed > 0;
        DoneMedal.Fill = (Brush)FindResource(incomplete ? "BadBg" : testMode ? "Field" : "Molten");
        DoneMedal.Stroke = (Brush)FindResource(incomplete ? "BadFg" : "Ember");
        DoneMedal.StrokeThickness = 1.5;
        DoneMark.Data = Geometry.Parse(incomplete ? "M 0,0 L 0,13 M 0,20 L 0,21" : "M 0,9 L 7,16 L 22,0");
        DoneMark.Stroke = (Brush)FindResource(incomplete ? "BadFg" : testMode ? "Ember" : "EmberFg");
        var counts = $"{s.Done} done   ·   {s.AlreadyThere} already there   ·   {s.Failed} failed   ·   {s.Skipped} skipped";
        if (s.SourceError is { } problem)
        {
            DoneTitle.Text = plan.Any(r => r.Item == PlanItem.SourceCheck) ? "Setup blocked before it started" : "WinGet interrupted setup";
            DoneText.Text = $"{problem}\n\n{counts}";
        }
        else if (s.Stopped)
        {
            DoneTitle.Text = "Setup stopped";
            DoneText.Text = counts;
        }
        else if (testMode)
        {
            DoneTitle.Text = "Test run finished. Nothing was changed.";
            DoneText.Text = $"{s.WouldRun} item(s) would run, {s.AlreadyThere} already set. Untick Test mode and press Forge it to do it for real.";
        }
        else
        {
            DoneTitle.Text = s.Failed == 0 ? "Forged." : "Setup finished with errors";
            DoneText.Text = counts + (s.Failed > 0 ? "\nOpen the report for the failed steps." : "");
            if (s.Failed == 0 && s.Done > 0)
            {
                var seconds = (DateTime.Now - runStarted).TotalSeconds;
                var previous = stats.BestSeconds;
                var best = stats.RecordRun(seconds);
                DoneText.Text = $"Forged in {ForgeStats.Duration(seconds)}. " +
                    (best && previous is not null ? "New personal best. " : previous is double p ? $"Your best: {ForgeStats.Duration(p)}. " : "") + DoneText.Text;
                SaveStats();
            }
        }

        ExplorerNote.Visibility = Vis(!testMode && s.ExplorerRestartSuggested);
        GoTo(DoneStep);
        var clean = !testMode && !incomplete && s.Done > 0;
        StampMedal(celebrate: clean);
        if (clean && stats.Sound && App.SelfCheckFolder is null)
        {
            AnvilSound.Play();
        }
    }

    /// <summary>The extra steps picked on the run step (D-016).</summary>
    private RunExtras CurrentExtras(bool changesWindows) => new(
        UpgradeAllBox.IsChecked == true,
        changesWindows && RestoreBox.IsChecked == true ? MakeRestorePointAsync : null,
        PickedBloat(),
        RemoveBloatAsync);

    private void OnRunOptionChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && !running && step == RunStep)
        {
            BuildPlan();
            UpdateButtons();
        }
    }

    /// <summary>Windows PowerShell's Checkpoint-Computer. Windows makes at most one restore point a day and says so.</summary>
    private async Task<(bool Ok, string Message)> MakeRestorePointAsync()
    {
        var lines = new List<string>();
        var ps = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var code = await processes.RunAsync(ps,
            ["-NoProfile", "-NonInteractive", "-Command", "Checkpoint-Computer -Description 'Badcool Forge Setup' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop"],
            l => { lock (lines) { lines.Add(l); } },
            CancellationToken.None);
        string text;
        lock (lines)
        {
            text = string.Join(" ", lines.Select(l => l.Trim()).Where(l => l.Length > 0));
        }

        if (code == 0)
        {
            return (true, text.Contains("1440", StringComparison.Ordinal)
                ? "Windows already made a restore point in the last 24 hours and kept that one."
                : "Restore point made.");
        }

        // PowerShell errors carry a code excerpt after "At line:"; keep only the sentence a person needs.
        var cut = text.IndexOf("At line:", StringComparison.Ordinal);
        if (cut > 0)
        {
            text = text[..cut];
        }

        text = text.Replace("Checkpoint-Computer :", "", StringComparison.Ordinal).Trim();
        return (false, text.Length > 0 ? (text.Length > 160 ? text[..160] + "..." : text) : $"PowerShell returned {code}.");
    }

    private void OnTestModeChanged(object sender, RoutedEventArgs e)
    {
        CancelResumeCountdown();
        testMode = TestModeBox.IsChecked == true;
        TestChip.Visibility = Vis(testMode);
        if (IsLoaded)
        {
            log.Write(testMode ? "Test mode on: nothing will be installed or changed." : "Test mode off.");
        }

        UpdateRail();
        UpdateButtons();
    }

    // ---------------------------------------------------------------- done

    private void OnCopySummary(object sender, RoutedEventArgs e)
    {
        var text = new StringBuilder();
        text.AppendLine($"Badcool Forge Setup {Version}  {Environment.MachineName}  {DateTime.Now:yyyy-MM-dd HH:mm}");
        text.AppendLine($"Mode: {ModeChipText.Text}{(testMode ? "  (test mode, nothing changed)" : "")}");
        foreach (var row in plan)
        {
            text.AppendLine($"{row.StateText,-14} {row.Title}  {row.Detail}");
        }

        Clipboard.SetText(text.ToString());
        log.Write("Summary copied.");
    }

    private void OnOpenLogs(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = paths.Logs, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            log.Write("Couldn't open the log folder: " + ex.Message);
        }
    }

    private void OnStartOver(object sender, RoutedEventArgs e)
    {
        lastSummary = null;
        plan.Clear();
        if (mode is SetupMode m)
        {
            LoadMode(m);
        }

        furthest = mode is null ? ModeStep : AppsStep;
        GoTo(ModeStep);
    }

    // ---------------------------------------------------------------- navigation

    private async void OnNext(object sender, RoutedEventArgs e) => await NextAsync();

    private async Task NextAsync()
    {
        switch (step)
        {
            case ModeStep when mode is not null:
                GoTo(AppsStep);
                break;
            case AppsStep:
                GoTo(SettingsStep);
                break;
            case SettingsStep:
                GoTo(RunStep);
                break;
            case RunStep when running:
                stopper?.Cancel();
                RunSub.Text = "Stopping setup…";
                log.Write("Stop requested.");
                NextButton.IsEnabled = false;
                break;
            case RunStep:
                await RunAsync();
                break;
            case DoneStep:
                Close();
                break;
        }
    }

    private void OnBack(object sender, RoutedEventArgs e) => GoBack();

    private void OnRunPanelMouseDown(object sender, MouseButtonEventArgs e) => CancelResumeCountdown();

    private void GoBack()
    {
        CancelResumeCountdown();
        if (toolOpen)
        {
            CloseUninstall();
            return;
        }

        if (!running && step > ModeStep && step != DoneStep)
        {
            GoTo(step - 1);
        }
    }

    private void OnStepClick(object sender, RoutedEventArgs e)
    {
        CancelResumeCountdown();
        if (sender is FrameworkElement { Tag: StepItem s } && s.IsReachable)
        {
            GoTo(s.Index);
        }
    }

    private void GoTo(int target)
    {
        if (target == RunStep)
        {
            BuildPlan();
            lastSummary = null; // a new plan: the previous result no longer applies
        }

        step = target;
        toolOpen = false;
        UninstallPanel.Visibility = Visibility.Collapsed;
        furthest = Math.Max(furthest, target);
        ModePanel.Visibility = Vis(step == ModeStep);
        AppsPanel.Visibility = Vis(step == AppsStep);
        TweaksPanel.Visibility = Vis(step == SettingsStep);
        RunPanel.Visibility = Vis(step == RunStep);
        DonePanel.Visibility = Vis(step == DoneStep);
        SlideIn(step switch
        {
            ModeStep => ModePanel,
            AppsStep => AppsPanel,
            SettingsStep => TweaksPanel,
            RunStep => RunPanel,
            _ => DonePanel,
        });
        UpdateRail();
        UpdateButtons();
        FocusStep();
    }

    private void FocusStep()
    {
        Dispatcher.InvokeAsync(() =>
        {
            switch (step)
            {
                case ModeStep:
                    (mode == SetupMode.Personal ? PersonalCard : BusinessCard).Focus();
                    break;
                case AppsStep:
                    FocusList(AppList);
                    break;
                case SettingsStep when mode == SetupMode.Personal:
                    FocusList(TweakList);
                    break;
                default:
                    NextButton.Focus();
                    break;
            }
        }, DispatcherPriority.Loaded);
    }

    private static void FocusList(ListBox list)
    {
        if (list.Items.Count == 0)
        {
            return;
        }

        if (list.SelectedIndex < 0)
        {
            list.SelectedIndex = 0;
        }

        list.UpdateLayout();
        if (list.ItemContainerGenerator.ContainerFromItem(list.SelectedItem) is ListBoxItem container)
        {
            container.Focus();
        }
        else
        {
            list.Focus();
        }
    }

    private void UpdateCounts()
    {
        var picked = apps.Count(a => a.IsChecked);
        var noun = mode == SetupMode.Business ? "business" : "personal";
        AppsCount.Text = $"{picked} selected   ·   {apps.Count} apps for a {noun} PC   ·   {apps.Count(a => a.IsInstalled)} already installed";
        var pickedTweaks = tweaks.Count(t => t.IsChecked);
        TweaksSub.Text = mode == SetupMode.Business
            ? "Not used on business PCs."
            : $"{pickedTweaks} of {tweaks.Count} selected. Forge saves the old value first, so Undo puts back exactly what was there.";
        UpdateRail();
    }

    private void UpdateRail()
    {
        for (var i = 0; i < steps.Count; i++)
        {
            var s = steps[i];
            s.IsCurrent = i == step;
            s.IsDone = i < step || (i == DoneStep && lastSummary is not null);
            s.IsReachable = !running && step != DoneStep && i <= furthest && (i == ModeStep || mode is not null) && i != DoneStep;
        }

        steps[ModeStep].Subtitle = mode switch
        {
            SetupMode.Business => "Business PC",
            SetupMode.Personal => "Personal PC",
            _ => "Business or personal",
        };
        steps[AppsStep].Subtitle = mode is null ? "Pick a mode first" : $"{apps.Count(a => a.IsChecked)} selected";
        steps[SettingsStep].Subtitle = mode switch
        {
            SetupMode.Business => "Not used on business PCs",
            SetupMode.Personal => $"{tweaks.Count(t => t.IsChecked)} settings, {bloat.Count(b => b.IsChecked)} apps to remove",
            _ => "Personal PCs only",
        };
        steps[RunStep].Subtitle = running ? "Forging..." : testMode ? "Test mode on" : "Installs and changes";
        steps[DoneStep].Subtitle = lastSummary is { } r
            ? (testMode ? $"{r.WouldRun} would run" : $"{r.Done} done, {r.Failed} failed")
            : "";
    }

    private void UpdateButtons()
    {
        if (toolOpen)
        {
            BackButton.IsEnabled = !running;
            NextButton.IsEnabled = false;
            return;
        }

        UpdateChip.IsEnabled = !running;
        BackButton.IsEnabled = !running && step > ModeStep && step != DoneStep;
        var appsInPlan = plan.Any(p => p.Item.Kind is PlanItem.App or PlanItem.Upgrade);
        UninstallRailButton.IsEnabled = !running;
        NextButton.IsEnabled = step switch
        {
            ModeStep => mode is not null,
            RunStep => running || (plan.Count > 0 && (wingetOk || !appsInPlan || testMode)),
            _ => true,
        };
        NextButton.Content = step switch
        {
            RunStep when running => "Stop",
            RunStep => testMode ? "Test run" : "Forge it",
            DoneStep => "Close",
            ModeStep => "Choose apps  →",
            AppsStep => "Windows settings  →",
            SettingsStep => "Review plan  →",
            _ => "Next",
        };
    }

    // ---------------------------------------------------------------- keyboard

    private async void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var inText = Keyboard.FocusedElement is TextBox;

        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            UsedShortcut("search");
            FocusSearch();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.System && e.SystemKey == Key.Left)
        {
            UsedShortcut("back");
            GoBack();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && ResumeCountdownShown)
        {
            CancelResumeCountdown();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && inText)
        {
            SearchBox.Text = "";
            FocusList(AppList);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            if (inText && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                await SearchAllAsync(SearchBox.Text);
                return;
            }

            if (inText)
            {
                FocusList(AppList);
                e.Handled = true;
                return;
            }

            if (Keyboard.FocusedElement is Button b && !ReferenceEquals(b, NextButton))
            {
                return;
            }

            if (NextButton.IsEnabled)
            {
                e.Handled = true;
                UsedShortcut("enter");
                await NextAsync();
            }

            return;
        }

        if (!inText && step == ModeStep)
        {
            if (e.Key == Key.B)
            {
                BusinessCard.IsChecked = true;
                e.Handled = true;
            }
            else if (e.Key == Key.P)
            {
                PersonalCard.IsChecked = true;
                e.Handled = true;
            }
        }
    }

    private void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (e.Text == "/" && Keyboard.FocusedElement is not TextBox)
        {
            UsedShortcut("search");
            FocusSearch();
            e.Handled = true;
        }
    }

    private void FocusSearch()
    {
        if (step == AppsStep)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        SaveStats();
        if (!running)
        {
            return;
        }

        var answer = MessageBox.Show(this,
            "Setup is running. Closing can interrupt the report and leave an active installer running. Close anyway?",
            "Badcool Forge Setup", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        e.Cancel = answer != MessageBoxResult.Yes;
        if (!e.Cancel)
        {
            stopper?.Cancel();
        }
    }

    // ---------------------------------------------------------------- self-check hooks

    internal void ChooseMode(SetupMode m) => (m == SetupMode.Business ? BusinessCard : PersonalCard).IsChecked = true;

    internal void Show(int target) => GoTo(target);

    internal void PickOnly(IReadOnlyCollection<string> appIds, IReadOnlyCollection<string> tweakIds)
    {
        foreach (var a in apps)
        {
            a.IsChecked = appIds.Contains(a.Entry.Id);
        }

        foreach (var t in tweaks)
        {
            t.IsChecked = tweakIds.Contains(t.Entry.Id);
        }
    }

    internal void SetTestMode(bool on) => TestModeBox.IsChecked = on;

    internal Task RunPlanAsync() => RunAsync();

    internal Task<IReadOnlySet<string>> InstalledAppsAsync() => InstalledNowAsync();

    internal IReadOnlyList<TweakItem> TweakItems => tweaks;

    internal IReadOnlyList<AppItem> AppItems => apps;

    internal IReadOnlyList<PlanRow> PlanRows => plan;

    internal int JournalCount => journal.Entries.Count;

    internal bool WingetOk => wingetOk;

    internal string? LogFile => log.FilePath;

    internal bool IsApplied(TweakEntry t) => SafeIsApplied(t);

    internal const int StepMode = ModeStep;
    internal const int StepApps = AppsStep;
    internal const int StepSettings = SettingsStep;
    internal const int StepRun = RunStep;

    // ---------------------------------------------------------------- helpers

    private void AddLogLine(string line)
    {
        logLines.Add(line);
        if (logLines.Count > 3000)
        {
            logLines.RemoveAt(0);
        }

        LogList.ScrollIntoView(logLines[^1]);
    }

    private static Visibility Vis(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
