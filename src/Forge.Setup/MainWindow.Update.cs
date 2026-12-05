using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Windows;
using BadcoolForge.Setup.Core;

namespace BadcoolForge.Setup;

/// <summary>In-app updates (D-012): check GitHub, offer newer MAJOR.MINOR releases, download, verify, swap, restart.</summary>
public partial class MainWindow
{
    private static readonly HttpClient Http = CreateHttp();
    private Release? offeredUpdate;

    internal static AppVersion CurrentVersion => AppVersion.TryParse(Version, out var v) ? v : new AppVersion(0, 0, 0);

    /// <summary>Null until the check ran; then whether GitHub answered.</summary>
    internal bool? UpdateCheckAnswered { get; private set; }

    internal Release? OfferedUpdate => offeredUpdate;

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BadcoolForgeSetup", Version));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return http;
    }

    /// <summary>Removes the previous exe left by an update. It may still be closing, so it tries a few times.</summary>
    private static async Task CleanUpOldExeAsync()
    {
        if (Environment.ProcessPath is not { } exe)
        {
            return;
        }

        var old = exe + ".old";
        for (var i = 0; i < 5 && File.Exists(old); i++)
        {
            try
            {
                File.Delete(old);
            }
            catch (IOException)
            {
                await Task.Delay(1000);
            }
            catch (UnauthorizedAccessException)
            {
                await Task.Delay(1000);
            }
        }
    }

    private async Task CheckForUpdateAsync()
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var json = await Http.GetStringAsync(Updates.ReleasesApi, cts.Token);
            offeredUpdate = Updates.PickUpdate(CurrentVersion, Updates.ParseReleases(json));
            UpdateCheckAnswered = true;
            if (offeredUpdate is { Version: { } v })
            {
                UpdateChipText.Text = $"Update to {v.Short}";
                UpdateChip.Visibility = Visibility.Visible;
                log.Write($"Forge Setup {v.Short} is available ({offeredUpdate.Tag}). Click the update chip at the top to get it.");
            }
            else
            {
                log.Write($"Forge Setup {CurrentVersion.Short} is the newest release.");
            }
        }
        catch (Exception ex)
        {
            UpdateCheckAnswered = false;
            log.Write("Couldn't check for updates (offline is fine): " + ex.Message);
        }
    }

    private async void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        if (offeredUpdate is not { Version: { } v, Exe: { } asset } release || running)
        {
            return;
        }

        var notes = release.Notes.Length > 700 ? release.Notes[..700] + "..." : release.Notes;
        var answer = MessageBox.Show(this,
            $"Forge Setup {v.Short} is out (you have {CurrentVersion.Short}).\n\n{notes}\n\n" +
            $"Download {asset.Size / 1_000_000.0:0.#} MB from GitHub, check it, and restart Forge Setup with it?",
            "Update Forge Setup", MessageBoxButton.YesNo, MessageBoxImage.Information);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        UpdateChip.IsEnabled = false;
        var (ok, message) = await DownloadAndSwapAsync(release, asset);
        log.Write(message);
        if (!ok)
        {
            UpdateChip.IsEnabled = true;
            UpdateChipText.Text = $"Update to {v.Short}";
            if (MessageBox.Show(this, message + "\n\nOpen the download page instead?", "Update Forge Setup",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                OpenUrl(release.PageUrl.Length > 0 ? release.PageUrl : Updates.ReleasesPage.ToString());
            }

            return;
        }

        UpdateChipText.Text = "Restarting...";
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true });
        Application.Current.Shutdown();
    }

    /// <summary>Downloads next to the running exe, checks SHA-256, then renames the running exe to .old and puts the new one in its place.</summary>
    private async Task<(bool Ok, string Message)> DownloadAndSwapAsync(Release release, ReleaseAsset asset)
    {
        if (Environment.ProcessPath is not { } exe || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "This copy of Forge Setup can't update itself.");
        }

        var folder = Path.GetDirectoryName(exe)!;
        if (!LocalPath.IsSafe(folder, out var reason))
        {
            return (false, "Forge Setup runs from a place it won't write to: " + reason);
        }

        var download = exe + ".download";
        try
        {
            var expected = asset.Sha256;
            if (expected is null && release.Assets.FirstOrDefault(a => a.Name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) is { } sums)
            {
                expected = Updates.HashFromSums(await Http.GetStringAsync(sums.DownloadUrl), Updates.ExeName);
            }

            if (expected is null)
            {
                return (false, "The release has no checksum, so it wasn't installed.");
            }

            using (var response = await Http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? asset.Size;
                await using var source = await response.Content.ReadAsStreamAsync();
                await using var target = File.Create(download);
                var buffer = new byte[1 << 16];
                long read = 0;
                int n;
                var lastShown = -1;
                while ((n = await source.ReadAsync(buffer)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, n));
                    read += n;
                    var percent = total > 0 ? (int)(read * 100 / total) : 0;
                    if (percent != lastShown)
                    {
                        lastShown = percent;
                        UpdateChipText.Text = $"Downloading {percent}%";
                    }
                }
            }

            UpdateChipText.Text = "Checking...";
            string actual;
            await using (var check = File.OpenRead(download))
            {
                actual = Updates.Sha256Hex(check);
            }

            if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(download);
                return (false, $"The download didn't match its checksum (got {actual[..12]}..., expected {expected[..12]}...). Nothing was changed.");
            }

            File.Move(exe, exe + ".old", overwrite: true);
            File.Move(download, exe);
            return (true, $"Forge Setup {release.Version?.Short} downloaded and checked (SHA-256 {actual[..12]}...). Restarting.");
        }
        catch (Exception ex)
        {
            try
            {
                if (!File.Exists(exe) && File.Exists(exe + ".old"))
                {
                    File.Move(exe + ".old", exe);
                }

                File.Delete(download);
            }
            catch
            {
                // Best effort clean-up; the message below says what happened.
            }

            return (false, "The update didn't finish: " + ex.Message);
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // No browser configured; the log already has the address.
        }
    }
}
