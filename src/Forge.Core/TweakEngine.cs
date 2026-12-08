using System.Text.Json;

namespace BadcoolForge.Setup.Core;

/// <summary>What a registry value looks like right now.</summary>
/// <param name="Exists">False when the value isn't there.</param>
/// <param name="OtherKind">Set when the value exists with a type Forge doesn't handle (binary, multi-string...). Forge never touches those.</param>
public sealed record RegValue(bool Exists, int? Dword, string? Text, string? OtherKind = null)
{
    public static readonly RegValue Missing = new(false, null, null);
}

/// <summary>The only way Forge reads or writes the registry. Real on Windows, fake in tests.</summary>
public interface IRegistryStore
{
    RegValue Read(string hive, string key, string name);

    void WriteDword(string hive, string key, string name, int value);

    void WriteText(string hive, string key, string name, string value);

    void Delete(string hive, string key, string name);
}

/// <summary>The value before Forge changed it.</summary>
public sealed record SavedValue(string Hive, string Key, string Name, bool Existed, int? Dword, string? Text);

public sealed record JournalEntry(string TweakId, DateTimeOffset AppliedAt, IReadOnlyList<SavedValue> Before);

/// <summary>Everything Forge changed and can put back. Saved as JSON on this PC.</summary>
public sealed class UndoJournal
{
    public List<JournalEntry> Entries { get; init; } = [];

    /// <summary>Built-in apps Forge removed (D-020). Reinstall from the Store is their undo.</summary>
    public List<RemovedApp> RemovedApps { get; init; } = [];

    public JournalEntry? Find(string tweakId) => Entries.LastOrDefault(e => e.TweakId == tweakId);

    public static UndoJournal Load(string path)
    {
        if (!File.Exists(path))
        {
            return new UndoJournal();
        }

        return JsonSerializer.Deserialize<UndoJournal>(File.ReadAllText(path), Json.Options) ?? new UndoJournal();
    }

    /// <summary>Writes to a temporary file first, then swaps it in, so a crash never leaves half a journal.</summary>
    public void Save(string path)
    {
        LocalPath.Require(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json.Options));
        File.Move(tmp, path, overwrite: true);
    }
}

public enum TweakOutcome
{
    Applied,
    AlreadySet,
    WouldApply,
    Undone,
    WouldUndo,
    NothingToUndo,
    Failed,
}

public sealed record TweakResult(string TweakId, TweakOutcome Outcome, string Message)
{
    public bool IsChange => Outcome is TweakOutcome.Applied or TweakOutcome.Undone;
}

/// <summary>Applies and undoes tweaks. Saves the old value of everything before it writes.</summary>
public sealed class TweakEngine(IRegistryStore registry)
{
    public bool IsApplied(TweakEntry tweak) => tweak.Set.All(s => Matches(registry.Read(s.Hive, s.Key, s.Name), s));

    /// <summary>
    /// Settings Forge applied (they're in the undo journal) that are no longer set: a big Windows update,
    /// another tool or a person changed them back. Roadmap step 3, "Keep my settings".
    /// </summary>
    public IReadOnlyList<TweakEntry> Drifted(TweakCatalog catalog, UndoJournal journal) =>
        catalog.Tweaks
            .Where(t => journal.Find(t.Id) is not null)
            .Where(t =>
            {
                try
                {
                    return !IsApplied(t);
                }
                catch
                {
                    return false;
                }
            })
            .ToList();

    public TweakResult Apply(TweakEntry tweak, UndoJournal journal, bool testMode)
    {
        if (IsApplied(tweak))
        {
            return new(tweak.Id, TweakOutcome.AlreadySet, "Already set. Nothing changed.");
        }

        var before = new List<SavedValue>();
        foreach (var s in tweak.Set)
        {
            var now = registry.Read(s.Hive, s.Key, s.Name);
            if (now.OtherKind is not null)
            {
                return new(tweak.Id, TweakOutcome.Failed, $"{s.Name} exists with type {now.OtherKind}. Forge leaves it alone.");
            }

            before.Add(new SavedValue(s.Hive, s.Key, s.Name, now.Exists, now.Dword, now.Text));
        }

        if (testMode)
        {
            return new(tweak.Id, TweakOutcome.WouldApply, "Test mode: would set " + string.Join("; ", tweak.Set));
        }

        var written = new List<SavedValue>();
        try
        {
            for (var i = 0; i < tweak.Set.Count; i++)
            {
                Write(tweak.Set[i]);
                written.Add(before[i]);
            }
        }
        catch (Exception ex)
        {
            foreach (var old in Enumerable.Reverse(written))
            {
                TryRestore(old);
            }

            return new(tweak.Id, TweakOutcome.Failed, NotChangedMessage(tweak, ex));
        }

        // Keep the oldest "before": if the tweak was applied, changed by hand and applied again,
        // Undo still goes back to how the PC was before Forge first touched it.
        if (journal.Find(tweak.Id) is null)
        {
            journal.Entries.Add(new JournalEntry(tweak.Id, DateTimeOffset.Now, before));
        }

        return new(tweak.Id, TweakOutcome.Applied, "Done. Undo puts back the old value.");
    }

    public TweakResult Undo(string tweakId, UndoJournal journal, bool testMode)
    {
        var entry = journal.Find(tweakId);
        if (entry is null)
        {
            return new(tweakId, TweakOutcome.NothingToUndo, "Forge didn't change this, so there is nothing to undo.");
        }

        if (testMode)
        {
            return new(tweakId, TweakOutcome.WouldUndo, $"Test mode: would put back {entry.Before.Count} value(s).");
        }

        try
        {
            foreach (var old in Enumerable.Reverse(entry.Before))
            {
                Restore(old);
            }
        }
        catch (Exception ex)
        {
            return new(tweakId, TweakOutcome.Failed, "Couldn't put the old value back: " + ex.Message);
        }

        journal.Entries.Remove(entry);
        return new(tweakId, TweakOutcome.Undone, "Old value put back.");
    }

    /// <summary>
    /// Access denied even though Forge runs as administrator means Windows itself, or the organisation that
    /// manages the PC, protects this value (D-027). Say so plainly and where to change it by hand.
    /// </summary>
    public static string NotChangedMessage(TweakEntry tweak, Exception ex)
    {
        if (ex is not UnauthorizedAccessException)
        {
            return "Couldn't change it, so nothing was kept: " + ex.Message;
        }

        var text = "Windows won't let apps change this setting on this PC (it's protected, or managed by an organisation), so nothing was kept.";
        return string.IsNullOrWhiteSpace(tweak.ByHand) ? text : text + " Change it yourself: " + tweak.ByHand.Trim() + ".";
    }

    private static bool Matches(RegValue now, RegSetting want) =>
        now.Exists && now.OtherKind is null && (want.Dword is int d ? now.Dword == d : now.Text == want.Text);

    private void Write(RegSetting s)
    {
        if (s.Dword is int d)
        {
            registry.WriteDword(s.Hive, s.Key, s.Name, d);
        }
        else
        {
            registry.WriteText(s.Hive, s.Key, s.Name, s.Text ?? "");
        }
    }

    private void Restore(SavedValue old)
    {
        if (!old.Existed)
        {
            registry.Delete(old.Hive, old.Key, old.Name);
        }
        else if (old.Dword is int d)
        {
            registry.WriteDword(old.Hive, old.Key, old.Name, d);
        }
        else
        {
            registry.WriteText(old.Hive, old.Key, old.Name, old.Text ?? "");
        }
    }

    private void TryRestore(SavedValue old)
    {
        try
        {
            Restore(old);
        }
        catch
        {
            // Best effort while rolling back a failed apply; the failure itself is reported.
        }
    }
}
