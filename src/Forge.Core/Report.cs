using System.Globalization;
using System.Net;
using System.Text;

namespace BadcoolForge.Setup.Core;

/// <summary>One row of the hand-over report.</summary>
public sealed record ReportLine(string Kind, string Title, ItemState State, string Detail);

/// <summary>
/// Hand-over report (0.5, D-025): what a run installed, changed and removed, and what still needs a person.
/// One self-contained HTML file on this PC (no scripts, no links out), easy to print or save as PDF.
/// </summary>
public sealed record HandOverReport(
    string Version,
    string Pc,
    string Windows,
    string Account,
    string Mode,
    bool TestMode,
    bool Unattended,
    DateTimeOffset Started,
    DateTimeOffset Finished,
    IReadOnlyList<ReportLine> Lines,
    IReadOnlyList<string> Notes)
{
    public static string StateLabel(ItemState state) => state switch
    {
        ItemState.Waiting => "Not reached",
        ItemState.Running => "Interrupted",
        ItemState.Done => "Done",
        ItemState.AlreadyThere => "Already there",
        ItemState.WouldRun => "Would run (test)",
        ItemState.Failed => "Failed",
        ItemState.Skipped => "Skipped",
        _ => state.ToString(),
    };

    public static string KindLabel(string kind) => kind switch
    {
        PlanItem.App => "App",
        PlanItem.Tweak => "Windows setting",
        PlanItem.Restore => "Restore point",
        PlanItem.Upgrade => "Update all apps",
        PlanItem.Remove => "Removed built-in app",
        _ => kind,
    };

    public int Count(ItemState state) => Lines.Count(l => l.State == state);

    /// <summary>What a person still has to look at: failed, skipped or unreached items, plus the run's own notes.</summary>
    public IReadOnlyList<string> NeedsAPerson()
    {
        var list = new List<string>();
        foreach (var l in Lines)
        {
            switch (l.State)
            {
                case ItemState.Failed:
                    list.Add(l.Detail.Length > 0 ? $"{l.Title} failed: {l.Detail}" : $"{l.Title} failed.");
                    break;
                case ItemState.Skipped:
                    list.Add(l.Detail.Length > 0 ? $"{l.Title}: {l.Detail}" : $"{l.Title} was skipped.");
                    break;
                case ItemState.Waiting or ItemState.Running:
                    list.Add($"{l.Title} was not finished (the run was stopped).");
                    break;
            }
        }

        list.AddRange(Notes);
        return list;
    }

    public string FileName =>
        $"Forge report {Safe(Pc)} {Finished.ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture)}{(TestMode ? " (test)" : "")}.html";

    public string ToText()
    {
        var t = new StringBuilder();
        t.AppendLine($"Badcool Forge Setup {Version}: hand-over report{(TestMode ? " (TEST RUN, nothing was changed)" : "")}");
        t.AppendLine($"PC: {Pc}   Windows: {Windows}   Account: {Account}   Mode: {Mode}");
        t.AppendLine($"Run: {Stamp(Started)} to {Stamp(Finished)}{(Unattended ? "   (unattended)" : "")}");
        t.AppendLine();
        foreach (var l in Lines)
        {
            t.AppendLine($"{StateLabel(l.State),-17} {KindLabel(l.Kind),-20} {l.Title}{(l.Detail.Length > 0 ? "  - " + l.Detail : "")}");
        }

        var needs = NeedsAPerson();
        t.AppendLine();
        t.AppendLine(needs.Count == 0 ? "Nothing left for a person to do." : "Still needs a person:");
        foreach (var n in needs)
        {
            t.AppendLine("  - " + n);
        }

        return t.ToString();
    }

    public string ToHtml()
    {
        var h = new StringBuilder();
        var title = $"Forge report: {Pc}";
        h.Append("<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\">");
        h.Append("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">");
        h.Append($"<title>{E(title)}</title><style>{Css}</style></head><body>\n");
        h.Append($"<header><div class=\"brand\">BADCOOL FORGE</div><h1>Hand-over report</h1>");
        if (TestMode)
        {
            h.Append("<p class=\"test\">Test run: nothing was installed or changed. This shows what a real run would do.</p>");
        }

        h.Append("</header>\n<table class=\"facts\">");
        Fact(h, "PC", Pc);
        Fact(h, "Windows", Windows);
        Fact(h, "Account", Account);
        Fact(h, "Mode", Mode);
        Fact(h, "Run", $"{Stamp(Started)} to {Stamp(Finished)} ({Minutes()}){(Unattended ? ", unattended" : "")}");
        Fact(h, "Made with", "Badcool Forge Setup " + Version);
        h.Append("</table>\n");

        h.Append("<div class=\"counts\">");
        Count(h, TestMode ? Count(ItemState.WouldRun) : Count(ItemState.Done), TestMode ? "would run" : "done", "ok");
        Count(h, Count(ItemState.AlreadyThere), "already there", "ok");
        Count(h, Count(ItemState.Failed), "failed", "bad");
        Count(h, Count(ItemState.Skipped) + Count(ItemState.Waiting) + Count(ItemState.Running), "skipped or not reached", "warn");
        h.Append("</div>\n");

        var needs = NeedsAPerson();
        h.Append("<h2>Still needs a person</h2>");
        if (needs.Count == 0)
        {
            h.Append("<p class=\"ok\">Nothing. Every item finished.</p>");
        }
        else
        {
            h.Append("<ul class=\"needs\">");
            foreach (var n in needs)
            {
                h.Append($"<li>{E(n)}</li>");
            }

            h.Append("</ul>");
        }

        h.Append("\n<h2>Everything that ran</h2><table class=\"items\"><tr><th>Result</th><th>What</th><th>Item</th><th>Detail</th></tr>");
        foreach (var l in Lines)
        {
            var css = l.State switch
            {
                ItemState.Done or ItemState.AlreadyThere or ItemState.WouldRun => "ok",
                ItemState.Failed => "bad",
                _ => "warn",
            };
            h.Append($"<tr><td class=\"{css}\">{E(StateLabel(l.State))}</td><td>{E(KindLabel(l.Kind))}</td><td>{E(l.Title)}</td><td>{E(l.Detail)}</td></tr>");
        }

        h.Append("</table>\n<footer>Checked by: ______________________ &nbsp; Date: ____________ &nbsp; Signature: ______________________</footer>");
        h.Append("\n</body></html>\n");
        return h.ToString();
    }

    private string Minutes()
    {
        var t = Finished - Started;
        return t.TotalMinutes >= 1 ? $"{(int)t.TotalMinutes} min {t.Seconds} s" : $"{Math.Max(0, t.Seconds)} s";
    }

    private static string Stamp(DateTimeOffset t) => t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static void Fact(StringBuilder h, string name, string value) => h.Append($"<tr><th>{E(name)}</th><td>{E(value)}</td></tr>");

    private static void Count(StringBuilder h, int n, string label, string css) =>
        h.Append($"<div class=\"count {css}\"><b>{n}</b><span>{E(label)}</span></div>");

    private static string E(string s) => WebUtility.HtmlEncode(s);

    /// <summary>A PC name made safe for a file name.</summary>
    private static string Safe(string s)
    {
        var bad = Path.GetInvalidFileNameChars().Concat(['\\', '/', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var clean = new string(s.Select(c => bad.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim();
        return clean.Length == 0 ? "PC" : clean;
    }

    private const string Css =
        "body{font-family:'Segoe UI',Arial,sans-serif;color:#1d1b19;margin:32px auto;max-width:900px;padding:0 24px}" +
        ".brand{color:#c2571a;font-size:11px;font-weight:700;letter-spacing:.18em}" +
        "h1{margin:4px 0 12px;font-size:28px}h2{font-size:17px;margin:28px 0 8px;border-bottom:2px solid #e8a15b;padding-bottom:4px}" +
        ".test{background:#fff4e0;border:1px solid #e8a15b;padding:8px 12px;border-radius:6px}" +
        "table{border-collapse:collapse;width:100%}th,td{text-align:left;padding:5px 8px;vertical-align:top;font-size:13px}" +
        ".facts th{width:120px;color:#6b6560;font-weight:600}.items th{background:#f3efea;font-size:12px}.items tr{border-bottom:1px solid #eee}" +
        ".counts{display:flex;gap:12px;margin:18px 0}.count{flex:1;border:1px solid #ddd;border-radius:8px;padding:10px 12px}" +
        ".count b{display:block;font-size:24px}.count span{font-size:12px;color:#6b6560}" +
        ".ok{color:#1f7a3a}.bad{color:#b3261e;font-weight:600}.warn{color:#9a6400}" +
        ".needs li{margin:4px 0;font-size:14px}footer{margin-top:40px;font-size:13px;color:#6b6560}" +
        "@media print{body{margin:0}}";
}
