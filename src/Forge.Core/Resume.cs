using System.Text.Json;

namespace BadcoolForge.Setup.Core;

/// <summary>
/// Resume after reboot (0.4, D-023): what's left of a real run, saved after every item. If an installer
/// restarts the PC, or the power goes, Forge opens at the next sign-in with exactly what was left.
/// </summary>
public sealed class ResumeState
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(3);

    public int Schema { get; init; } = 1;

    public string Mode { get; init; } = ModeKeys.Personal;

    public List<string> Apps { get; init; } = [];

    public List<string> Settings { get; init; } = [];

    public List<string> Remove { get; init; } = [];

    public bool UpgradeAll { get; set; }

    public DateTimeOffset Started { get; init; }

    public bool IsEmpty => Apps.Count == 0 && Settings.Count == 0 && Remove.Count == 0 && !UpgradeAll;

    /// <summary>A run that stopped days ago is old news: the PC has changed since. It's dropped, not resumed.</summary>
    public bool IsStale(DateTimeOffset now) => now - Started > MaxAge;

    public SetupMode? ModeValue => Mode switch
    {
        ModeKeys.Business => SetupMode.Business,
        ModeKeys.Personal => SetupMode.Personal,
        _ => null,
    };

    /// <summary>An item is finished (done, already there, failed or skipped): never retried by a resume.</summary>
    public void Finished(PlanItem item)
    {
        switch (item.Kind)
        {
            case PlanItem.App:
                Apps.Remove(item.Id);
                break;
            case PlanItem.Tweak:
                Settings.Remove(item.Id);
                break;
            case PlanItem.Remove:
                Remove.Remove(item.Id);
                break;
            case PlanItem.Upgrade:
                UpgradeAll = false;
                break;
        }
    }

    public static ResumeState? Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<ResumeState>(File.ReadAllText(path), Json.Options) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void Save(string path)
    {
        LocalPath.Require(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json.Options));
        File.Move(tmp, path, overwrite: true);
    }

    public static void Clear(string path)
    {
        if (File.Exists(path))
        {
            LocalPath.Require(path);
            File.Delete(path);
        }
    }
}
