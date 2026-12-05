using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BadcoolForge.Setup.Core;

/// <summary>
/// Version numbers are MAJOR.MINOR.PATCH (D-012). MAJOR = a main release, MINOR = fixes and improvements,
/// PATCH = test builds and tiny updates. The in-app updater only ever looks at MAJOR.MINOR.
/// </summary>
public sealed partial record AppVersion(int Major, int Minor, int Patch) : IComparable<AppVersion>
{
    public static bool TryParse(string? text, out AppVersion version)
    {
        version = new AppVersion(0, 0, 0);
        var m = Pattern().Match(text?.Trim() ?? "");
        if (!m.Success)
        {
            return false;
        }

        version = new AppVersion(
            int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
            m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0);
        return true;
    }

    /// <summary>Only MAJOR.MINOR counts for updates: 0.3.0 is newer than 0.2.7, 0.2.7 is not newer than 0.2.0.</summary>
    public bool IsNewerFeatureThan(AppVersion other) => Major != other.Major ? Major > other.Major : Minor > other.Minor;

    public int CompareTo(AppVersion? other) =>
        other is null ? 1 : (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));

    public string Short => $"{Major}.{Minor}";

    public override string ToString() => $"{Major}.{Minor}.{Patch}";

    // v1.2 or v1.2.3 (the v is optional). Anything else, like v0.1.0-preview, is not a release the updater offers.
    [GeneratedRegex(@"^v?(\d{1,4})\.(\d{1,4})(?:\.(\d{1,4}))?$", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}

public sealed record ReleaseAsset(string Name, string DownloadUrl, long Size, string? Sha256);

public sealed record Release(string Tag, AppVersion? Version, bool Prerelease, bool Draft, string Notes, string PageUrl, IReadOnlyList<ReleaseAsset> Assets)
{
    public ReleaseAsset? Exe => Assets.FirstOrDefault(a => a.Name.Equals(Updates.ExeName, StringComparison.OrdinalIgnoreCase));
}

public static class Updates
{
    public const string Repo = "Badcool-Dev/badcool-forge-setup";
    public const string ExeName = "BadcoolForgeSetup.exe";
    public static readonly Uri ReleasesApi = new($"https://api.github.com/repos/{Repo}/releases?per_page=30");
    public static readonly Uri ReleasesPage = new($"https://github.com/{Repo}/releases");

    /// <summary>Reads GitHub's release list (REST API JSON).</summary>
    public static IReadOnlyList<Release> ParseReleases(string json)
    {
        var list = new List<Release>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var r in doc.RootElement.EnumerateArray())
        {
            var tag = Str(r, "tag_name");
            var assets = new List<ReleaseAsset>();
            if (r.TryGetProperty("assets", out var a) && a.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in a.EnumerateArray())
                {
                    var digest = Str(asset, "digest");
                    assets.Add(new ReleaseAsset(
                        Str(asset, "name"),
                        Str(asset, "browser_download_url"),
                        asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var size) ? size : 0,
                        digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..].ToLowerInvariant() : null));
                }
            }

            list.Add(new Release(
                tag,
                AppVersion.TryParse(tag, out var v) ? v : null,
                Bool(r, "prerelease"),
                Bool(r, "draft"),
                Str(r, "body"),
                Str(r, "html_url"),
                assets));
        }

        return list;
    }

    /// <summary>
    /// The release to offer, or null. Never a draft or pre-release, never one without the exe,
    /// and only when its MAJOR.MINOR is newer than ours. The newest such release wins.
    /// </summary>
    public static Release? PickUpdate(AppVersion current, IEnumerable<Release> releases) =>
        releases
            .Where(r => !r.Draft && !r.Prerelease && r.Version is not null && r.Exe is not null)
            .Where(r => r.Version!.IsNewerFeatureThan(current))
            .OrderByDescending(r => r.Version)
            .FirstOrDefault();

    /// <summary>Finds a file's hash in a SHA256SUMS.txt ("hash  name" per line).</summary>
    public static string? HashFromSums(string sums, string fileName)
    {
        foreach (var line in sums.Split('\n'))
        {
            var parts = line.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].TrimStart('*').Equals(fileName, StringComparison.OrdinalIgnoreCase) && parts[0].Length == 64)
            {
                return parts[0].ToLowerInvariant();
            }
        }

        return null;
    }

    public static string Sha256Hex(Stream stream) => Convert.ToHexStringLower(SHA256.HashData(stream));

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
