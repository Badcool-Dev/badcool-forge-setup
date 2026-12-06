namespace BadcoolForge.Setup.Core;

/// <summary>
/// Forge only ever writes on the PC it runs on (D-007). Every file write goes through Require().
/// </summary>
public static class LocalPath
{
    public static bool IsSafe(string path, out string reason)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            reason = "No path given.";
            return false;
        }

        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
        {
            reason = "Network paths are never written to.";
            return false;
        }

        if (!Path.IsPathFullyQualified(path))
        {
            reason = "Only full paths are written to.";
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root))
            {
                reason = "The drive can't be read.";
                return false;
            }

            var type = new DriveInfo(root).DriveType;
            if (type is not (DriveType.Fixed or DriveType.Removable))
            {
                reason = $"Drive {root} is {type}; Forge only writes to local disks.";
                return false;
            }
        }

        reason = "";
        return true;
    }

    public static void Require(string path)
    {
        if (!IsSafe(path, out var reason))
        {
            throw new InvalidOperationException($"Blocked: {path}. {reason}");
        }
    }
}

/// <summary>Where Forge keeps its own files: logs and the undo journal. Never in the user's documents.</summary>
public sealed record ForgePaths(string Root)
{
    public static ForgePaths Default() =>
        new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "BadcoolForge", "Setup"));

    public string Logs => Path.Combine(Root, "Logs");

    public string Journal => Path.Combine(Root, "undo-journal.json");

    public string Stats => Path.Combine(Root, "stats.json");

    public string Quarantine => Path.Combine(Root, "Quarantine");

    public string Resume => Path.Combine(Root, "resume.json");

    public string Reports => Path.Combine(Root, "Reports");

    public string MyApps => Path.Combine(Root, "my-apps.json");
}
