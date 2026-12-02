using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace Steerium;

public sealed class PadUnavailableException(string message, Exception? inner = null)
    : Exception(message, inner);

public readonly record struct PadSnapshot(short Steering, byte Throttle, byte Brake, int Buttons)
{
    public static PadSnapshot Neutral => new(0, 0, 0, 0);
}

public sealed class VirtualPad : IPadOutput
{
    public const string DriverMissingMessage =
        """
        The ViGEmBus driver is not installed, so no virtual controller can be created.

          1. Download the installer from https://github.com/nefarius/ViGEmBus/releases
          2. Run it, approve the driver prompt, reboot if asked.
          3. Re-run this app.

        ViGEmBus is a kernel-mode driver, so this app will not try to install it for you.
        The project has been archived/unmaintained since late 2023 but still installs and
        works on current Windows 10 and 11.

        To test the rest of the pipeline without it, run with --no-pad.
        """;

    private readonly ViGEmClient _client;
    private readonly IXbox360Controller _pad;
    private readonly Xbox360Button _gearUp;
    private readonly Xbox360Button _gearDown;
    private readonly Xbox360Button _horn;
    private readonly Xbox360Button _handbrake;

    /// <summary>
    /// Every Xbox button we drive, paired with the semantic bits that press it.
    ///
    /// Built once, merged by button, because the remappable controls can land on a
    /// button the deck already drives directly - horn defaults to LeftThumb, which
    /// the LS button also uses, and handbrake defaults to A alongside the A button.
    /// Setting each source in turn would let the later call cancel the earlier one,
    /// so a plain LS press would be swallowed whenever the horn was not also down.
    /// Merging first means both sources OR together, which is what a shared binding
    /// should do.
    /// </summary>
    private readonly (Xbox360Button Button, int Mask)[] _buttonMap;

    public VirtualPad(
        string gearUpButton = "RightShoulder",
        string gearDownButton = "LeftShoulder",
        string hornButton = "LeftThumb",
        string handbrakeButton = "A")
    {
        _gearUp = ResolveButton(gearUpButton, nameof(gearUpButton));
        _gearDown = ResolveButton(gearDownButton, nameof(gearDownButton));
        _horn = ResolveButton(hornButton, nameof(hornButton));
        _handbrake = ResolveButton(handbrakeButton, nameof(handbrakeButton));

        _buttonMap = BuildButtonMap(_gearUp, _gearDown, _horn, _handbrake);

        try
        {
            _client = new ViGEmClient();
        }
        catch (VigemBusNotFoundException ex)
        {
            throw new PadUnavailableException(DriverMissingMessage, ex);
        }
        catch (DllNotFoundException ex)
        {
            throw new PadUnavailableException(
                "ViGEmClient.dll could not be loaded. Make sure you are running the x64 build " +
                "and that the NuGet package's native DLL sits next to Steerium.exe.", ex);
        }

        _pad = _client.CreateXbox360Controller();
        _pad.AutoSubmitReport = false;
        _pad.Connect();

        // The game drives these: Forza rumbles under high revs, wheelspin, kerbs
        // and cornering load. We hand them straight back to the phone's vibrator.
        _pad.FeedbackReceived += OnFeedback;

        Center();
    }

    private void OnFeedback(object sender, Xbox360FeedbackReceivedEventArgs e)
    {
        LargeMotor = e.LargeMotor;
        SmallMotor = e.SmallMotor;
    }

    /// <summary>Low-frequency rumble motor, 0-255. Written by the game.</summary>
    public byte LargeMotor { get; private set; }

    /// <summary>High-frequency rumble motor, 0-255. Written by the game.</summary>
    public byte SmallMotor { get; private set; }

    public bool SupportsRumble => true;

    public string Describe()
    {
        var index = UserIndex;
        return "Xbox 360 pad" + (index >= 0 ? $" (XInput player index {index})" : "");
    }

    public int UserIndex
    {
        get
        {
            try { return _pad.UserIndex; }
            catch { return -1; }
        }
    }

    public PadSnapshot SetState(double steering, double throttle, double brake, int buttons)
    {
        var x = (short)Math.Round(Math.Clamp(steering, -1.0, 1.0) * 32767.0);
        var rightTrigger = (byte)Math.Round(Math.Clamp(throttle, 0.0, 1.0) * 255.0);
        var leftTrigger = (byte)Math.Round(Math.Clamp(brake, 0.0, 1.0) * 255.0);

        _pad.SetAxisValue(Xbox360Axis.LeftThumbX, x);
        _pad.SetSliderValue(Xbox360Slider.RightTrigger, rightTrigger);
        _pad.SetSliderValue(Xbox360Slider.LeftTrigger, leftTrigger);

        // One pass over the merged map, so the gear paddles, horn and handbrake -
        // all of which are remappable and may share a button with the deck - combine
        // instead of overwriting each other. See _buttonMap.
        foreach (var (button, mask) in _buttonMap)
        {
            _pad.SetButtonState(button, (buttons & mask) != 0);
        }

        _pad.SubmitReport();

        return new PadSnapshot(x, rightTrigger, leftTrigger, buttons);
    }

    public void Center() => SetState(0, 0, 0, 0);

    /// <summary>
    /// Merges the fixed deck bindings with the four remappable ones, OR-ing the
    /// semantic masks wherever two of them resolve to the same Xbox button.
    /// </summary>
    internal static (Xbox360Button Button, int Mask)[] BuildButtonMap(
        Xbox360Button gearUp, Xbox360Button gearDown, Xbox360Button horn, Xbox360Button handbrake)
    {
        var map = new List<(Xbox360Button Button, int Mask)>
        {
            (Xbox360Button.A, PadButtons.A),
            (Xbox360Button.B, PadButtons.B),
            (Xbox360Button.X, PadButtons.X),
            (Xbox360Button.Y, PadButtons.Y),
            (Xbox360Button.Up, PadButtons.DpadUp),
            (Xbox360Button.Down, PadButtons.DpadDown),
            (Xbox360Button.Left, PadButtons.DpadLeft),
            (Xbox360Button.Right, PadButtons.DpadRight),
            (Xbox360Button.Start, PadButtons.Start),
            (Xbox360Button.Back, PadButtons.Back),
            (Xbox360Button.LeftThumb, PadButtons.LeftThumb),
            (Xbox360Button.RightThumb, PadButtons.RightThumb)
        };

        void Merge(Xbox360Button button, int mask)
        {
            for (var i = 0; i < map.Count; i++)
            {
                if (!ReferenceEquals(map[i].Button, button)) continue;
                map[i] = (button, map[i].Mask | mask);
                return;
            }
            map.Add((button, mask));
        }

        Merge(gearUp, PadButtons.GearUp);
        Merge(gearDown, PadButtons.GearDown);
        Merge(horn, PadButtons.Horn);
        Merge(handbrake, PadButtons.Handbrake);

        return map.ToArray();
    }

    internal static Xbox360Button ResolveButton(string name, string field)
    {
        var key = (name ?? "").Trim().ToLowerInvariant();
        return key switch
        {
            "a" => Xbox360Button.A,
            "b" => Xbox360Button.B,
            "x" => Xbox360Button.X,
            "y" => Xbox360Button.Y,
            "leftshoulder" or "lb" => Xbox360Button.LeftShoulder,
            "rightshoulder" or "rb" => Xbox360Button.RightShoulder,
            "leftthumb" or "ls" => Xbox360Button.LeftThumb,
            "rightthumb" or "rs" => Xbox360Button.RightThumb,
            "up" or "dpadup" => Xbox360Button.Up,
            "down" or "dpaddown" => Xbox360Button.Down,
            "left" or "dpadleft" => Xbox360Button.Left,
            "right" or "dpadright" => Xbox360Button.Right,
            "start" => Xbox360Button.Start,
            "back" => Xbox360Button.Back,
            _ => throw new PadUnavailableException(
                $"'{name}' is not a usable value for {field}. Pick one of: A, B, X, Y, " +
                "LeftShoulder, RightShoulder, LeftThumb, RightThumb, Up, Down, Left, Right, Start, Back.")
        };
    }

    public void Dispose()
    {
        try
        {
            _pad.FeedbackReceived -= OnFeedback;
            Center();
            _pad.Disconnect();
        }
        catch
        {
            // Nothing useful to do if the bus already went away.
        }

        _client.Dispose();
    }
}
