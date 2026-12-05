using System.Globalization;
using System.Text;

namespace BadcoolForge.Setup.Core;

/// <summary>
/// "Copy as winget script" (roadmap step 6): the picked apps as a PowerShell script for IT people who'd
/// rather run a script (winstall-style). IDs are validated, so nothing but an ID can land between the quotes.
/// Windows settings stay in Forge, where they have exact undo.
/// </summary>
public static class Scripts
{
    public static string ToPowerShell(IEnumerable<AppEntry> apps, IEnumerable<TweakEntry> settings, string madeWith, DateTimeOffset when)
    {
        var list = apps.ToList();
        var sb = new StringBuilder();
        sb.AppendLine("# Badcool Forge Setup: winget script");
        sb.AppendLine($"# Made with {madeWith} on {when.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}. Run it in PowerShell as administrator.");
        sb.AppendLine("$apps = @(");
        foreach (var a in list)
        {
            if (a.IsStore ? !Ids.IsStoreId(a.Winget) : !Ids.IsWingetId(a.Winget))
            {
                throw new ArgumentException($"'{a.Winget}' isn't a valid ID.");
            }

            var verb = a.IsUpdate ? "upgrade" : "install";
            sb.AppendLine($"    @{{ Verb = '{verb}'; Id = '{a.Winget}'; Source = '{a.SourceName}' }}  # {a.Name.Replace('\n', ' ')}");
        }

        sb.AppendLine(")");
        sb.AppendLine("foreach ($a in $apps) {");
        sb.AppendLine("    winget $a.Verb --id $a.Id --exact --source $a.Source --silent --accept-package-agreements --accept-source-agreements --disable-interactivity");
        sb.AppendLine("    if ($LASTEXITCODE -ne 0) { Write-Warning \"$($a.Id): winget returned $LASTEXITCODE\" }");
        sb.AppendLine("}");
        var s = settings.ToList();
        if (s.Count > 0)
        {
            sb.AppendLine("# Windows settings picked in Forge (apply them with Forge Setup, which keeps an exact undo):");
            foreach (var t in s)
            {
                sb.AppendLine($"#   {t.Name}");
            }
        }

        return sb.ToString();
    }
}
