using System.Windows;
using BadcoolForge.Setup.Core;

namespace BadcoolForge.Setup;

/// <summary>Roadmap steps 5 and 6: search all of winget, an Updates list with Skip, and Copy as script.</summary>
public partial class MainWindow
{
    private const string FoundCategory = "Found on winget";
    private const string UpdatesCategory = "Updates";
    private bool busyLooking;

    internal int SearchResultCount => apps.Count(a => a.Entry.Id.StartsWith("search:", StringComparison.Ordinal));

    internal int UpdateCount => apps.Count(a => a.Entry.IsUpdate);

    private async Task<List<string>> RunWingetAsync(IReadOnlyList<string> args)
    {
        var lines = new List<string>();
        await processes.RunAsync(Winget.Exe, args, l => { lock (lines) { lines.Add(l); } }, CancellationToken.None);
        lock (lines)
        {
            return [.. lines];
        }
    }

    private void OnSearchTextChanged()
    {
        var q = SearchBox.Text.Trim();
        SearchAllButton.Visibility = Vis(q.Length >= 2 && mode is not null);
        SearchAllButton.Content = $"Search all of winget for “{q}”   Ctrl+Enter";
    }

    private async void OnSearchAll(object sender, RoutedEventArgs e) => await SearchAllAsync(SearchBox.Text);

    internal async Task SearchAllAsync(string query)
    {
        if (busyLooking || mode is null || query.Trim().Length < 2 || !wingetOk)
        {
            return;
        }

        busyLooking = true;
        SearchAllButton.IsEnabled = false;
        SearchAllButton.Content = "Searching winget...";
        try
        {
            var found = Winget.Packages(string.Join("\n", await RunWingetAsync(Winget.SearchArgs(query))));
            foreach (var old in apps.Where(a => a.Entry.Id.StartsWith("search:", StringComparison.Ordinal)).ToList())
            {
                apps.Remove(old);
            }

            var known = apps.Select(a => a.Entry.Winget).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var added = 0;
            foreach (var p in found.Where(p => !known.Contains(p.Id)).Take(40))
            {
                AddAppItem(new AppItem(AppEntry.FromSearch(p.Name.Length > 0 ? p.Name : p.Id, p.Id)) { IsInstalled = installed.Contains(p.Id) });
                added++;
            }

            EnsureChip(FoundCategory);
            log.Write($"winget search “{query.Trim()}”: {found.Count} found, {added} not already in the list. They're marked Not reviewed by Forge.");
            SelectedOnly.IsChecked = false;
            SelectCategory(added > 0 ? FoundCategory : AllCategories);
        }
        catch (Exception ex)
        {
            log.Write("winget search didn't work: " + ex.Message);
        }
        finally
        {
            busyLooking = false;
            SearchAllButton.IsEnabled = true;
            OnSearchTextChanged();
            UpdateCounts();
        }
    }

    private async void OnCheckUpdates(object sender, RoutedEventArgs e) => await CheckUpdatesAsync();

    internal async Task CheckUpdatesAsync()
    {
        if (busyLooking || mode is null || !wingetOk)
        {
            return;
        }

        busyLooking = true;
        UpdatesButton.IsEnabled = false;
        UpdatesButton.Content = "Checking...";
        try
        {
            var list = Winget.Packages(string.Join("\n", await RunWingetAsync(Winget.UpgradeListArgs())))
                .Where(p => p.Available.Length > 0)
                .ToList();
            foreach (var old in apps.Where(a => a.Entry.IsUpdate).ToList())
            {
                apps.Remove(old);
            }

            var skipped = 0;
            foreach (var p in list)
            {
                if (stats.SkippedUpdates.TryGetValue(p.Id, out var skip) && skip == p.Available)
                {
                    skipped++;
                    continue;
                }

                AddAppItem(new AppItem(AppEntry.ForUpdate(p.Name.Length > 0 ? Winget.NameWithoutVersion(p.Name, p.Version) : p.Id, p.Id, p.Version, p.Available)) { IsInstalled = true });
            }

            EnsureChip(UpdatesCategory);
            log.Write($"Updates: {list.Count - skipped} available{(skipped > 0 ? $", {skipped} skipped by you" : "")}. Tick the ones you want, then Forge it.");
            SearchBox.Clear();
            SelectedOnly.IsChecked = false;
            SelectCategory(UpdatesCategory);
        }
        catch (Exception ex)
        {
            log.Write("Couldn't check for updates: " + ex.Message);
        }
        finally
        {
            busyLooking = false;
            UpdatesButton.IsEnabled = true;
            UpdatesButton.Content = UpdateCount > 0 ? $"Updates ({UpdateCount})" : "Check for updates";
            UpdateCounts();
        }
    }

    private void OnSkipUpdate(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: AppItem item } || !item.Entry.IsUpdate)
        {
            return;
        }

        stats.SkippedUpdates[item.Entry.Winget] = item.Entry.UpdateTo!;
        SaveStats();
        apps.Remove(item);
        log.Write($"Skipping {item.Name} {item.Entry.UpdateTo}. A newer version than that will show again.");
        UpdatesButton.Content = UpdateCount > 0 ? $"Updates ({UpdateCount})" : "Check for updates";
        UpdateCounts();
    }

    private void OnCopyScript(object sender, RoutedEventArgs e)
    {
        var pickedApps = apps.Where(a => a.IsChecked).Select(a => a.Entry).ToList();
        var pickedTweaks = mode == SetupMode.Personal ? tweaks.Where(t => t.IsChecked).Select(t => t.Entry).ToList() : [];
        if (pickedApps.Count == 0)
        {
            log.Write("Tick some apps first, then Copy as script.");
            return;
        }

        Clipboard.SetText(Scripts.ToPowerShell(pickedApps, pickedTweaks, "Forge Setup " + Version, DateTimeOffset.Now));
        log.Write($"Copied a PowerShell script for {pickedApps.Count} app(s). Paste it into an administrator PowerShell window.");
    }

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        if (MoreButton.ContextMenu is { } menu)
        {
            menu.PlacementTarget = MoreButton;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private void AddAppItem(AppItem item)
    {
        item.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppItem.IsChecked))
            {
                UpdateCounts();
            }
        };
        apps.Add(item);
    }

    private void EnsureChip(string name)
    {
        if (!chips.Any(c => c.Name == name))
        {
            chips.Add(new CategoryChip(name));
        }
    }

    private void SelectCategory(string name)
    {
        foreach (var chip in chips)
        {
            chip.IsChecked = chip.Name == name;
        }

        category = name;
        appsView?.Refresh();
    }
}
