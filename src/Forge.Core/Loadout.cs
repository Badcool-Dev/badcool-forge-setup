using System.Text.Json;

namespace BadcoolForge.Setup.Core;

/// <summary>
/// A saved set of picks: mode, apps and Windows settings, as a small readable JSON file (*.forge.json).
/// Share it with someone and they get the same setup (D-013).
/// </summary>
public sealed record Loadout(int Schema, string Name, string Mode, IReadOnlyList<string> Apps, IReadOnlyList<string> Settings, string? MadeWith,
    IReadOnlyList<MyApp>? MyApps = null)
{
    public const string Extension = ".forge.json";

    /// <summary>Your own apps travel with the loadout (D-026): their "my:" IDs are in Apps, their winget IDs and names here.</summary>
    public static Loadout Create(string name, SetupMode mode, IEnumerable<string> apps, IEnumerable<string> settings, string madeWith,
        IEnumerable<MyApp>? myApps = null)
    {
        var mine = myApps?.ToList() ?? [];
        return new(1, name, ModeKeys.Of(mode), apps.ToList(), mode == SetupMode.Personal ? settings.ToList() : [], madeWith,
            mine.Count > 0 ? mine : null);
    }

    public SetupMode? ModeValue => Mode switch
    {
        ModeKeys.Business => SetupMode.Business,
        ModeKeys.Personal => SetupMode.Personal,
        _ => null,
    };

    public string ToJson() => JsonSerializer.Serialize(this, Json.Options);

    public static Loadout Parse(string json) =>
        JsonSerializer.Deserialize<Loadout>(json, Json.Options) ?? throw new InvalidDataException("The loadout is empty.");

    /// <summary>Problems that stop it from loading, plus IDs this catalog doesn't know (those are skipped, not fatal).</summary>
    public (IReadOnlyList<string> Errors, IReadOnlyList<string> Unknown) Check(AppCatalog apps, TweakCatalog tweaks)
    {
        var errors = new List<string>();
        if (Schema != 1)
        {
            errors.Add($"Unknown loadout version {Schema}.");
        }

        if (ModeValue is not SetupMode mode)
        {
            errors.Add($"Unknown mode '{Mode}'.");
            return (errors, []);
        }

        if (mode == SetupMode.Business && (Settings?.Count ?? 0) > 0)
        {
            errors.Add("A business loadout can't change Windows settings (D-004).");
        }

        foreach (var my in MyApps ?? [])
        {
            if (my is null || !my.IsValid)
            {
                errors.Add($"Your app '{my?.Winget}' isn't a valid winget package ID.");
            }
        }

        var unknown = new List<string>();
        var shownApps = apps.ForMode(mode).Select(a => a.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        shownApps.UnionWith((MyApps ?? []).Where(m => m is not null).Select(m => MyApp.IdPrefix + m.Winget));
        unknown.AddRange((Apps ?? []).Where(id => !shownApps.Contains(id)).Select(id => "app " + id));
        var shownTweaks = tweaks.Tweaks.Where(t => t.Modes.Contains(ModeKeys.Of(mode))).Select(t => t.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        unknown.AddRange((Settings ?? []).Where(id => !shownTweaks.Contains(id)).Select(id => "setting " + id));
        return (errors, unknown);
    }
}

/// <summary>Small local numbers that make the app feel like yours: runs, personal best, learned shortcuts, sound.</summary>
public sealed class ForgeStats
{
    public int Runs { get; set; }

    public double? BestSeconds { get; set; }

    public bool Sound { get; set; } = true;

    public Dictionary<string, int> Shortcuts { get; init; } = [];

    /// <summary>Update versions you chose to skip: winget ID to version (roadmap step 5).</summary>
    public Dictionary<string, string> SkippedUpdates { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A shortcut counts as learned after three uses; its hint then fades from the bottom bar.</summary>
    public const int LearnedAfter = 3;

    public bool Learned(string shortcut) => Shortcuts.TryGetValue(shortcut, out var n) && n >= LearnedAfter;

    public void Used(string shortcut) => Shortcuts[shortcut] = Shortcuts.TryGetValue(shortcut, out var n) ? n + 1 : 1;

    /// <summary>Records a clean real run. Returns true when it beat the previous best.</summary>
    public bool RecordRun(double seconds)
    {
        Runs++;
        var best = BestSeconds is null || seconds < BestSeconds;
        if (best)
        {
            BestSeconds = seconds;
        }

        return best;
    }

    public static ForgeStats Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<ForgeStats>(File.ReadAllText(path), Json.Options) ?? new ForgeStats() : new ForgeStats();
        }
        catch (JsonException)
        {
            return new ForgeStats();
        }
    }

    public void Save(string path)
    {
        LocalPath.Require(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json.Options));
        File.Move(tmp, path, overwrite: true);
    }

    public static string Duration(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Round(seconds));
        return t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes} min {t.Seconds} s" : $"{t.Seconds} s";
    }
}
