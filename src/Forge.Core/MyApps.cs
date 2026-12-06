using System.Text.Json;
using System.Text.RegularExpressions;

namespace BadcoolForge.Setup.Core;

/// <summary>An app you added yourself from a winget search (D-026): only its winget ID and name are kept.</summary>
public sealed record MyApp(string Winget, string Name, string? Source = null)
{
    public const string IdPrefix = "my:";
    public const string Category = "My apps";

    /// <summary>A winget package ID (Publisher.App, or a 12-character Store ID). Nothing else is ever passed to winget.</summary>
    private static readonly Regex IdPattern = new(@"^[A-Za-z0-9][A-Za-z0-9.\-_+]{0,127}$", RegexOptions.CultureInvariant);

    public static bool IsValidId(string? id) => id is not null && IdPattern.IsMatch(id) && !id.Contains("..", StringComparison.Ordinal);

    public bool IsValid => IsValidId(Winget) && !string.IsNullOrWhiteSpace(Name) && Name.Length <= 100
        && (Source is null or AppEntry.WingetSource or AppEntry.StoreSource);

    /// <summary>Shown like a catalog app, in both modes, always marked "Not reviewed by Forge".</summary>
    public AppEntry ToEntry() =>
        new(IdPrefix + Winget, Name.Trim(), Winget, Category, [ModeKeys.Business, ModeKeys.Personal], [], Licences.Unknown,
            "Added by you from a winget search. Forge hasn't reviewed it: check the publisher before installing.",
            Source == AppEntry.WingetSource ? null : Source);

    public static MyApp From(AppEntry e) => new(e.Winget, e.Name, e.Source);
}

/// <summary>Your own apps on this PC: <c>my-apps.json</c> next to the logs. Never sent anywhere.</summary>
public sealed class MyAppList
{
    public const int MaxApps = 500;

    public int Schema { get; init; } = 1;

    public List<MyApp> Apps { get; init; } = [];

    public bool Contains(string winget) => Apps.Any(a => a.Winget.Equals(winget, StringComparison.OrdinalIgnoreCase));

    /// <summary>Adds a valid app once. Returns false (and why) when it's refused.</summary>
    public bool Add(MyApp app, out string reason)
    {
        if (!app.IsValid)
        {
            reason = $"'{app.Winget}' doesn't look like a winget package ID.";
            return false;
        }

        if (Contains(app.Winget))
        {
            reason = $"{app.Name} is already in My apps.";
            return false;
        }

        if (Apps.Count >= MaxApps)
        {
            reason = $"My apps is full ({MaxApps}). Remove some first.";
            return false;
        }

        Apps.Add(app with { Name = app.Name.Trim() });
        reason = "";
        return true;
    }

    public bool Remove(string winget) => Apps.RemoveAll(a => a.Winget.Equals(winget, StringComparison.OrdinalIgnoreCase)) > 0;

    /// <summary>Invalid entries in the file (edited by hand, damaged) are dropped, not passed to winget.</summary>
    public static MyAppList Load(string path)
    {
        try
        {
            var list = File.Exists(path) ? JsonSerializer.Deserialize<MyAppList>(File.ReadAllText(path), Json.Options) : null;
            if (list is null)
            {
                return new MyAppList();
            }

            var clean = new MyAppList();
            foreach (var a in list.Apps ?? [])
            {
                clean.Add(a, out _);
            }

            return clean;
        }
        catch (JsonException)
        {
            return new MyAppList();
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
}
