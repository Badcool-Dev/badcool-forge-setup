using System.Diagnostics;
using System.IO;
using BadcoolForge.Setup.Core;
using Microsoft.Win32;

namespace BadcoolForge.Setup;

/// <summary>The Windows side of Clean uninstall (D-022): the installed-programs list, uninstalling, finding leftovers.</summary>
internal static class UninstallParts
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public static KnownRoots Roots() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        NullIfEmpty(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) ?? @"C:\Users",
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>Every program Windows lists in Settings, Apps (machine and user, 64- and 32-bit), without updates and system parts.</summary>
    public static List<InstalledProgram> ReadPrograms()
    {
        var list = new List<InstalledProgram>();
        foreach (var (hive, name) in new[] { (RegistryHive.LocalMachine, "HKLM"), (RegistryHive.CurrentUser, "HKCU") })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var key = root.OpenSubKey(UninstallKey);
                if (key is null)
                {
                    continue;
                }

                foreach (var sub in key.GetSubKeyNames())
                {
                    using var k = key.OpenSubKey(sub);
                    if (k?.GetValue("DisplayName") is not string display || display.Trim().Length == 0
                        || k.GetValue("SystemComponent") is 1
                        || k.GetValue("ParentKeyName") is not null
                        || k.GetValue("ReleaseType") is string rt && rt.Contains("Update", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var path = $@"{name}\{(view == RegistryView.Registry32 && hive == RegistryHive.LocalMachine ? @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" : UninstallKey)}\{sub}";
                    var isMsi = k.GetValue("WindowsInstaller") is 1 && LeftoverRules.IsGuid(sub);
                    list.Add(new InstalledProgram(path, display.Trim(), k.GetValue("Publisher") as string, k.GetValue("DisplayVersion") as string,
                        NullIfEmpty((k.GetValue("InstallLocation") as string)?.Trim().Trim('"')),
                        k.GetValue("UninstallString") as string, k.GetValue("QuietUninstallString") as string, isMsi ? sub : null));
                }
            }
        }

        return list
            .GroupBy(p => (p.Name, p.Version))
            .Select(g => g.First())
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static bool StillInstalled(InstalledProgram p)
    {
        var (hive, sub) = SplitHive(p.RegistryPath);
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var k = root.OpenSubKey(sub);
        return k is not null;
    }

    /// <summary>Runs the uninstaller and waits; uninstallers that hand off to a copy of themselves are waited for by watching the program's entry disappear.</summary>
    public static async Task<(bool Ok, string Message)> UninstallAsync(InstalledProgram p)
    {
        if (p.UninstallCommand() is not { } cmd)
        {
            return (false, "Windows has no uninstall command for it.");
        }

        var psi = new ProcessStartInfo(cmd.File, cmd.Arguments) { UseShellExecute = false };
        using (var proc = Process.Start(psi))
        {
            if (proc is null)
            {
                return (false, "The uninstaller didn't start.");
            }

            await proc.WaitForExitAsync();
        }

        for (var i = 0; i < 120 && StillInstalled(p); i++)
        {
            await Task.Delay(1000);
        }

        return StillInstalled(p)
            ? (false, cmd.Quiet ? "The uninstaller finished but the program is still listed." : "The uninstaller finished or was cancelled; the program is still listed.")
            : (true, "Uninstalled.");
    }

    /// <summary>Looks where programs leave things: their install folder, Program Files, ProgramData, AppData, Start menu, registry.</summary>
    public static List<Leftover> FindLeftovers(InstalledProgram p, KnownRoots roots)
    {
        var found = new Dictionary<string, Leftover>(StringComparer.OrdinalIgnoreCase);

        void AddFolder(string folder, bool isInstall)
        {
            if (!Directory.Exists(folder) || LeftoverRules.IsProtected(folder, roots) || IsLink(folder))
            {
                return;
            }

            var (rating, why) = LeftoverRules.Rate(FindKind.Folder, folder, roots, isInstall);
            found[folder] = new Leftover(FindKind.Folder, folder, rating, why, SizeOf(folder));
        }

        if (p.InstallLocation is { } loc)
        {
            AddFolder(loc, true);
        }

        var bases = new[] { roots.ProgramFiles, roots.ProgramFilesX86, roots.ProgramData, roots.AppData, roots.LocalAppData,
            Path.Combine(roots.LocalAppData, "Programs") };
        foreach (var b in bases.Where(b => b is not null && Directory.Exists(b)).Cast<string>())
        {
            foreach (var dir in SafeDirs(b))
            {
                var name = Path.GetFileName(dir);
                if (LeftoverRules.FolderMatches(name, p))
                {
                    AddFolder(dir, false);
                }
                else if (p.Publisher is { } pub && LeftoverRules.Normalize(name) == LeftoverRules.Normalize(pub))
                {
                    foreach (var inner in SafeDirs(dir).Where(d => LeftoverRules.FolderMatches(Path.GetFileName(d), p)))
                    {
                        AddFolder(inner, false);
                    }
                }
            }
        }

        foreach (var menu in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        }.Where(Directory.Exists))
        {
            IEnumerable<string> links;
            try
            {
                links = Directory.EnumerateFiles(menu, "*.lnk", SearchOption.AllDirectories);
            }
            catch
            {
                continue;
            }

            foreach (var lnk in links.Where(l => LeftoverRules.FolderMatches(Path.GetFileNameWithoutExtension(l), p) && !LeftoverRules.IsProtected(l, roots)))
            {
                var (rating, why) = LeftoverRules.Rate(FindKind.Shortcut, lnk, roots, false);
                found[lnk] = new Leftover(FindKind.Shortcut, lnk, rating, why, new FileInfo(lnk).Length);
            }
        }

        var reg = new RegBackup();
        foreach (var hiveRoot in new[] { @"HKCU\Software", @"HKLM\SOFTWARE", @"HKLM\SOFTWARE\WOW6432Node" })
        {
            foreach (var candidate in RegistryCandidates(hiveRoot, p))
            {
                if (reg.Exists(candidate))
                {
                    var (rating, why) = LeftoverRules.Rate(FindKind.RegistryKey, candidate, roots, false);
                    found[candidate] = new Leftover(FindKind.RegistryKey, candidate, rating, why, 0);
                }
            }
        }

        if (reg.Exists(p.RegistryPath))
        {
            found[p.RegistryPath] = new Leftover(FindKind.RegistryKey, p.RegistryPath, Ratings.Safe, "Its entry in Windows' installed-apps list, left behind by the uninstaller.", 0);
        }

        return [.. found.Values.OrderBy(l => l.Rating == Ratings.Safe ? 0 : 1).ThenBy(l => l.Path)];
    }

    private static IEnumerable<string> RegistryCandidates(string hiveRoot, InstalledProgram p)
    {
        var (hive, sub) = SplitHive(hiveRoot);
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var software = root.OpenSubKey(sub);
        if (software is null)
        {
            yield break;
        }

        foreach (var child in software.GetSubKeyNames())
        {
            if (LeftoverRules.FolderMatches(child, p))
            {
                yield return $@"{hiveRoot}\{child}";
            }
            else if (p.Publisher is { } pub && LeftoverRules.Normalize(child) == LeftoverRules.Normalize(pub))
            {
                using var pubKey = software.OpenSubKey(child);
                foreach (var inner in pubKey?.GetSubKeyNames() ?? [])
                {
                    if (LeftoverRules.FolderMatches(inner, p))
                    {
                        yield return $@"{hiveRoot}\{child}\{inner}";
                    }
                }
            }
        }

    }

    private static IEnumerable<string> SafeDirs(string folder)
    {
        try
        {
            return Directory.GetDirectories(folder);
        }
        catch
        {
            return [];
        }
    }

    private static bool IsLink(string folder) =>
        new DirectoryInfo(folder).Attributes.HasFlag(FileAttributes.ReparsePoint);

    private static long SizeOf(string folder)
    {
        try
        {
            return new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        }
        catch
        {
            return 0;
        }
    }

    internal static (RegistryHive Hive, string Sub) SplitHive(string path)
    {
        var i = path.IndexOf('\\');
        var hive = path[..i] switch
        {
            "HKLM" => RegistryHive.LocalMachine,
            "HKCU" => RegistryHive.CurrentUser,
            var h => throw new ArgumentException($"Unknown hive {h}."),
        };
        return (hive, path[(i + 1)..]);
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}

/// <summary>Registry backup with Windows' own reg.exe; deletes with the registry API.</summary>
internal sealed class RegBackup : IRegistryBackup
{
    public bool Exists(string keyPath)
    {
        var (hive, sub) = UninstallParts.SplitHive(keyPath);
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var k = root.OpenSubKey(sub);
        return k is not null;
    }

    public void Export(string keyPath, string regFile)
    {
        LocalPath.Require(regFile);
        Run("export", keyPath, regFile, "/y");
    }

    public void Delete(string keyPath)
    {
        var (hive, sub) = UninstallParts.SplitHive(keyPath);
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        root.DeleteSubKeyTree(sub, throwOnMissingSubKey: false);
    }

    public void Import(string regFile) => Run("import", regFile);

    private static void Run(params string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "reg.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        using var p = Process.Start(psi) ?? throw new InvalidOperationException("reg.exe didn't start.");
        var err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0)
        {
            throw new InvalidOperationException($"reg {args[0]} failed: {err.Trim()}");
        }
    }
}
