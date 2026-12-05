using System.Text.Json;

namespace BadcoolForge.Setup.Core;

/// <summary>A built-in Windows app Forge can remove on personal PCs (D-020).</summary>
public sealed record BloatEntry(string Id, string Name, string Package, string Store, string Rating, string About, string? Why = null);

public sealed record BloatCatalog(int Schema, string? About, IReadOnlyList<BloatEntry> Apps)
{
    public static BloatCatalog Parse(string json) =>
        JsonSerializer.Deserialize<BloatCatalog>(json, Json.Options) ?? throw new InvalidDataException("The built-in app list is empty.");

    public IReadOnlyList<string> Validate()
    {
        var problems = new List<string>();
        if (Schema != 1)
        {
            problems.Add($"Unknown built-in app list schema {Schema}.");
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in Apps)
        {
            var who = string.IsNullOrWhiteSpace(a.Id) ? "(no id)" : a.Id;
            if (!seen.Add(a.Id ?? ""))
            {
                problems.Add($"{who}: duplicate id.");
            }

            if (!AppxRemover.IsPackageName(a.Package))
            {
                problems.Add($"{who}: '{a.Package}' isn't a package name.");
            }

            if (!Ids.IsStoreId(a.Store))
            {
                problems.Add($"{who}: '{a.Store}' isn't a Store ID, so it couldn't be reinstalled.");
            }

            if (a.Rating is not (Ratings.Safe or Ratings.Care))
            {
                problems.Add($"{who}: rating must be safe or care.");
            }
            else if (a.Rating == Ratings.Care && string.IsNullOrWhiteSpace(a.Why))
            {
                problems.Add($"{who}: a care rating needs a why.");
            }
        }

        return problems;
    }
}

/// <summary>A built-in app Forge removed; reinstalling it from the Store is the undo.</summary>
public sealed record RemovedApp(string Id, string Package, string Store, DateTimeOffset RemovedAt);

/// <summary>
/// Lists and removes built-in apps with Windows PowerShell's own Appx commands, for the current account.
/// Package names are checked before they reach the command line.
/// </summary>
public sealed class AppxRemover(IProcessRunner processes, string powershellExe)
{
    public static bool IsPackageName(string? name) =>
        !string.IsNullOrEmpty(name) && name.Length <= 100 && name.Contains('.') && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '.');

    public static IReadOnlyList<string> ListArgs() =>
        ["-NoProfile", "-NonInteractive", "-Command", "Get-AppxPackage | ForEach-Object { $_.Name }"];

    public static IReadOnlyList<string> RemoveArgs(string package)
    {
        if (!IsPackageName(package))
        {
            throw new ArgumentException($"'{package}' isn't a package name.", nameof(package));
        }

        return ["-NoProfile", "-NonInteractive", "-Command", $"Get-AppxPackage -Name '{package}' | Remove-AppxPackage -ErrorAction Stop"];
    }

    public async Task<IReadOnlySet<string>> InstalledAsync()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await processes.RunAsync(powershellExe, ListArgs(), line =>
        {
            var t = line.Trim();
            if (IsPackageName(t))
            {
                lock (names)
                {
                    names.Add(t);
                }
            }
        }, CancellationToken.None);
        return names;
    }

    public async Task<(bool Ok, string Message)> RemoveAsync(BloatEntry app)
    {
        var errors = new List<string>();
        var code = await processes.RunAsync(powershellExe, RemoveArgs(app.Package), line =>
        {
            if (line.Trim().Length > 0)
            {
                lock (errors)
                {
                    errors.Add(line.Trim());
                }
            }
        }, CancellationToken.None);
        if (code == 0)
        {
            return (true, "Removed. Reinstall brings it back from the Microsoft Store.");
        }

        var text = string.Join(" ", errors);
        var cut = text.IndexOf("At line:", StringComparison.Ordinal);
        return (false, cut > 0 ? text[..cut].Trim() : text.Length > 0 ? text : $"PowerShell returned {code}.");
    }
}
