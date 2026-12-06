using System.Text.Json;

namespace BadcoolForge.Setup.Core;

/// <summary>A program from Windows' own uninstall list (D-022).</summary>
public sealed record InstalledProgram(
    string RegistryPath,
    string Name,
    string? Publisher,
    string? Version,
    string? InstallLocation,
    string? UninstallString,
    string? QuietUninstallString,
    string? MsiProductCode)
{
    /// <summary>The command Forge runs: quiet first, then msiexec for MSI products, then the program's own uninstaller.</summary>
    public (string File, string Arguments, bool Quiet)? UninstallCommand()
    {
        if (MsiProductCode is { } code && LeftoverRules.IsGuid(code))
        {
            return ("msiexec.exe", $"/x {code} /qn /norestart", true);
        }

        if (!string.IsNullOrWhiteSpace(QuietUninstallString) && CommandLine.Split(QuietUninstallString) is { } quiet)
        {
            return (quiet.File, quiet.Arguments, true);
        }

        if (!string.IsNullOrWhiteSpace(UninstallString) && CommandLine.Split(UninstallString) is { } normal)
        {
            return (normal.File, normal.Arguments, false);
        }

        return null;
    }
}

public enum FindKind
{
    Folder,
    Shortcut,
    RegistryKey,
}

/// <summary>Something a program left behind, with a rating like the settings (safe / care).</summary>
public sealed record Leftover(FindKind Kind, string Path, string Rating, string Why, long Bytes);

/// <summary>Splits a command line from the registry into the program and its arguments, without a shell.</summary>
public static class CommandLine
{
    public static (string File, string Arguments)? Split(string command)
    {
        var c = command.Trim();
        if (c.Length == 0)
        {
            return null;
        }

        if (c[0] == '"')
        {
            var end = c.IndexOf('"', 1);
            return end < 1 ? null : (c[1..end], c[(end + 1)..].Trim());
        }

        var exe = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe > 0)
        {
            return (c[..(exe + 4)], c[(exe + 4)..].Trim());
        }

        var space = c.IndexOf(' ');
        return space < 0 ? (c, "") : (c[..space], c[(space + 1)..].Trim());
    }
}

/// <summary>
/// What counts as a leftover, and what Forge must never touch (D-022). Pure functions, tested on any OS.
/// </summary>
public static class LeftoverRules
{
    /// <summary>Names too general to ever match a program by themselves.</summary>
    private static readonly HashSet<string> TooGeneral = new(StringComparer.OrdinalIgnoreCase)
    {
        "microsoft", "windows", "common", "commonfiles", "program", "programs", "packages", "temp", "cache", "data",
        "google", "mozilla", "apple", "adobe", "intel", "nvidia", "amd", "realtek", "dell", "hp", "lenovo", "app", "apps",
        "setup", "update", "updater", "installer", "uninstall", "users", "public", "default", "system", "tools", "software",
    };

    public static bool IsGuid(string s) => Guid.TryParse(s.Trim('{', '}'), out _) && s.StartsWith('{') && s.EndsWith('}');

    /// <summary>
    /// Letters, digits, + and # only, lower case: "Notepad++ (64-bit)" -> "notepad++64bit". Keeping + and # stops
    /// "Notepad++" from matching Windows' own "Notepad" (a bug the Windows self-check caught).
    /// </summary>
    public static string Normalize(string name) =>
        new(name.Where(c => char.IsLetterOrDigit(c) || c is '+' or '#').Select(char.ToLowerInvariant).ToArray());

    /// <summary>
    /// The program's name with version and bitness noise removed, used for matching folders:
    /// "Notepad++ (64-bit x64)" -> "notepad", "VLC media player" -> "vlcmediaplayer".
    /// </summary>
    public static string Stem(string name)
    {
        return string.Concat(StemWords(name));
    }

    /// <summary>The stem as normalized words: "VLC media player" -> vlc, media, player.</summary>
    public static IReadOnlyList<string> StemWords(string name)
    {
        var cut = name.IndexOfAny(['(', ',']);
        var head = cut > 2 ? name[..cut] : name;
        return head.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => !IsNoise(w))
            .Select(Normalize)
            .Where(w => w.Length > 0)
            .ToList();

        // Version numbers (24.09, v3.0.21) and bitness (x64, 64-bit) say nothing about which folder is the program's.
        static bool IsNoise(string w)
        {
            var bare = w.TrimStart('v', 'V');
            return (bare.Length > 0 && char.IsDigit(bare[0]) && bare.All(c => char.IsDigit(c) || c == '.'))
                || IsBits(w);
        }

        static bool IsBits(string w) =>
            w.Equals("x64", StringComparison.OrdinalIgnoreCase) || w.Equals("x86", StringComparison.OrdinalIgnoreCase)
            || w.Equals("64-bit", StringComparison.OrdinalIgnoreCase) || w.Equals("32-bit", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A folder belongs to the program when its name is the program's stem, or a word-start of it (at least 4 letters, not a general word).</summary>
    public static bool FolderMatches(string folderName, InstalledProgram program)
    {
        var f = Normalize(folderName);
        if (f.Length < 4 || TooGeneral.Contains(f))
        {
            return false;
        }

        var words = StemWords(program.Name);
        var stem = string.Concat(words);
        if (f == stem || f == Normalize(program.Name))
        {
            return true;
        }

        // Whole leading words only ("VLC media" for "VLC media player"), and at least half the name.
        for (var k = 1; k < words.Count; k++)
        {
            var lead = string.Concat(words.Take(k));
            if (f == lead && lead.Length * 2 >= stem.Length)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Paths Forge never moves, whatever a scan suggests: drive roots, the Windows folder, Program Files and
    /// ProgramData themselves, Common Files, anything of Microsoft's, WindowsApps, profile roots, network paths.
    /// </summary>
    public static bool IsProtected(string path, KnownRoots roots)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
        {
            return true;
        }

        var p = Clean(path);
        if (p.Length <= 3)
        {
            return true;
        }

        foreach (var exact in roots.All())
        {
            if (string.Equals(p, Clean(exact), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (Under(p, roots.Windows))
        {
            return true;
        }

        // Shortcuts live under ...\Microsoft\Windows\Start Menu\Programs; judge only what's below Programs.
        var parts = p.Split('\\', '/');
        var programs = Array.FindIndex(parts, s => s.Equals("Programs", StringComparison.OrdinalIgnoreCase));
        if (programs > 0 && parts[programs - 1].Equals("Start Menu", StringComparison.OrdinalIgnoreCase))
        {
            parts = parts[(programs + 1)..];
            if (parts.Length == 0)
            {
                return true;
            }
        }

        if (parts.Any(s => s.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase) || s.Equals("WinSxS", StringComparison.OrdinalIgnoreCase)
            || s.Equals("Common Files", StringComparison.OrdinalIgnoreCase) || s.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        // A whole user profile, or anything directly in Users.
        return Under(p, roots.Users) && parts.Length <= Clean(roots.Users).Split('\\', '/').Length + 1;
    }

    /// <summary>How sure Forge is, and why: program files and shortcuts are safe; personal data and registry settings need care.</summary>
    public static (string Rating, string Why) Rate(FindKind kind, string path, KnownRoots roots, bool isInstallLocation)
    {
        if (kind == FindKind.Shortcut)
        {
            return (Ratings.Safe, "A Start menu or desktop shortcut that points to the removed program.");
        }

        if (kind == FindKind.RegistryKey)
        {
            return (Ratings.Care, "Its settings in the registry. A .reg backup is kept for 14 days.");
        }

        if (isInstallLocation || Under(path, roots.ProgramFiles) || Under(path, roots.ProgramFilesX86))
        {
            return (Ratings.Safe, "Program files the uninstaller left behind.");
        }

        return (Ratings.Care, "Its settings and data, for example saved logins or game saves. Only gone for good after 14 days.");
    }

    private static string Clean(string path) => path.Replace('/', '\\').TrimEnd('\\');

    private static bool Under(string path, string? root) =>
        !string.IsNullOrEmpty(root) && Clean(path).StartsWith(Clean(root) + "\\", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Where Windows keeps things on this PC. Real values on Windows, made-up ones in tests.</summary>
public sealed record KnownRoots(
    string Windows,
    string ProgramFiles,
    string? ProgramFilesX86,
    string ProgramData,
    string Users,
    string UserProfile,
    string AppData,
    string LocalAppData)
{
    public IEnumerable<string> All()
    {
        yield return Windows;
        yield return ProgramFiles;
        if (ProgramFilesX86 is not null)
        {
            yield return ProgramFilesX86;
        }

        yield return ProgramData;
        yield return Users;
        yield return UserProfile;
        yield return AppData;
        yield return LocalAppData;
    }
}

/// <summary>Exports, deletes and re-imports registry keys. reg.exe on Windows, a fake in tests.</summary>
public interface IRegistryBackup
{
    bool Exists(string keyPath);

    void Export(string keyPath, string regFile);

    void Delete(string keyPath);

    void Import(string regFile);
}

public sealed record QuarantineItem(FindKind Kind, string Original, string Stored);

public sealed record QuarantineBatch(string Id, string Program, DateTimeOffset Created, DateTimeOffset Expires, List<QuarantineItem> Items);

/// <summary>
/// The 14-day rollback (owner's idea, D-022). Leftovers move into a dated folder; registry keys are exported
/// first. Restore puts everything back. On the first start after the expiry the batch is deleted for good.
/// </summary>
public sealed class QuarantineStore(string root, IRegistryBackup registry)
{
    public static readonly TimeSpan Keep = TimeSpan.FromDays(14);

    private string Manifest => Path.Combine(root, "quarantine.json");

    public List<QuarantineBatch> Batches { get; private set; } = [];

    public void Load()
    {
        Batches = File.Exists(Manifest)
            ? JsonSerializer.Deserialize<List<QuarantineBatch>>(File.ReadAllText(Manifest), Json.Options) ?? []
            : [];
    }

    private void Save()
    {
        LocalPath.Require(Manifest);
        Directory.CreateDirectory(root);
        var tmp = Manifest + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(Batches, Json.Options));
        File.Move(tmp, Manifest, overwrite: true);
    }

    /// <summary>Moves the picked leftovers in. Each item that can't move (in use, protected) is reported and left alone.</summary>
    public (QuarantineBatch Batch, List<string> Problems) Add(string program, IEnumerable<Leftover> leftovers, KnownRoots roots, DateTimeOffset now)
    {
        var id = now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + " " + Safe(program);
        var folder = Path.Combine(root, id);
        LocalPath.Require(folder);
        Directory.CreateDirectory(folder);
        var batch = new QuarantineBatch(id, program, now, now + Keep, []);
        var problems = new List<string>();
        var n = 0;
        foreach (var l in leftovers)
        {
            n++;
            try
            {
                if (l.Kind == FindKind.RegistryKey)
                {
                    var file = Path.Combine(folder, $"{n:000}.reg");
                    registry.Export(l.Path, file);
                    registry.Delete(l.Path);
                    batch.Items.Add(new QuarantineItem(l.Kind, l.Path, file));
                    continue;
                }

                if (LeftoverRules.IsProtected(l.Path, roots))
                {
                    problems.Add($"{l.Path}: protected, left alone.");
                    continue;
                }

                var stored = Path.Combine(folder, $"{n:000}", Path.GetFileName(l.Path.TrimEnd('\\', '/')));
                Directory.CreateDirectory(Path.GetDirectoryName(stored)!);
                if (l.Kind == FindKind.Folder)
                {
                    Directory.Move(l.Path, stored);
                }
                else
                {
                    File.Move(l.Path, stored);
                }

                batch.Items.Add(new QuarantineItem(l.Kind, l.Path, stored));
            }
            catch (Exception ex)
            {
                problems.Add($"{l.Path}: {ex.Message}");
            }
        }

        Batches.Add(batch);
        Save();
        return (batch, problems);
    }

    /// <summary>Puts a batch back where it came from. Items whose original place is taken again are kept and reported.</summary>
    public List<string> Restore(string batchId)
    {
        var problems = new List<string>();
        var batch = Batches.FirstOrDefault(b => b.Id == batchId) ?? throw new InvalidOperationException("No such quarantine batch.");
        foreach (var item in Enumerable.Reverse(batch.Items).ToList())
        {
            try
            {
                switch (item.Kind)
                {
                    case FindKind.RegistryKey:
                        registry.Import(item.Stored);
                        break;
                    case FindKind.Folder when Directory.Exists(item.Original):
                        problems.Add($"{item.Original} exists again; the old copy stays in quarantine.");
                        continue;
                    case FindKind.Folder:
                        Directory.CreateDirectory(Path.GetDirectoryName(item.Original)!);
                        Directory.Move(item.Stored, item.Original);
                        break;
                    default:
                        if (File.Exists(item.Original))
                        {
                            problems.Add($"{item.Original} exists again; the old copy stays in quarantine.");
                            continue;
                        }

                        Directory.CreateDirectory(Path.GetDirectoryName(item.Original)!);
                        File.Move(item.Stored, item.Original);
                        break;
                }

                batch.Items.Remove(item);
            }
            catch (Exception ex)
            {
                problems.Add($"{item.Original}: {ex.Message}");
            }
        }

        if (batch.Items.Count == 0)
        {
            Remove(batch);
        }
        else
        {
            Save();
        }

        return problems;
    }

    /// <summary>Deletes every batch past its 14 days. Returns how many went.</summary>
    public int Purge(DateTimeOffset now)
    {
        var due = Batches.Where(b => b.Expires <= now).ToList();
        foreach (var b in due)
        {
            Remove(b);
        }

        return due.Count;
    }

    public void DeleteNow(string batchId)
    {
        if (Batches.FirstOrDefault(b => b.Id == batchId) is { } b)
        {
            Remove(b);
        }
    }

    public long Size(QuarantineBatch batch)
    {
        var folder = Path.Combine(root, batch.Id);
        try
        {
            return Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0;
        }
        catch
        {
            return 0;
        }
    }

    private void Remove(QuarantineBatch batch)
    {
        var folder = Path.Combine(root, batch.Id);
        LocalPath.Require(folder);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }

        Batches.Remove(batch);
        Save();
    }

    private static string Safe(string name)
    {
        var s = new string(name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '.' ? c : '_').ToArray()).Trim();
        return s.Length > 40 ? s[..40] : s.Length == 0 ? "program" : s;
    }
}
