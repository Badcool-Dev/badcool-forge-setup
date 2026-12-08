using System.Text.Json;

namespace BadcoolForge.Setup.Core;

/// <summary>One registry value a tweak sets. Exactly one of Dword or Text is used.</summary>
public sealed record RegSetting(string Hive, string Key, string Name, int? Dword, string? Text)
{
    public override string ToString() =>
        $@"{Hive}\{Key}\{Name} = {(Dword is int d ? d.ToString(System.Globalization.CultureInfo.InvariantCulture) : "\"" + Text + "\"")}";
}

public sealed record TweakEntry(
    string Id,
    string Name,
    string Category,
    IReadOnlyList<string> Modes,
    string Windows,
    string Kind,
    bool Recommended,
    bool RestartExplorer,
    string About,
    string? Doc,
    IReadOnlyList<RegSetting> Set,
    string Rating = Ratings.Safe,
    string? Why = null,
    string? ByHand = null)
{
    public bool ShownIn(SetupMode mode, int windowsBuild) =>
        Modes.Contains(ModeKeys.Of(mode)) && (Windows != "11" || windowsBuild >= WindowsVersion.FirstWindows11Build);

    public string KindLabel => Kind == "policy" ? "Microsoft policy" : "Windows setting";

    public string RatingLabel => Ratings.Label(Rating);
}

/// <summary>Traffic-light ratings for Windows settings (roadmap step 2).</summary>
public static class Ratings
{
    public const string Safe = "safe";
    public const string Care = "care";
    public const string Expert = "expert";

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Safe, Care, Expert };

    public static string Label(string rating) => rating switch
    {
        Care => "Use with care",
        Expert => "Expert",
        _ => "Safe",
    };
}

public sealed record TweakCatalog(int Schema, string? About, IReadOnlyList<TweakEntry> Tweaks)
{
    /// <summary>Only these registry roots may ever be written. Keeps a bad catalog from touching anything else.</summary>
    private static readonly string[] AllowedKeyPrefixes =
    [
        @"SOFTWARE\Policies\Microsoft\",
        @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced",
        @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager",
        @"Control Panel\International\User Profile",
        @"Software\Microsoft\Windows\CurrentVersion\Policies\",
    ];

    /// <summary>Where Microsoft documents its policies: the classic Policies tree, and Windows' own per-app policy keys (Paint).</summary>
    private static bool IsPolicyKey(string key) =>
        key.StartsWith(@"SOFTWARE\Policies\", StringComparison.OrdinalIgnoreCase)
        || key.StartsWith(@"Software\Microsoft\Windows\CurrentVersion\Policies\", StringComparison.OrdinalIgnoreCase);

    public static TweakCatalog Parse(string json) =>
        JsonSerializer.Deserialize<TweakCatalog>(json, Json.Options)
        ?? throw new InvalidDataException("The tweak catalog is empty.");

    public static TweakCatalog Load(string path) => Parse(File.ReadAllText(path));

    public IReadOnlyList<TweakEntry> ForMode(SetupMode mode, int windowsBuild) =>
        Tweaks.Where(t => t.ShownIn(mode, windowsBuild)).ToList();

    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (Schema != 1)
        {
            problems.Add($"Unknown tweak schema {Schema}.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in Tweaks)
        {
            var who = string.IsNullOrWhiteSpace(t.Id) ? "(no id)" : t.Id;
            if (!seen.Add(t.Id ?? ""))
            {
                problems.Add($"{who}: duplicate id.");
            }

            if ((t.Modes ?? []).Contains(ModeKeys.Business))
            {
                problems.Add($"{who}: tweaks are personal-only (D-004). Company PCs follow their IT's policies.");
            }

            if (t.Kind is not ("policy" or "setting"))
            {
                problems.Add($"{who}: kind must be policy or setting.");
            }

            if (t.Windows is not ("10+" or "11"))
            {
                problems.Add($"{who}: windows must be 10+ or 11.");
            }

            if (!Ratings.All.Contains(t.Rating ?? ""))
            {
                problems.Add($"{who}: rating must be safe, care or expert.");
            }
            else if (t.Rating != Ratings.Safe && string.IsNullOrWhiteSpace(t.Why))
            {
                problems.Add($"{who}: a {t.Rating} rating needs a why.");
            }

            if (t.Recommended && t.Rating != Ratings.Safe)
            {
                problems.Add($"{who}: only safe settings can be recommended.");
            }

            if (t.Set is null || t.Set.Count == 0)
            {
                problems.Add($"{who}: sets nothing.");
                continue;
            }

            foreach (var s in t.Set)
            {
                if (s.Hive is not ("HKLM" or "HKCU"))
                {
                    problems.Add($"{who}: hive must be HKLM or HKCU.");
                }

                if ((s.Dword is null) == (s.Text is null))
                {
                    problems.Add($"{who}: {s.Name} needs exactly one of dword or text.");
                }

                if (!AllowedKeyPrefixes.Any(p => s.Key.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                {
                    problems.Add($"{who}: key {s.Key} is outside the allowed registry areas.");
                }

                if (t.Kind == "policy" && !IsPolicyKey(s.Key))
                {
                    problems.Add($"{who}: a policy tweak must write under SOFTWARE\\Policies.");
                }

                if (s.Hive == "HKLM" && !IsPolicyKey(s.Key))
                {
                    problems.Add($"{who}: machine-wide values are only allowed for documented policies.");
                }
            }
        }

        return problems;
    }
}

public static class WindowsVersion
{
    public const int FirstWindows11Build = 22000;
}
