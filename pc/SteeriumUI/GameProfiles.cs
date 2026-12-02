namespace SteeriumUI;

/// <summary>
/// A starting point for the four button-mapping fields, not a verified binding.
///
/// <see cref="VirtualPad.ResolveButton"/> only accepts the fixed Xbox-button
/// vocabulary (A, B, X, Y, LeftShoulder, RightShoulder, LeftThumb, RightThumb, Up,
/// Down, Left, Right, Start, Back) - these presets pick from that same set,
/// matching each game's usual gamepad convention as documented by the game or
/// widely reported by players. They are not read from the games themselves (none
/// are installed here to check against), and a title can change its default
/// scheme between updates - confirm against the game's own control settings
/// after applying, the same way you would after rebinding by hand.
/// </summary>
public sealed record GameProfile(
    string Name, string GearUpButton, string GearDownButton, string HornButton, string HandbrakeButton, string Note)
{
    public static readonly GameProfile[] All =
    [
        new("Assetto Corsa",
            GearUpButton: "RightShoulder", GearDownButton: "LeftShoulder",
            HornButton: "LeftThumb", HandbrakeButton: "A",
            Note: "AC has no horn action in the base sim, so this button does nothing in game - " +
                  "left mapped rather than blank so the phone's control still has a target."),

        new("Euro Truck Simulator 2",
            GearUpButton: "RightShoulder", GearDownButton: "LeftShoulder",
            HornButton: "LeftThumb", HandbrakeButton: "Y",
            Note: "Shift paddles and horn match ETS2's stock gamepad scheme. Handbrake varies more " +
                  "by profile than the others here - check Options > Controls if it does not fire."),

        new("Forza Horizon",
            GearUpButton: "RightShoulder", GearDownButton: "LeftShoulder",
            HornButton: "LeftThumb", HandbrakeButton: "A",
            Note: "Matches Forza's own default pad layout, which is also this app's shipped default."),

        new("Forza Motorsport",
            GearUpButton: "RightShoulder", GearDownButton: "LeftShoulder",
            HornButton: "LeftThumb", HandbrakeButton: "A",
            Note: "Turn 10's current Motorsport mirrors Horizon's control scheme."),

        new("Grand Theft Auto V",
            GearUpButton: "RightShoulder", GearDownButton: "LeftShoulder",
            HornButton: "LeftThumb", HandbrakeButton: "A",
            Note: "GTA V drives on an automatic transmission by default - RB/LB control the radio " +
                  "instead of shifting until you turn Manual Transmission on in Settings > Controls. " +
                  "The horn on LeftThumb (L3) is the one binding here you can trust without checking.")
    ];
}
