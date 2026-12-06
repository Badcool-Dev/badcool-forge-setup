using System.IO;
using System.Windows;
using BadcoolForge.Setup.Core;
using Microsoft.Win32;

namespace BadcoolForge.Setup;

/// <summary>Loadouts (D-013): save the current picks to a .forge.json file and load them back.</summary>
public partial class MainWindow
{
    private const string LoadoutFilter = "Forge loadout (*.forge.json)|*.forge.json|JSON files (*.json)|*.json";

    private void OnSaveLoadout(object sender, RoutedEventArgs e)
    {
        if (mode is null)
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = LoadoutFilter,
            FileName = (mode == SetupMode.Business ? "Business PC" : "Personal PC") + Loadout.Extension,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            AddExtension = false,
        };
        if (dialog.ShowDialog(this) == true)
        {
            SaveLoadoutTo(dialog.FileName);
        }
    }

    private void OnLoadLoadout(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = LoadoutFilter,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog(this) == true)
        {
            LoadLoadoutFrom(dialog.FileName);
        }
    }

    internal bool SaveLoadoutTo(string path)
    {
        if (mode is not SetupMode m)
        {
            return false;
        }

        if (!LocalPath.IsSafe(path, out var reason))
        {
            log.Write($"Loadout not saved: {reason} Save it on this PC, then copy it.");
            return false;
        }

        var name = Path.GetFileName(path);
        name = name.EndsWith(Loadout.Extension, StringComparison.OrdinalIgnoreCase) ? name[..^Loadout.Extension.Length] : Path.GetFileNameWithoutExtension(name);
        var picked = apps.Where(a => a.IsChecked && !a.IsSearchResult && !a.IsUpdate).ToList();
        var loadout = Loadout.Create(name, m,
            picked.Select(a => a.Entry.Id),
            tweaks.Where(t => t.IsChecked).Select(t => t.Entry.Id),
            "Forge Setup " + Version,
            picked.Where(a => a.IsMine).Select(a => MyApp.From(a.Entry)));
        var leftOut = apps.Count(a => a.IsChecked && a.IsSearchResult);
        if (leftOut > 0)
        {
            log.Write($"{leftOut} ticked search result(s) not saved in the loadout: press + My apps on them first.");
        }
        try
        {
            File.WriteAllText(path, loadout.ToJson());
            log.Write($"Loadout saved: {path} ({loadout.Apps.Count} apps, {loadout.Settings.Count} settings).");
            return true;
        }
        catch (Exception ex)
        {
            log.Write("Loadout not saved: " + ex.Message);
            return false;
        }
    }

    internal bool LoadLoadoutFrom(string path)
    {
        Loadout loadout;
        try
        {
            loadout = Loadout.Parse(File.ReadAllText(path));
        }
        catch (Exception ex)
        {
            log.Write($"Loadout {path} can't be read: {ex.Message}");
            return false;
        }

        var (errors, unknown) = loadout.Check(appCatalog!, tweakCatalog!);
        if (errors.Count > 0)
        {
            log.Write($"Loadout {loadout.Name} refused: " + string.Join(" ", errors));
            return false;
        }

        if (mode != loadout.ModeValue)
        {
            ChooseMode(loadout.ModeValue!.Value);
        }

        AddLoadoutApps(loadout);
        PickOnly(loadout.Apps, loadout.Settings);
        log.Write($"Loadout {loadout.Name} loaded: {apps.Count(a => a.IsChecked)} apps, {tweaks.Count(t => t.IsChecked)} settings.");
        if (unknown.Count > 0)
        {
            log.Write("Not in this catalog, skipped: " + string.Join(", ", unknown));
        }

        furthest = Math.Max(furthest, SettingsStep);
        GoTo(AppsStep);
        return true;
    }
}
