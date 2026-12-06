using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using BadcoolForge.Setup.Core;

namespace BadcoolForge.Setup;

/// <summary>0.4: Clean uninstall with the 14-day rollback (D-022). A tool page next to the setup steps.</summary>
public partial class MainWindow
{
    private readonly ObservableCollection<ProgramItem> programs = [];
    private readonly ObservableCollection<LeftoverItem> leftovers = [];
    private readonly ObservableCollection<BatchItem> batches = [];
    private QuarantineStore? quarantine;
    private ICollectionView? programsView;
    private ProgramItem? removing;
    private bool toolOpen;

    private QuarantineStore Quarantine => quarantine ??= new QuarantineStore(paths.Quarantine, new RegBackup());

    internal int ProgramCount => programs.Count;

    internal int LeftoverCount => leftovers.Count;

    internal int BatchCount => batches.Count;

    /// <summary>On start: batches past their 14 days are deleted for good, as promised when they were made.</summary>
    private void PurgeQuarantine()
    {
        try
        {
            Quarantine.Load();
            var gone = Quarantine.Purge(DateTimeOffset.Now);
            if (gone > 0)
            {
                log.Write($"Quarantine: {gone} batch(es) were older than 14 days and are now deleted for good.");
            }

            RefreshBatches();
        }
        catch (Exception ex)
        {
            log.Write("Couldn't read the quarantine: " + ex.Message);
        }
    }

    private void OnOpenUninstall(object sender, RoutedEventArgs e) => OpenUninstall();

    internal void OpenUninstall()
    {
        if (running)
        {
            return;
        }

        toolOpen = true;
        foreach (var p in new UIElement[] { ModePanel, AppsPanel, TweaksPanel, RunPanel, DonePanel })
        {
            p.Visibility = Visibility.Collapsed;
        }

        UninstallPanel.Visibility = Visibility.Visible;
        SlideIn(UninstallPanel);
        ShowProgramsTab();
        LoadPrograms();
        BackButton.IsEnabled = true;
        NextButton.IsEnabled = false;
        foreach (var s in steps)
        {
            s.IsCurrent = false;
        }
    }

    private void CloseUninstall()
    {
        toolOpen = false;
        UninstallPanel.Visibility = Visibility.Collapsed;
        GoTo(step);
    }

    internal void LoadPrograms()
    {
        programs.Clear();
        foreach (var p in UninstallParts.ReadPrograms())
        {
            programs.Add(new ProgramItem(p));
        }

        programsView = CollectionViewSource.GetDefaultView(programs);
        programsView.Filter = o => o is ProgramItem p && (UninstallSearch.Text.Trim().Length == 0
            || p.Name.Contains(UninstallSearch.Text.Trim(), StringComparison.OrdinalIgnoreCase)
            || (p.Publisher ?? "").Contains(UninstallSearch.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        ProgramList.ItemsSource = programsView;
        UninstallSub.Text = $"{programs.Count} programs on this PC. Pick one: Forge runs its uninstaller, then finds what it left behind. Leftovers wait in quarantine for 14 days, so you can put them back.";
    }

    private void OnUninstallSearch(object sender, System.Windows.Controls.TextChangedEventArgs e) => programsView?.Refresh();

    /// <summary>A finished-looking empty page instead of a blank list.</summary>
    private void ShowEmpty(bool show, string title = "", string text = "")
    {
        UninstallEmpty.Visibility = Vis(show);
        if (show)
        {
            UninstallEmptyTitle.Text = title;
            UninstallEmptyText.Text = text;
        }
    }

    private void ShowQuarantineEmptyIfNeeded() =>
        ShowEmpty(batches.Count == 0, "Nothing in quarantine",
            "When Clean uninstall moves leftovers here, they wait 14 days so you can put them back. After that they're deleted for good.");

    private void ShowProgramsTab()
    {
        ShowEmpty(false);
        ProgramsTab.IsChecked = true;
        ProgramList.Visibility = Visibility.Visible;
        UninstallSearchRow.Visibility = Visibility.Visible;
        LeftoverPanel.Visibility = Visibility.Collapsed;
        BatchList.Visibility = Visibility.Collapsed;
    }

    private void OnUninstallTab(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }

        if (QuarantineTab.IsChecked == true)
        {
            ProgramList.Visibility = Visibility.Collapsed;
            UninstallSearchRow.Visibility = Visibility.Collapsed;
            LeftoverPanel.Visibility = Visibility.Collapsed;
            BatchList.Visibility = Visibility.Visible;
            RefreshBatches();
            ShowQuarantineEmptyIfNeeded();
        }
        else
        {
            ShowProgramsTab();
        }
    }

    private async void OnUninstallProgram(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ProgramItem item })
        {
            await UninstallAndScanAsync(item);
        }
    }

    /// <summary>Uninstalls (unless Test mode), then lists the leftovers it finds, rated, safe ones ticked.</summary>
    internal async Task UninstallAndScanAsync(ProgramItem item)
    {
        if (running)
        {
            return;
        }

        running = true;
        removing = item;
        UpdateButtons();
        try
        {
            if (testMode)
            {
                log.Write($"Test mode: would run {item.Program.UninstallCommand()?.File} {item.Program.UninstallCommand()?.Arguments}. Scanning for what's there now instead.");
            }
            else
            {
                log.Write($"Uninstalling {item.Name}...");
                var (ok, message) = await UninstallParts.UninstallAsync(item.Program);
                log.Write($"{item.Name}: {message}");
                if (!ok)
                {
                    return;
                }
            }

            var found = await Task.Run(() => UninstallParts.FindLeftovers(item.Program, UninstallParts.Roots()));
            leftovers.Clear();
            foreach (var l in found)
            {
                leftovers.Add(new LeftoverItem(l) { IsChecked = l.Rating == Ratings.Safe });
            }

            LeftoverList.ItemsSource = leftovers;
            LeftoverTitle.Text = found.Count == 0
                ? $"{item.Name}: nothing left behind."
                : $"{item.Name}: {found.Count} leftover(s) found. Safe ones are ticked.";
            ProgramList.Visibility = Visibility.Collapsed;
            UninstallSearchRow.Visibility = Visibility.Collapsed;
            LeftoverPanel.Visibility = Visibility.Visible;
            LeftoverList.Visibility = Vis(found.Count > 0);
            ShowEmpty(found.Count == 0, "Nothing left behind",
                $"{item.Name}'s uninstaller cleaned up after itself. Nothing to quarantine.");
            if (found.Count == 0)
            {
                UninstallEmpty.Margin = new Thickness(0, 90, 0, 0);
            }
            else
            {
                UninstallEmpty.Margin = new Thickness(0, 8, 0, 0);
            }

            log.Write(LeftoverTitle.Text);
        }
        finally
        {
            running = false;
            UpdateButtons();
            NextButton.IsEnabled = false;
        }
    }

    private void OnQuarantineLeftovers(object sender, RoutedEventArgs e) => QuarantinePicked();

    internal int QuarantinePicked()
    {
        var picked = leftovers.Where(l => l.IsChecked).Select(l => l.Leftover).ToList();
        if (picked.Count == 0 || removing is null)
        {
            ShowProgramsTab();
            LoadPrograms();
            return 0;
        }

        if (testMode)
        {
            log.Write($"Test mode: would move {picked.Count} leftover(s) to quarantine for 14 days.");
            return 0;
        }

        var (batch, problems) = Quarantine.Add(removing.Name, picked, UninstallParts.Roots(), DateTimeOffset.Now);
        log.Write($"{batch.Items.Count} leftover(s) of {removing.Name} moved to quarantine. Restore any time until {batch.Expires.LocalDateTime:d MMM}; after that they're deleted for good.");
        foreach (var p in problems)
        {
            log.Write("  " + p);
        }

        leftovers.Clear();
        RefreshBatches();
        QuarantineTab.IsChecked = true;
        UninstallEmpty.Margin = new Thickness(0, 8, 0, 0);
        ShowQuarantineEmptyIfNeeded();
        return batch.Items.Count;
    }

    private void RefreshBatches()
    {
        batches.Clear();
        foreach (var b in Quarantine.Batches.OrderByDescending(b => b.Created))
        {
            batches.Add(new BatchItem(b, Quarantine.Size(b)));
        }

        BatchList.ItemsSource = batches;
        QuarantineTab.Content = batches.Count > 0 ? $"Quarantine ({batches.Count})" : "Quarantine";
        UninstallRailButton.Content = batches.Count > 0 ? $"Clean uninstall ({batches.Count})" : "Clean uninstall";
    }

    private void OnRestoreBatch(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BatchItem b })
        {
            RestoreBatch(b.Batch.Id);
        }
    }

    internal List<string> RestoreBatch(string id)
    {
        if (testMode)
        {
            log.Write("Test mode: would put this quarantine batch back.");
            return [];
        }

        var problems = Quarantine.Restore(id);
        log.Write(problems.Count == 0 ? "Put back where it came from." : "Put back, except: " + string.Join(" ", problems));
        RefreshBatches();
        ShowQuarantineEmptyIfNeeded();
        return problems;
    }

    private void OnDeleteBatch(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: BatchItem b } || testMode)
        {
            return;
        }

        if (MessageBox.Show(this, $"Delete the quarantined leftovers of {b.Program} for good now? This can't be undone.",
                "Delete now", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            Quarantine.DeleteNow(b.Batch.Id);
            log.Write($"Leftovers of {b.Program} deleted for good.");
            RefreshBatches();
            ShowQuarantineEmptyIfNeeded();
        }
    }

    internal void TickAllLeftovers()
    {
        foreach (var l in leftovers)
        {
            l.IsChecked = true;
        }
    }

    internal IReadOnlyList<LeftoverItem> LeftoverItems => leftovers;

    internal IReadOnlyList<ProgramItem> ProgramItems => programs;

    internal IReadOnlyList<BatchItem> BatchItems => batches;
}

public sealed class ProgramItem(InstalledProgram program) : Observable
{
    public InstalledProgram Program => program;

    public string Name => program.Name;

    public string? Publisher => program.Publisher;

    public string Detail => string.Join("  ·  ", new[] { program.Publisher, program.Version }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public string Initials => new AppItem(new AppEntry("x", program.Name, "A.B", "", [], [], "free", "")).Initials;
}

public sealed class LeftoverItem(Leftover leftover) : Observable
{
    private bool isChecked;

    public Leftover Leftover => leftover;

    public string Path => leftover.Path;

    public string Kind => leftover.Kind switch
    {
        FindKind.Folder => "Folder",
        FindKind.Shortcut => "Shortcut",
        _ => "Registry",
    };

    public string Rating => leftover.Rating;

    public string RatingLabel => Ratings.Label(leftover.Rating);

    public string Why => leftover.Why;

    public string Size => leftover.Bytes >= 1_000_000 ? $"{leftover.Bytes / 1_000_000.0:0.#} MB" : leftover.Bytes > 0 ? $"{leftover.Bytes / 1000.0:0} KB" : "";

    public bool IsChecked { get => isChecked; set => Set(ref isChecked, value); }
}

public sealed class BatchItem(QuarantineBatch batch, long bytes) : Observable
{
    public QuarantineBatch Batch => batch;

    public string Program => batch.Program;

    public string Detail =>
        $"{batch.Items.Count} item(s), {(bytes >= 1_000_000 ? $"{bytes / 1_000_000.0:0.#} MB" : $"{bytes / 1000.0:0} KB")}  ·  " +
        $"deleted for good on {batch.Expires.LocalDateTime.ToString("d MMM yyyy", CultureInfo.CurrentCulture)}";
}
