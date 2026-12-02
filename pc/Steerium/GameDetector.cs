namespace Steerium;

/// <summary>A game Steerium recognises, and the process names it runs as.</summary>
/// <param name="ProfileName">Name of the built-in game profile to apply for it.</param>
/// <param name="ProcessNames">Executable names without ".exe", compared case-insensitively.</param>
public sealed record KnownGame(string ProfileName, string[] ProcessNames);

/// <summary>
/// Decides which built-in profile (if any) a set of running processes calls for.
///
/// Kept apart from the window and from the process list itself: it takes plain
/// names in and returns a name out, so the matching rules - the only part that can
/// be wrong in an interesting way - are covered by ordinary unit tests instead of
/// needing a game installed.
///
/// Process names are the executables the Steam and Microsoft Store builds are
/// documented to run as. A repack or a renamed executable simply will not match,
/// which is the safe failure: nothing is applied, and the profile can still be run
/// by hand from the Game Profiles page.
/// </summary>
public static class GameDetector
{
    public static readonly KnownGame[] Known =
    [
        new("Forza Horizon", ["ForzaHorizon5", "ForzaHorizon4", "ForzaHorizon3"]),
        new("Forza Motorsport", ["forza_motorsport", "ForzaMotorsport"]),
        new("Euro Truck Simulator 2", ["eurotrucks2", "amtrucks"]),
        new("Assetto Corsa", ["acs", "AC2-Win64-Shipping"]),
        new("Grand Theft Auto V", ["GTA5", "GTAV", "PlayGTAV"]),
    ];

    /// <summary>
    /// The first known game found among <paramref name="runningProcessNames"/>, in
    /// the order of <see cref="Known"/> - or null when none is running.
    /// </summary>
    public static KnownGame? Match(IEnumerable<string> runningProcessNames)
    {
        var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in runningProcessNames)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var name = raw.Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
            running.Add(name);
        }

        if (running.Count == 0) return null;

        foreach (var game in Known)
        {
            if (game.ProcessNames.Any(running.Contains)) return game;
        }

        return null;
    }
}
