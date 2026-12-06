using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using BadcoolForge.Setup.Core;

namespace BadcoolForge.Setup;

/// <summary>Roadmap step 4 (D-020): remove built-in apps on personal PCs; Reinstall from the Store is the undo.</summary>
public partial class MainWindow
{
    private readonly ObservableCollection<BloatItem> bloat = [];
    private BloatCatalog? bloatCatalog;
    private AppxRemover? remover;

    private AppxRemover Remover => remover ??= new AppxRemover(processes,
        Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"));

    /// <summary>Lists the built-in apps that are on this PC, plus the ones Forge removed (so they can come back).</summary>
    internal async Task RefreshBloatAsync()
    {
        if (bloatCatalog is null || mode != SetupMode.Personal)
        {
            bloat.Clear();
            UpdateBloatTab();
            return;
        }

        IReadOnlySet<string> installedAppx;
        try
        {
            installedAppx = await Remover.InstalledAsync();
        }
        catch (Exception ex)
        {
            log.Write("Couldn't list the built-in apps: " + ex.Message);
            installedAppx = new HashSet<string>();
        }

        bloat.Clear();
        foreach (var entry in bloatCatalog.Apps)
        {
            var isInstalled = installedAppx.Contains(entry.Package);
            var removedByForge = journal.RemovedApps.Any(r => r.Id == entry.Id);
            if (!isInstalled && !removedByForge)
            {
                continue;
            }

            var item = new BloatItem(entry) { IsInstalled = isInstalled, RemovedByForge = removedByForge && !isInstalled };
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(BloatItem.IsChecked))
                {
                    UpdateCounts();
                }
            };
            bloat.Add(item);
        }

        BuiltInApplistReady = true;
        UpdateBloatTab();
        log.Write($"Built-in apps Forge can remove on this PC: {bloat.Count(b => b.IsInstalled)}.");
    }

    internal bool BuiltInApplistReady { get; private set; }

    internal void ShowBloatTab() => BloatTab.IsChecked = true;

    private void UpdateBloatTab()
    {
        BloatTab.Content = bloat.Count > 0 ? $"Built-in apps ({bloat.Count(b => b.IsInstalled)})" : "Built-in apps";
        BloatEmpty.Visibility = Vis(BloatTab.IsChecked == true && bloat.Count == 0);
    }

    private void OnSettingsTabChecked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded)
        {
            return;
        }

        var showBloat = BloatTab.IsChecked == true;
        TweakList.Visibility = Vis(!showBloat && mode == SetupMode.Personal);
        BloatList.Visibility = Vis(showBloat);
        UpdateBloatTab();
    }

    private IReadOnlyList<BloatEntry> PickedBloat() =>
        mode == SetupMode.Personal ? bloat.Where(b => b.IsChecked && b.IsInstalled).Select(b => b.Entry).ToList() : [];

    /// <summary>Removes one app and records it, so Reinstall knows where to get it back.</summary>
    private async Task<(bool Ok, string Message)> RemoveBloatAsync(BloatEntry entry)
    {
        var result = await Remover.RemoveAsync(entry);
        if (result.Ok)
        {
            journal.RemovedApps.RemoveAll(r => r.Id == entry.Id);
            journal.RemovedApps.Add(new RemovedApp(entry.Id, entry.Package, entry.Store, DateTimeOffset.Now));
            SaveJournal();
        }

        return result;
    }

    private async void OnReinstallBloat(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: BloatItem item } || running)
        {
            return;
        }

        if (testMode)
        {
            log.Write($"Test mode: would reinstall {item.Name} from the Microsoft Store ({item.Entry.Store}).");
            return;
        }

        log.Write($"Reinstalling {item.Name} from the Microsoft Store...");
        var code = await processes.RunAsync(Winget.Exe, Winget.InstallArgs(item.Entry.Store, AppEntry.StoreSource), l =>
        {
            if (Winget.IsWorthLogging(l))
            {
                log.Write("  " + l.Trim());
            }
        }, CancellationToken.None);
        if (code == 0)
        {
            journal.RemovedApps.RemoveAll(r => r.Id == item.Entry.Id);
            SaveJournal();
            log.Write($"{item.Name} is back.");
        }
        else
        {
            log.Write($"{item.Name} couldn't be reinstalled (winget {Winget.Hex(code)}). The Microsoft Store has it under {item.Entry.Store}.");
        }

        await RefreshBloatAsync();
    }
}

public sealed class BloatItem(BloatEntry entry) : Observable
{
    private bool isChecked;
    private bool isInstalled;
    private bool removedByForge;

    public BloatEntry Entry => entry;

    public string Name => entry.Name;

    public string About => entry.About;

    public string Why => entry.Why ?? "";

    public bool HasWhy => Why.Length > 0;

    public string Rating => entry.Rating;

    public string RatingLabel => Ratings.Label(entry.Rating);

    public bool IsChecked { get => isChecked; set => Set(ref isChecked, value); }

    public bool IsInstalled { get => isInstalled; set => Set(ref isInstalled, value); }

    public bool RemovedByForge
    {
        get => removedByForge;
        set
        {
            if (Set(ref removedByForge, value))
            {
                Raise(nameof(CanTick));
            }
        }
    }

    public bool CanTick => !RemovedByForge;
}
