using System.Text.Json;

namespace BadcoolForge.Setup.Core;

/// <summary>Who the PC is for. Chosen on the first screen.</summary>
public enum SetupMode
{
    /// <summary>A company PC: business apps, licence warnings, no Windows tweaks.</summary>
    Business,

    /// <summary>Someone's own PC: personal apps plus privacy and cleanup settings.</summary>
    Personal,
}

public static class ModeKeys
{
    public const string Business = "business";
    public const string Personal = "personal";

    public static string Of(SetupMode mode) => mode == SetupMode.Business ? Business : Personal;
}

/// <summary>Licence values used in the catalog.</summary>
public static class Licences
{
    public const string Free = "free";
    public const string PersonalOnly = "personal-only";
    public const string Paid = "paid";
    public const string Depends = "depends";

    /// <summary>Found by searching winget: Forge hasn't checked its licence. Never allowed in the catalog file.</summary>
    public const string Unknown = "unknown";

    /// <summary>An update for an app already on the PC; no licence badge.</summary>
    public const string Update = "update";

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Free, PersonalOnly, Paid, Depends };

    /// <summary>Short label for the list. Empty for free apps (no badge needed).</summary>
    public static string Label(string licence) => licence switch
    {
        PersonalOnly => "Free at home only",
        Paid => "Paid licence",
        Depends => "Free tier, limits",
        Unknown => "Not reviewed by Forge",
        _ => "",
    };

    /// <summary>True when a business should look at the licence before installing.</summary>
    public static bool NeedsBusinessCheck(string licence) => licence is not (Free or Update);
}

public sealed record AppEntry(
    string Id,
    string Name,
    string Winget,
    string Category,
    IReadOnlyList<string> Modes,
    IReadOnlyList<string> Recommended,
    string Licence,
    string About,
    string? Source = null,
    string? UpdateTo = null)
{
    /// <summary>An update row (roadmap step 5): Forge runs winget upgrade instead of install.</summary>
    public bool IsUpdate => !string.IsNullOrEmpty(UpdateTo);

    public static AppEntry FromSearch(string name, string id) =>
        new("search:" + id, name, id, "Found on winget", [ModeKeys.Business, ModeKeys.Personal], [], Licences.Unknown,
            "Found by searching winget. Forge hasn't reviewed this one: check the publisher before installing.");

    public static AppEntry ForUpdate(string name, string id, string from, string to) =>
        new("update:" + id, name, id, "Updates", [ModeKeys.Business, ModeKeys.Personal], [], Licences.Update,
            $"Installed {from}, newer version {to} available.", null, to);

    public const string WingetSource = "winget";
    public const string StoreSource = "msstore";

    /// <summary>winget (the community list, default) or msstore (Microsoft Store apps, which winget can also install).</summary>
    public string SourceName => string.IsNullOrEmpty(Source) ? WingetSource : Source;

    public bool IsStore => SourceName == StoreSource;

    public bool ShownIn(SetupMode mode) => Modes.Contains(ModeKeys.Of(mode));

    public bool RecommendedFor(SetupMode mode) => Recommended.Contains(ModeKeys.Of(mode));
}

public sealed record AppCatalog(int Schema, string? About, IReadOnlyList<AppEntry> Apps)
{
    public static AppCatalog Parse(string json) =>
        JsonSerializer.Deserialize<AppCatalog>(json, Json.Options)
        ?? throw new InvalidDataException("The app catalog is empty.");

    public static AppCatalog Load(string path) => Parse(File.ReadAllText(path));

    public IReadOnlyList<AppEntry> ForMode(SetupMode mode) => Apps.Where(a => a.ShownIn(mode)).ToList();

    /// <summary>Structure problems. The winget IDs themselves are checked by tools/check_catalog.py.</summary>
    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (Schema != 1)
        {
            problems.Add($"Unknown catalog schema {Schema}.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenWinget = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in Apps)
        {
            var who = string.IsNullOrWhiteSpace(app.Id) ? "(no id)" : app.Id;
            if (!seen.Add(app.Id ?? ""))
            {
                problems.Add($"{who}: duplicate id.");
            }

            if (!seenWinget.Add(app.Winget ?? ""))
            {
                problems.Add($"{who}: winget ID {app.Winget} is listed twice.");
            }

            if (string.IsNullOrWhiteSpace(app.Name) || string.IsNullOrWhiteSpace(app.Category) || string.IsNullOrWhiteSpace(app.About))
            {
                problems.Add($"{who}: name, category and about are required.");
            }

            if (app.SourceName is not (AppEntry.WingetSource or AppEntry.StoreSource))
            {
                problems.Add($"{who}: source must be winget or msstore.");
            }
            else if (app.IsStore ? !Ids.IsStoreId(app.Winget) : !Ids.IsWingetId(app.Winget))
            {
                problems.Add($"{who}: '{app.Winget}' doesn't look like a {(app.IsStore ? "Microsoft Store" : "winget")} ID.");
            }

            if (!Licences.All.Contains(app.Licence ?? ""))
            {
                problems.Add($"{who}: unknown licence '{app.Licence}'.");
            }

            var modes = app.Modes ?? [];
            if (modes.Count == 0 || modes.Any(m => m is not (ModeKeys.Business or ModeKeys.Personal)))
            {
                problems.Add($"{who}: modes must be business and/or personal.");
            }

            if ((app.Recommended ?? []).Any(r => !modes.Contains(r)))
            {
                problems.Add($"{who}: recommended for a mode it isn't shown in.");
            }

            if (app.Licence == Licences.PersonalOnly && (app.Recommended ?? []).Contains(ModeKeys.Business))
            {
                problems.Add($"{who}: a personal-only licence can't be recommended for business.");
            }
        }

        return problems;
    }
}

internal static class Ids
{
    /// <summary>Microsoft Store product IDs: 12 capital letters and digits, like 9NKSQGP7F2NH.</summary>
    public static bool IsStoreId(string? id) =>
        id is { Length: 12 } && id.All(c => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c));

    /// <summary>Publisher.Package, letters, digits and . - + _ only. Arguments are passed as an array, never through a shell.</summary>
    public static bool IsWingetId(string? id) =>
        !string.IsNullOrEmpty(id)
        && id.Contains('.')
        && !id.StartsWith('.')
        && !id.EndsWith('.')
        && id.All(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '+' or '_');
}

internal static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
    };
}
