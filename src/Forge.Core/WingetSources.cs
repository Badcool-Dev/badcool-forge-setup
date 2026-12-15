namespace BadcoolForge.Setup.Core;

/// <summary>Exactly the command that an interactive user is being asked to approve.</summary>
public sealed record SourceRefresh(string Source, int Code, string Command);

/// <summary>Read each selected catalog before starting any part of a live plan.</summary>
internal sealed class WingetSources(IProcessRunner processes, Action<string> log, TimeSpan timeout,
    Func<SourceRefresh, bool>? confirm)
{
    public async Task<string?> CheckAsync(IReadOnlyList<AppEntry> apps, bool upgradeAll, CancellationToken ct)
    {
        var probes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in apps)
        {
            probes.TryAdd(app.IsUpdate ? AppEntry.WingetSource : app.SourceName, app.Winget);
        }

        if (upgradeAll)
        {
            probes.TryAdd(AppEntry.WingetSource, "7zip.7zip");
        }

        var offered = false;
        foreach (var (source, id) in probes)
        {
            var stage = "check";
            string? originalError = null;
            string Blocked(string reason) =>
                $"WinGet source '{source}' {stage} failed ({reason}).{originalError} Check your connection and source access, then try again or contact IT.";

            try
            {
                var lookup = Winget.SourceLookupArgs(id, source);
                log($"Checking WinGet source '{source}' with {id}...");
                var code = await ExecuteAsync(lookup, ct);
                if (Winget.CanRefreshSource(code) && !offered && confirm is not null)
                {
                    offered = true;
                    log($"WinGet source '{source}' returned {Winget.Hex(code)}. Asking before any refresh.");
                    var refresh = Winget.SourceUpdateArgs(source);
                    var command = "winget " + string.Join(' ', refresh);
                    if (!confirm(new SourceRefresh(source, code, command)))
                    {
                        return Blocked($"{Winget.Hex(code)}, refresh declined");
                    }

                    originalError = $" Initial check returned {Winget.Hex(code)}.";
                    stage = "refresh";
                    log("Approved: " + command);
                    var refreshCode = await ExecuteAsync(refresh, ct);
                    if (refreshCode != 0)
                    {
                        return Blocked(Winget.Hex(refreshCode));
                    }

                    stage = "recheck";
                    log($"Rechecking WinGet source '{source}'...");
                    code = await ExecuteAsync(lookup, ct);
                }

                // Even an empty result proves that the catalog responded. Handle that app separately.
                if (code == Winget.PackageNotFound)
                {
                    log($"WinGet source '{source}' responded but has no match for {id} ({Winget.Hex(code)}).");
                }
                else if (code != 0)
                {
                    return Blocked(Winget.Hex(code));
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return Blocked("timed out");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return Blocked(ex.Message);
            }
        }

        return null;
    }

    private async Task<int> ExecuteAsync(IReadOnlyList<string> args, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        limit.Token.ThrowIfCancellationRequested();
        var result = await processes.RunAsync(Winget.Exe, args, _ => { }, limit.Token);
        limit.Token.ThrowIfCancellationRequested();
        return result;
    }
}
