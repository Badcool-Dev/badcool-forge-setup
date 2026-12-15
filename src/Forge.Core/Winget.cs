using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BadcoolForge.Setup.Core;

/// <summary>Builds winget command lines and reads its output. Arguments are always an array, never one shell string.</summary>
public static partial class Winget
{
    public const string Exe = "winget.exe";

    /// <summary>winget's own package (App Installer). Updating it replaces winget.exe for a moment (D-027).</summary>
    public const string SelfId = "Microsoft.AppInstaller";

    public static bool IsWingetItself(string wingetId) => string.Equals(wingetId, SelfId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The apps in run order: winget's own update goes last, everything else keeps its order (D-027).
    /// While App Installer updates, winget.exe can't be started, so an app right after it would fail.
    /// </summary>
    public static IReadOnlyList<AppEntry> WingetItselfLast(IEnumerable<AppEntry> apps) =>
        apps.OrderBy(a => IsWingetItself(a.Winget) ? 1 : 0).ToList();

    /// <summary>
    /// winget's upgrade list often ends a name with the installed version ("Linkus Desktop Client 1.17.4",
    /// "... Redistributable (x64) - 14.50.35719"). Shown next to "-> new version" that reads like the old
    /// version is the app's name, so it's cut off when it matches the installed version.
    /// </summary>
    public static string NameWithoutVersion(string name, string installedVersion)
    {
        var n = name.Trim();
        var m = TrailingVersion().Match(n);
        if (!m.Success || m.Groups[1].Value.Trim().Length == 0 || installedVersion.Length == 0)
        {
            return n;
        }

        var v = m.Groups[2].Value;
        var iv = installedVersion.Trim().TrimStart('v', 'V');
        return iv.Equals(v, StringComparison.OrdinalIgnoreCase) || iv.StartsWith(v + ".", StringComparison.OrdinalIgnoreCase)
            || v.StartsWith(iv + ".", StringComparison.OrdinalIgnoreCase)
            ? m.Groups[1].Value.Trim()
            : n;
    }

    // "Name 1.2.3", "Name - 1.2.3" or "Name v1.2.3" at the very end. Group 1 = the name, group 2 = the version.
    [GeneratedRegex(@"^(.*?)(?:\s+-)?\s+[vV]?(\d+(?:\.\d+)+)$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingVersion();

    public const string ReturnCodesDoc =
        "https://github.com/microsoft/winget-cli/blob/master/doc/windows/package-manager/winget/returnCodes.md";

    public const int PackageNotFound = unchecked((int)0x8A150014);

    public static bool CanRefreshSource(int code) => (uint)code is 0x8A15000F or 0x8A150045;

    public static bool IsSourceFailure(int code) => CanRefreshSource(code)
        || (uint)code is 0x8A15000B or 0x8A150012 or 0x8A150015 or 0x8A15004B;

    internal static IReadOnlyList<string> SourceLookupArgs(string id, string source)
    {
        ValidatePackage(id, source);
        return ["search", "--id", id, "--exact", "--source", source,
            "--accept-source-agreements", "--disable-interactivity"];
    }

    internal static IReadOnlyList<string> SourceUpdateArgs(string source) =>
        ["source", "update", "--name", source, "--disable-interactivity"];

    private static void ValidatePackage(string id, string source)
    {
        var valid = source switch
        {
            AppEntry.WingetSource => Ids.IsWingetId(id),
            AppEntry.StoreSource => Ids.IsStoreId(id),
            _ => false,
        };
        if (!valid)
        {
            throw new ArgumentException($"'{id}' isn't a valid {source} ID.", nameof(id));
        }
    }

    public static IReadOnlyList<string> InstallArgs(string id, string source = AppEntry.WingetSource)
    {
        ValidatePackage(id, source);
        return
        [
            "install", "--id", id, "--exact", "--source", source, "--silent",
            "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
        ];
    }

    public static IReadOnlyList<string> InstallArgs(AppEntry app) => InstallArgs(app.Winget, app.SourceName);

    /// <summary>Updates every installed app winget knows (D-016).</summary>
    public static IReadOnlyList<string> UpgradeAllArgs() =>
    [
        "upgrade", "--all", "--source", "winget", "--silent",
        "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
    ];

    /// <summary>Updates one installed app (roadmap step 5).</summary>
    public static IReadOnlyList<string> UpgradeArgs(string wingetId)
    {
        if (!Ids.IsWingetId(wingetId))
        {
            throw new ArgumentException($"'{wingetId}' isn't a valid winget ID.", nameof(wingetId));
        }

        return
        [
            "upgrade", "--id", wingetId, "--exact", "--source", "winget", "--silent",
            "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
        ];
    }

    /// <summary>Lists installed apps that have a newer version in the winget source.</summary>
    public static IReadOnlyList<string> UpgradeListArgs() =>
        ["upgrade", "--source", "winget", "--accept-source-agreements", "--disable-interactivity"];

    /// <summary>Searches the whole winget source (roadmap step 5). The query is one argument, never shell text.</summary>
    public static IReadOnlyList<string> SearchArgs(string query)
    {
        var q = query.Trim();
        if (q.Length is < 2 or > 60 || q.Any(char.IsControl))
        {
            throw new ArgumentException("Search for 2 to 60 characters.", nameof(query));
        }

        return ["search", q, "--source", "winget", "--accept-source-agreements", "--disable-interactivity"];
    }

    /// <summary>
    /// Reads winget's text tables (search, upgrade): finds the header line above the dashes, cuts each row at the
    /// header's column starts. Spinner lines before the table and the summary line after it are skipped.
    /// </summary>
    public static IReadOnlyList<IReadOnlyDictionary<string, string>> ParseTable(string output)
    {
        var rows = new List<IReadOnlyDictionary<string, string>>();
        var lines = output.Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            var cleaned = lines[i];
            var cut = cleaned.LastIndexOf('\r');
            if (cut >= 0)
            {
                lines[i] = cleaned[(cut + 1)..];
            }
        }

        var dash = lines.FindIndex(l => l.Trim().Length >= 10 && l.Trim().All(c => c == '-'));
        if (dash < 1)
        {
            return rows;
        }

        var header = lines[dash - 1];
        var starts = new List<(string Name, int Start)>();
        for (var i = 0; i < header.Length; i++)
        {
            if (header[i] != ' ' && (i == 0 || header[i - 1] == ' '))
            {
                var end = header.IndexOf(' ', i);
                starts.Add((header[i..(end < 0 ? header.Length : end)], i));
            }
        }

        // The header can begin with spinner leftovers; keep from the "Name" column on.
        var nameAt = starts.FindIndex(s => s.Name == "Name");
        if (nameAt < 0)
        {
            return rows;
        }

        starts = starts.Skip(nameAt).ToList();
        foreach (var line in lines.Skip(dash + 1))
        {
            if (line.Trim().Length == 0 || line.Length <= starts[^1].Start - 1 && !line.Contains("  ", StringComparison.Ordinal))
            {
                continue;
            }

            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var c = 0; c < starts.Count; c++)
            {
                var from = starts[c].Start;
                var to = c + 1 < starts.Count ? starts[c + 1].Start : line.Length;
                row[starts[c].Name] = from >= line.Length ? "" : line[from..Math.Min(to, line.Length)].Trim();
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Search or upgrade rows with a usable ID; rows whose ID winget cut short (ends in …) are dropped.</summary>
    public static IReadOnlyList<(string Name, string Id, string Version, string Available)> Packages(string output) =>
        ParseTable(output)
            .Select(r => (
                Name: r.GetValueOrDefault("Name") ?? "",
                Id: r.GetValueOrDefault("Id") ?? "",
                Version: r.GetValueOrDefault("Version") ?? "",
                Available: r.GetValueOrDefault("Available") ?? ""))
            .Where(p => Ids.IsWingetId(p.Id))
            .ToList();

    /// <summary>One fast call that lists every installed app winget knows (winget and Store sources), as JSON.</summary>
    public static IReadOnlyList<string> ExportArgs(string outputFile) =>
        ["export", "--output", outputFile, "--accept-source-agreements"];

    public static IReadOnlyList<string> VersionArgs() => ["--version"];

    /// <summary>Reads the file written by winget export and returns the package IDs (case-insensitive).</summary>
    public static IReadOnlySet<string> ParseExport(string json)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("Sources", out var sources) || sources.ValueKind != JsonValueKind.Array)
        {
            return ids;
        }

        foreach (var source in sources.EnumerateArray())
        {
            if (!source.TryGetProperty("Packages", out var packages) || packages.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            foreach (var p in packages.EnumerateArray())
            {
                if (p.TryGetProperty("PackageIdentifier", out var id) && id.GetString() is { Length: > 0 } s)
                {
                    ids.Add(s);
                }
            }
        }

        return ids;
    }

    /// <summary>winget exit codes are HRESULTs; shown as hex, like Microsoft's docs list them.</summary>
    public static string Hex(int exitCode) => "0x" + unchecked((uint)exitCode).ToString("X8", CultureInfo.InvariantCulture);

    /// <summary>
    /// Lines of winget output worth logging. Drops spinner and progress-bar lines
    /// and download counters, keeps everything with words in it.
    /// </summary>
    public static bool IsWorthLogging(string line)
    {
        var t = line.Trim();
        if (t.Length == 0 || t is "-" or "\\" or "|" or "/")
        {
            return false;
        }

        if (t.Contains('█') || t.Contains('▒'))
        {
            return false;
        }

        return t.Any(char.IsLetter);
    }
}
