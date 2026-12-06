using System.Windows;
using BadcoolForge.Setup.Core;

namespace BadcoolForge.Setup;

/// <summary>My apps (D-026): winget search results you keep. Saved on this PC, carried by loadouts.</summary>
public partial class MainWindow
{
    private MyAppList myApps = new();

    internal int MyAppCount => apps.Count(a => a.IsMine);

    internal void ShowCategory(string name) => SelectCategory(name);

    private void LoadMyApps()
    {
        myApps = MyAppList.Load(paths.MyApps);
        if (myApps.Apps.Count > 0)
        {
            log.Write($"My apps: {myApps.Apps.Count} app(s) you added yourself.");
        }
    }

    private bool SaveMyApps()
    {
        try
        {
            myApps.Save(paths.MyApps);
            return true;
        }
        catch (Exception ex)
        {
            log.Write("My apps couldn't be saved: " + ex.Message);
            return false;
        }
    }

    /// <summary>Called by LoadMode: your apps are listed after the catalog, unless the catalog already has them.</summary>
    private void AddMyAppItems()
    {
        var known = apps.Select(a => a.Entry.Winget).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var my in myApps.Apps.Where(m => !known.Contains(m.Winget)))
        {
            AddAppItem(new AppItem(my.ToEntry()) { IsInstalled = installed.Contains(my.Winget) });
        }
    }

    private void OnAddMyApp(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AppItem item })
        {
            AddToMyApps(item);
        }
    }

    internal bool AddToMyApps(AppItem item)
    {
        if (!item.IsSearchResult)
        {
            return false;
        }

        if (!myApps.Add(MyApp.From(item.Entry), out var reason))
        {
            log.Write("Not added: " + reason);
            return false;
        }

        if (!SaveMyApps())
        {
            myApps.Remove(item.Entry.Winget);
            return false;
        }

        var mine = new AppItem(myApps.Apps[^1].ToEntry()) { IsInstalled = item.IsInstalled, IsChecked = item.IsChecked };
        apps.Remove(item);
        AddAppItem(mine);
        EnsureChip(MyApp.Category);
        log.Write($"{mine.Name} ({mine.Entry.Winget}) added to My apps. It shows on every start, and loadouts carry it.");
        UpdateCounts();
        return true;
    }

    private void OnRemoveMyApp(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: AppItem item })
        {
            RemoveFromMyApps(item);
        }
    }

    internal bool RemoveFromMyApps(AppItem item)
    {
        if (!item.IsMine || !myApps.Remove(item.Entry.Winget))
        {
            return false;
        }

        SaveMyApps();
        apps.Remove(item);
        if (!apps.Any(a => a.IsMine))
        {
            var chip = chips.FirstOrDefault(c => c.Name == MyApp.Category);
            if (chip is not null)
            {
                chips.Remove(chip);
            }

            if (category == MyApp.Category)
            {
                SelectCategory(AllCategories);
            }
        }

        log.Write($"{item.Name} removed from My apps. Nothing was uninstalled.");
        UpdateCounts();
        return true;
    }

    /// <summary>A loadout's own apps are added to My apps on this PC, so they can be picked (and resumed after a restart).</summary>
    private void AddLoadoutApps(Loadout loadout)
    {
        var added = new List<string>();
        foreach (var my in loadout.MyApps ?? [])
        {
            if (apps.Any(a => a.Entry.Winget.Equals(my.Winget, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (myApps.Add(my, out _))
            {
                AddAppItem(new AppItem(myApps.Apps[^1].ToEntry()) { IsInstalled = installed.Contains(my.Winget) });
                added.Add(my.Name);
            }
        }

        if (added.Count > 0)
        {
            SaveMyApps();
            EnsureChip(MyApp.Category);
            log.Write($"From the loadout, added to My apps (not reviewed by Forge): {string.Join(", ", added)}.");
        }
    }
}
