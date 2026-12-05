using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using BadcoolForge.Setup.Core;
using Microsoft.Win32;

namespace BadcoolForge.Setup;

/// <summary>The real registry. Always the 64-bit view, so policies land where Windows reads them.</summary>
internal sealed class WindowsRegistryStore : IRegistryStore
{
    public RegValue Read(string hive, string key, string name)
    {
        using var root = Root(hive);
        using var k = root.OpenSubKey(key, writable: false);
        if (k is null)
        {
            return RegValue.Missing;
        }

        var value = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (value is null)
        {
            return RegValue.Missing;
        }

        return k.GetValueKind(name) switch
        {
            RegistryValueKind.DWord => new RegValue(true, (int)value, null),
            RegistryValueKind.String => new RegValue(true, null, (string)value),
            var other => new RegValue(true, null, null, other.ToString()),
        };
    }

    public void WriteDword(string hive, string key, string name, int value)
    {
        using var root = Root(hive);
        using var k = root.CreateSubKey(key, writable: true);
        k.SetValue(name, value, RegistryValueKind.DWord);
    }

    public void WriteText(string hive, string key, string name, string value)
    {
        using var root = Root(hive);
        using var k = root.CreateSubKey(key, writable: true);
        k.SetValue(name, value, RegistryValueKind.String);
    }

    public void Delete(string hive, string key, string name)
    {
        using var root = Root(hive);
        using var k = root.OpenSubKey(key, writable: true);
        k?.DeleteValue(name, throwOnMissingValue: false);
    }

    private static RegistryKey Root(string hive) => hive switch
    {
        "HKLM" => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64),
        "HKCU" => RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64),
        _ => throw new ArgumentException($"Unknown hive {hive}.", nameof(hive)),
    };
}

/// <summary>Starts a program with arguments as a list (never one shell string) and streams its output.</summary>
internal sealed class ProcessRunner : IProcessRunner
{
    public async Task<int> RunAsync(string file, IReadOnlyList<string> args, Action<string> onLine, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        using var process = new Process { StartInfo = psi };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                onLine(e.Data);
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                onLine(e.Data);
            }
        };

        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // Already gone.
            }

            throw;
        }

        return process.ExitCode;
    }
}

/// <summary>Facts about this PC for the strip at the top.</summary>
internal static class SystemInfo
{
    public static int Build => Environment.OSVersion.Version.Build;

    public static string WindowsName()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var product = k?.GetValue("ProductName") as string ?? "Windows";
            var display = k?.GetValue("DisplayVersion") as string ?? "";

            // Windows 11 still reports "Windows 10" in ProductName; the build number tells the truth.
            if (Build >= WindowsVersion.FirstWindows11Build)
            {
                product = product.Replace("Windows 10", "Windows 11", StringComparison.Ordinal);
            }

            return $"{product} {display}".Trim();
        }
        catch
        {
            return "Windows";
        }
    }

    public static string Account => WindowsIdentity.GetCurrent().Name;

    public static bool IsAdmin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    public static string FreeSpace()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            return $"{drive.AvailableFreeSpace / 1_000_000_000} GB free";
        }
        catch
        {
            return "disk unknown";
        }
    }
}

internal static partial class NativeMethods
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaTextColor = 36;

    /// <summary>Dark title bar on Windows 10 2004+ and 11; exact colour on Windows 11. Ignored where unsupported.</summary>
    public static void DarkTitleBar(nint hwnd)
    {
        var on = 1;
        _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref on, sizeof(int));
        var caption = 0x00110F0E; // #0E0F11 as 0x00BBGGRR
        _ = DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref caption, sizeof(int));
        var border = 0x00224D6B; // #6B4D22, a cooled ember edge around the window (Windows 11)
        _ = DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref border, sizeof(int));
        var text = 0x00ECE9E7; // #E7E9EC title text
        _ = DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref text, sizeof(int));
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
