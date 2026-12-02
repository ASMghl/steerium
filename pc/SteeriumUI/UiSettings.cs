using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SteeriumUI;

public enum AppTheme { Dark, Light, System }

/// <summary>What pressing the window's X does.</summary>
public enum CloseAction { Tray, Minimize, Exit }

/// <summary>
/// How the receiver reaches the phone. USB (adb) is the default: it needs no
/// network and is what the cable is there for. Wi-Fi connects straight to the
/// phone's address instead - no cable, but only as good as the network between
/// the two devices, so it stays opt-in rather than something auto-detected.
/// </summary>
public enum ConnectionMode { Usb, WiFi }

/// <summary>
/// Preferences that belong to the window rather than to steering.
///
/// Kept in their own file next to config.json rather than added to
/// <see cref="Steerium.SteeringConfig"/>, because that file is the receiver's
/// contract - it is documented knob by knob in the README, read by the console
/// build, and edited by hand. Which theme a window was last in has no business
/// there, and would show up as noise in every diff of a user's tuning.
/// </summary>
public sealed class UiSettings
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public AppTheme Theme { get; set; } = AppTheme.Dark;
    public CloseAction OnClose { get; set; } = CloseAction.Tray;

    /// <summary>Start the receiver as soon as the window opens.</summary>
    public bool AutoStart { get; set; } = true;

    /// <summary>Show the splash screen. Off for anyone who finds it in the way.</summary>
    public bool ShowSplash { get; set; } = true;

    /// <summary>
    /// Turns the window's own animations off (page transitions, hover and press
    /// motion, the splash intro). Windows' "Show animations" setting is honoured
    /// regardless; this is for someone who wants them off for this app alone.
    /// </summary>
    public bool ReduceMotion { get; set; } = false;

    /// <summary>
    /// Apply a game's built-in profile automatically when its process is seen
    /// starting - see <see cref="Steerium.GameDetector"/>. Never reverts when the
    /// game closes: the mapping simply stays until something else changes it.
    /// </summary>
    public bool AutoApplyProfile { get; set; } = true;

    public ConnectionMode ConnectionMode { get; set; } = ConnectionMode.Usb;

    /// <summary>
    /// The phone's address for Wi-Fi mode, e.g. "192.168.1.23" - shown on the
    /// phone's own screen while it waits to connect. Ignored in USB mode.
    /// </summary>
    public string WifiHost { get; set; } = "";

    [JsonIgnore]
    public string? Path { get; private set; }

    public static UiSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(path), Json);
                if (loaded is not null)
                {
                    loaded.Path = path;
                    return loaded;
                }
            }
        }
        catch
        {
            // A corrupt or unreadable preferences file must never stop the app
            // opening - it holds nothing that cannot be re-chosen in a second.
        }

        return new UiSettings { Path = path };
    }

    public void Save()
    {
        if (Path is null) return;
        try { File.WriteAllText(Path, JsonSerializer.Serialize(this, Json)); }
        catch { /* read-only install dir, roaming profile issues - not worth a dialog */ }
    }
}
