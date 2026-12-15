namespace BadcoolForge.Setup.Core;

/// <summary>
/// What the command line asked for (D-024). Unattended mode for IT:
/// <c>BadcoolForgeSetup.exe --loadout office.forge.json --run [--yes] [--test] [--exit]</c>.
/// <list type="bullet">
/// <item><c>--run</c>: start the loadout by itself after a 10 s countdown anyone at the PC can stop.</item>
/// <item><c>--yes</c>: no countdown, start at once.</item>
/// <item><c>--test</c>: Test mode, nothing is installed or changed.</item>
/// <item><c>--exit</c>: close when finished; the exit code says how it went (<see cref="ExitCodes"/>).</item>
/// </list>
/// </summary>
public sealed record StartOptions(
    string? SelfCheck,
    string? Loadout,
    bool Run,
    bool Yes,
    bool Test,
    bool Exit,
    bool Resume,
    IReadOnlyList<string> Problems)
{
    public static readonly StartOptions None = new(null, null, false, false, false, false, false, []);

    public static StartOptions Parse(IReadOnlyList<string> args)
    {
        string? selfCheck = null, loadout = null;
        bool run = false, yes = false, test = false, exit = false, resume = false;
        var problems = new List<string>();
        for (var i = 0; i < args.Count; i++)
        {
            var a = args[i];
            switch (a.ToLowerInvariant())
            {
                case "--selfcheck":
                    selfCheck = i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "selfcheck";
                    break;
                case "--loadout":
                    if (i + 1 < args.Count && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    {
                        loadout = args[++i];
                    }
                    else
                    {
                        problems.Add("--loadout needs a file name after it.");
                    }

                    break;
                case "--run":
                    run = true;
                    break;
                case "--yes":
                    yes = true;
                    break;
                case "--test":
                    test = true;
                    break;
                case "--exit":
                    exit = true;
                    break;
                case "--resume":
                    resume = true;
                    break;
                default:
                    problems.Add($"Unknown option '{a}'.");
                    break;
            }
        }

        if (run && loadout is null)
        {
            problems.Add("--run needs --loadout <file>: Forge only runs by itself from a loadout.");
        }

        if ((yes || exit) && !run)
        {
            problems.Add("--yes and --exit only work together with --run.");
        }

        if (selfCheck is not null && run)
        {
            problems.Add("--run can't be used with --selfcheck.");
        }

        return new StartOptions(selfCheck, loadout, run, yes, test, exit, resume, problems);
    }

    /// <summary>Runs by itself only when nothing on the command line was wrong.</summary>
    public bool Unattended => Run && Problems.Count == 0;
}

/// <summary>Exit codes for <c>--run --exit</c>, so a script can tell how it went.</summary>
public static class ExitCodes
{
    /// <summary>Everything ran (or was already there).</summary>
    public const int Ok = 0;

    /// <summary>A run stopped early or at least one item failed. The report says which.</summary>
    public const int Failed = 1;

    /// <summary>Nothing ran: a wrong option, or the loadout couldn't be read or was refused.</summary>
    public const int Refused = 2;

    /// <summary>Forge itself hit an error it didn't expect.</summary>
    public const int Crashed = 3;

    public static int For(RunSummary s) => s.Failed > 0 || s.Stopped ? Failed : Ok;
}
