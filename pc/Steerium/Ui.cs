namespace Steerium;

/// <summary>Keeps one rewritable status line at the bottom while log messages scroll above it.</summary>
public static class Ui
{
    private const int MaxWidth = 118;

    private static int _statusLength;

    /// <summary>
    /// Mirrors every log line somewhere else as well as the console - the WPF
    /// window's activity list, in practice. <see cref="Log"/> also always writes
    /// to <see cref="DiagnosticLog"/> regardless of whether a sink is attached, so
    /// that history survives after the window closes.
    ///
    /// A sink rather than replacing the console writes outright, because the two
    /// are not alternatives: the GUI still starts the receiver as an in-process
    /// loop that may be attached to a console (running the exe from a terminal to
    /// see startup errors is a real workflow). Set it to null to detach.
    ///
    /// Called from the receiver thread, so an implementation has to marshal to its
    /// own thread before touching UI objects.
    /// </summary>
    public static Action<string>? Sink;

    /// <summary>
    /// Suppresses console writes for a host that has no console - a WPF process,
    /// where Console.Write is harmless but pointless, and the status line's
    /// carriage-return trickery is meaningless.
    /// </summary>
    public static bool ConsoleQuiet;

    public static void Log(string message)
    {
        Sink?.Invoke(message);
        DiagnosticLog.Event(message);

        if (ConsoleQuiet) return;
        ClearStatus();
        Console.WriteLine(message);
    }

    public static void Status(string message)
    {
        if (ConsoleQuiet) return;

        var line = message.Length > MaxWidth ? message[..MaxWidth] : message;
        Console.Write('\r');
        Console.Write(line.PadRight(_statusLength));
        _statusLength = line.Length;
    }

    public static void ClearStatus()
    {
        if (ConsoleQuiet || _statusLength == 0) return;
        Console.Write('\r');
        Console.Write(new string(' ', _statusLength));
        Console.Write('\r');
        _statusLength = 0;
    }

    public static string Degrees(double value) => value.ToString("+0.0;-0.0;0.0").PadLeft(6);

    public static string Unit(double value) => value.ToString("+0.000;-0.000;0.000").PadLeft(6);

    /// <summary>A five-cell bar for a 0..1 value, so pedal travel is readable at a glance.</summary>
    public static string Bar(double value)
    {
        const int cells = 5;
        var filled = (int)Math.Round(Math.Clamp(value, 0.0, 1.0) * cells);
        return new string('#', filled) + new string('.', cells - filled);
    }
}
