namespace Steerium;

/// <summary>
/// Persists what <see cref="Ui.Log"/> already shows on screen, plus periodic
/// connectivity snapshots, to a file that survives after the session closes - so
/// something noticed while driving can be looked at afterwards instead of needing
/// to be caught live, or described from memory.
///
/// Deliberately plain text, one line per event, not structured logging: the
/// audience is a person reading it top to bottom, or pasting a stretch of it
/// somewhere to ask for help with it - not a log aggregator.
///
/// One file per calendar day, in the same place config.json and profiles.json
/// already live, so it is somewhere a person already knows to look. Old files
/// prune themselves on startup rather than growing forever - nobody is going
/// back further than a couple of weeks to explain something that just happened.
/// </summary>
public static class DiagnosticLog
{
    private const int KeepDays = 14;

    private static readonly object Gate = new();
    private static string? _path;

    /// <summary>Null until <see cref="Start"/> has run, and stays null if the
    /// directory could not be created or written - a missing diagnostic log must
    /// never be the reason the app itself fails to start.</summary>
    public static string? CurrentPath => _path;

    public static void Start()
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Steerium", "logs");
            Directory.CreateDirectory(directory);
            PruneOldFiles(directory);

            _path = Path.Combine(directory, $"steerium-{DateTime.Now:yyyy-MM-dd}.log");
            Event($"--- session started (Steerium {Version()}) ---");
        }
        catch
        {
            _path = null;
        }
    }

    /// <summary>A one-off, timestamped line - a connect, a disconnect, an error, a
    /// config change. Almost everything reaches this indirectly through
    /// <see cref="Ui.Log"/> rather than calling it directly.</summary>
    public static void Event(string message) => Write(message);

    /// <summary>
    /// A compact, single-line connectivity snapshot, meant to be written every few
    /// seconds while a session is live rather than per sample - so a glitch can be
    /// correlated against sample rate, drift bias and signal state at the moment it
    /// happened, without the log itself becoming the flood it exists to diagnose.
    /// </summary>
    public static void Snapshot(string endpoint, double hz, double driftBias, double wheelDegrees, bool signalLost)
    {
        Write($"tick   endpoint=\"{endpoint}\"  hz={hz,5:0.0}  bias={driftBias,7:+0.00;-0.00;0.00}  " +
              $"wheel={wheelDegrees,7:+0.0;-0.0;0.0}  signalLost={signalLost}");
    }

    private static void Write(string message)
    {
        var path = _path;
        if (path is null) return;

        try
        {
            lock (Gate)
            {
                File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff}  {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // A disk hiccup here must never take the receiver down with it.
        }
    }

    private static void PruneOldFiles(string directory)
    {
        try
        {
            var cutoff = DateTime.Now.AddDays(-KeepDays);
            foreach (var file in Directory.GetFiles(directory, "steerium-*.log"))
            {
                if (File.GetLastWriteTime(file) < cutoff) File.Delete(file);
            }
        }
        catch
        {
            // Not worth failing startup over a cleanup step.
        }
    }

    private static string Version() => typeof(DiagnosticLog).Assembly.GetName().Version?.ToString() ?? "?";
}
