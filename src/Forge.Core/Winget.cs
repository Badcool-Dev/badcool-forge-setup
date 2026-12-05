using System.Globalization;
using System.Text.Json;

namespace BadcoolForge.Setup.Core;

/// <summary>Builds winget command lines and reads its output. Arguments are always an array, never one shell string.</summary>
public static class Winget
{
    public const string Exe = "winget.exe";

    public const string ReturnCodesDoc =
        "https://github.com/microsoft/winget-cli/blob/master/doc/windows/package-manager/winget/returnCodes.md";

    public static IReadOnlyList<string> InstallArgs(string wingetId)
    {
        if (!Ids.IsWingetId(wingetId))
        {
            throw new ArgumentException($"'{wingetId}' isn't a valid winget ID.", nameof(wingetId));
        }

        return
        [
            "install", "--id", wingetId, "--exact", "--source", "winget", "--silent",
            "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
        ];
    }

    /// <summary>Updates every installed app winget knows (D-016).</summary>
    public static IReadOnlyList<string> UpgradeAllArgs() =>
    [
        "upgrade", "--all", "--source", "winget", "--silent",
        "--accept-package-agreements", "--accept-source-agreements", "--disable-interactivity",
    ];

    /// <summary>One fast call that lists every installed app winget knows, as JSON.</summary>
    public static IReadOnlyList<string> ExportArgs(string outputFile) =>
        ["export", "--output", outputFile, "--source", "winget", "--accept-source-agreements"];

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
