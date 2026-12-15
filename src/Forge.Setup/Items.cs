using System.ComponentModel;
using System.Runtime.CompilerServices;
using BadcoolForge.Setup.Core;

namespace BadcoolForge.Setup;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        Raise(name);
        return true;
    }

    protected void Raise(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class StepItem(int index, string title) : Observable
{
    private string subtitle = "";
    private bool isCurrent;
    private bool isDone;
    private bool isReachable;

    public int Index => index;

    public string Number => (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public string Title => title;

    public string Subtitle { get => subtitle; set => Set(ref subtitle, value); }

    public bool IsCurrent { get => isCurrent; set => Set(ref isCurrent, value); }

    public bool IsDone { get => isDone; set => Set(ref isDone, value); }

    public bool IsReachable { get => isReachable; set => Set(ref isReachable, value); }
}

public sealed class CategoryChip(string name) : Observable
{
    private bool isChecked;

    public string Name => name;

    public bool IsChecked { get => isChecked; set => Set(ref isChecked, value); }
}

public sealed class AppItem(AppEntry entry) : Observable
{
    private bool isChecked;
    private bool isInstalled;

    public AppEntry Entry => entry;

    public string Name => entry.Name;

    public string About => entry.About;

    public string Category => entry.Category;

    /// <summary>Two letters for the steel tile: "Google Chrome" GC, "7-Zip" 7Z, "VLC media player" VLC.</summary>
    public string Initials
    {
        get
        {
            var words = entry.Name.Split([' ', '-', '+', '.'], StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 0 && words[0].Length is >= 2 and <= 3 && words[0].All(char.IsUpper))
            {
                return words[0];
            }

            var letters = words.Where(w => char.IsLetterOrDigit(w[0])).Take(2).Select(w => char.ToUpperInvariant(w[0])).ToArray();
            return letters.Length switch
            {
                0 => "?",
                1 => (entry.Name.Length > 1 ? entry.Name[..2] : entry.Name).ToUpperInvariant(),
                _ => new string(letters),
            };
        }
    }

    public string LicenceLabel => Licences.Label(entry.Licence);

    public bool HasLicenceLabel => LicenceLabel.Length > 0;

    /// <summary>Installed from the Microsoft Store (through winget's msstore source).</summary>
    public bool IsStore => entry.IsStore;

    public bool IsUpdate => entry.IsUpdate;

    /// <summary>A winget search result: can be kept with Add (D-026).</summary>
    public bool IsSearchResult => entry.Id.StartsWith("search:", StringComparison.Ordinal);

    /// <summary>One of My apps: can be dropped with Remove.</summary>
    public bool IsMine => entry.Id.StartsWith(MyApp.IdPrefix, StringComparison.Ordinal);

    /// <summary>"133.0 → 134.0.1" on update rows.</summary>
    public string UpdateLabel => entry.IsUpdate ? "\u2192 " + entry.UpdateTo : "";

    public bool IsChecked { get => isChecked; set => Set(ref isChecked, value); }

    public bool IsInstalled { get => isInstalled; set => Set(ref isInstalled, value); }

    public bool Matches(string search) =>
        search.Length == 0
        || entry.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
        || entry.About.Contains(search, StringComparison.OrdinalIgnoreCase)
        || entry.Category.Contains(search, StringComparison.OrdinalIgnoreCase)
        || entry.Winget.Contains(search, StringComparison.OrdinalIgnoreCase);
}

public sealed class TweakItem(TweakEntry entry) : Observable
{
    private bool isChecked;
    private bool isApplied;
    private bool canUndo;
    private bool isDrifted;

    public TweakEntry Entry => entry;

    public string Name => entry.Name;

    public string About => entry.About;

    public string Category => entry.Category;

    public string KindLabel => entry.KindLabel;

    public string Rating => entry.Rating;

    public string RatingLabel => entry.RatingLabel;

    public string Why => entry.Why ?? "";

    public bool HasWhy => Why.Length > 0;

    public bool IsChecked { get => isChecked; set => Set(ref isChecked, value); }

    public bool IsApplied
    {
        get => isApplied;
        set
        {
            if (Set(ref isApplied, value))
            {
                Raise(nameof(StatusText));
                Raise(nameof(HasStatus));
            }
        }
    }

    public bool CanUndo
    {
        get => canUndo;
        set
        {
            if (Set(ref canUndo, value))
            {
                Raise(nameof(StatusText));
                Raise(nameof(HasStatus));
            }
        }
    }

    /// <summary>Forge set it, and something changed it back since.</summary>
    public bool IsDrifted
    {
        get => isDrifted;
        set
        {
            if (Set(ref isDrifted, value))
            {
                Raise(nameof(StatusText));
                Raise(nameof(HasStatus));
            }
        }
    }

    public string StatusText => IsDrifted ? "Changed since Forge set it" : CanUndo ? "Set by Forge" : IsApplied ? "Already set" : "";

    public bool HasStatus => StatusText.Length > 0;
}

public sealed class PlanRow(PlanItem item) : Observable
{
    private ItemState state = ItemState.Waiting;
    private string detail = "Waiting";

    public PlanItem Item => item;

    public string Title => item.Title;

    public string KindLabel => item.Kind switch
    {
        PlanItem.App => "App",
        PlanItem.Restore => "Windows",
        PlanItem.Upgrade => "Update",
        PlanItem.Tweak => "Setting",
        PlanItem.Remove => "Removal",
        _ => item.Kind,
    };

    public ItemState State
    {
        get => state;
        set
        {
            if (Set(ref state, value))
            {
                Raise(nameof(StateText));
            }
        }
    }

    public string StateText => state switch
    {
        ItemState.Waiting => "Waiting",
        ItemState.Running => "Working",
        ItemState.Done => "Forged",
        ItemState.AlreadyThere => "Already there",
        ItemState.WouldRun => "Test mode",
        ItemState.Failed => "Failed",
        ItemState.Skipped => "Skipped",
        _ => state.ToString(),
    };

    public string Detail { get => detail; set => Set(ref detail, value); }
}
