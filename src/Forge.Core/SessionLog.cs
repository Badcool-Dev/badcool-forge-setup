using System.Globalization;

namespace BadcoolForge.Setup.Core;

/// <summary>Writes each line to a log file on this PC and hands it to the window.</summary>
public sealed class SessionLog
{
    private readonly object gate = new();
    private readonly string? file;

    public SessionLog(string? logFolder)
    {
        if (logFolder is not null && LocalPath.IsSafe(logFolder, out _))
        {
            Directory.CreateDirectory(logFolder);
            file = Path.Combine(logFolder, $"session-{DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)}.log");
        }
    }

    public event Action<string>? Line;

    public string? FilePath => file;

    public void Write(string message)
    {
        var line = $"{DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}  {message}";
        lock (gate)
        {
            if (file is not null)
            {
                try
                {
                    File.AppendAllText(file, line + Environment.NewLine);
                }
                catch
                {
                    // Logging must never stop a setup.
                }
            }
        }

        Line?.Invoke(line);
    }
}
