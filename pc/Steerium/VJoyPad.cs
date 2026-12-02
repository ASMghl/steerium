using System.Runtime.InteropServices;

namespace Steerium;

/// <summary>
/// Virtual DirectInput device driven through vJoy.
///
/// The point of this backend is that a game may classify a DirectInput device as a
/// wheel rather than a gamepad, and wheels skip the assists that make a pad feel
/// wrong: no soft-centre curve, no speed-sensitive lock reduction. Where the ViGEm
/// path needs <see cref="SpeedCompensation"/> to undo those after the fact, here
/// they are never applied.
///
/// Axes are also 16-bit rather than the 8-bit triggers XInput gives us, which is
/// 128x finer pedal resolution.
///
/// What it does not do is rumble. A DirectInput device receives force-feedback
/// effects rather than motor values, which is a different API this does not
/// implement, so <see cref="SupportsRumble"/> is false.
/// </summary>
public sealed class VJoyPad : IPadOutput
{
    // vJoy device status codes.
    private const int StatusOwn = 0;
    private const int StatusFree = 1;
    private const int StatusBusy = 2;
    private const int StatusMissing = 3;

    private readonly uint _device;
    private readonly uint _steeringAxis;
    private readonly uint _throttleAxis;
    private readonly uint _brakeAxis;

    private readonly int _axisMin;
    private readonly int _axisMax;
    private readonly int _buttonCount;
    private readonly string _description;

    private bool _acquired;

    /// <summary>
    /// vJoy buttons are numbered from 1, so this order defines the mapping the game
    /// will see. Documented in the README because you have to bind them by number.
    /// </summary>
    private static readonly int[] ButtonOrder =
    [
        PadButtons.A, PadButtons.B, PadButtons.X, PadButtons.Y,
        PadButtons.GearUp, PadButtons.GearDown, PadButtons.Horn, PadButtons.Handbrake,
        PadButtons.Start, PadButtons.Back,
        PadButtons.LeftThumb, PadButtons.RightThumb,
        PadButtons.DpadUp, PadButtons.DpadDown, PadButtons.DpadLeft, PadButtons.DpadRight
    ];

    static VJoyPad()
    {
        // vJoy puts vJoyInterface.dll in its own install directory rather than
        // anywhere on the default search path, so point the loader at it.
        NativeLibrary.SetDllImportResolver(typeof(VJoyPad).Assembly, (name, assembly, path) =>
        {
            if (!name.Equals("vJoyInterface.dll", StringComparison.OrdinalIgnoreCase))
                return IntPtr.Zero;

            foreach (var candidate in CandidatePaths())
            {
                if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
                    return handle;
            }

            return IntPtr.Zero;
        });
    }

    private static IEnumerable<string> CandidatePaths()
    {
        var exeDir = AppContext.BaseDirectory;
        yield return Path.Combine(exeDir, "vJoyInterface.dll");

        foreach (var root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                 })
        {
            if (string.IsNullOrEmpty(root)) continue;
            yield return Path.Combine(root, "vJoy", "x64", "vJoyInterface.dll");
            yield return Path.Combine(root, "vJoy", "x86", "vJoyInterface.dll");
        }
    }

    public VJoyPad(SteeringConfig config)
    {
        _device = (uint)Math.Clamp(config.VJoyDevice, 1, 16);
        _steeringAxis = ResolveAxis(config.VJoySteeringAxis, nameof(config.VJoySteeringAxis));
        _throttleAxis = ResolveAxis(config.VJoyThrottleAxis, nameof(config.VJoyThrottleAxis));
        _brakeAxis = ResolveAxis(config.VJoyBrakeAxis, nameof(config.VJoyBrakeAxis));

        bool enabled;
        try
        {
            enabled = vJoyEnabled();
        }
        catch (DllNotFoundException ex)
        {
            throw new PadUnavailableException(
                """
                vJoyInterface.dll could not be found, so the vJoy backend cannot start.

                  1. Install vJoy from https://github.com/njz3/vJoy/releases
                  2. Open "Configure vJoy" and enable at least one device with
                     X, Y and Z axes.
                  3. Re-run this app.

                Or set "output" back to "vigem" in config.json to use the virtual
                Xbox pad instead.
                """, ex);
        }

        if (!enabled)
        {
            throw new PadUnavailableException(DiagnoseDisabledDriver());
        }

        var status = GetVJDStatus(_device);
        switch (status)
        {
            case StatusMissing:
                throw new PadUnavailableException(
                    $"vJoy device {_device} does not exist. Open \"Configure vJoy\" and add it, " +
                    $"or point \"vjoyDevice\" at one that does.");
            case StatusBusy:
                throw new PadUnavailableException(
                    $"vJoy device {_device} is already owned by another application.");
        }

        foreach (var (axis, label) in new[]
                 {
                     (_steeringAxis, "steering"), (_throttleAxis, "throttle"), (_brakeAxis, "brake")
                 })
        {
            if (!GetVJDAxisExist(_device, axis))
            {
                throw new PadUnavailableException(
                    $"vJoy device {_device} has no {AxisName(axis)} axis, which is mapped to " +
                    $"{label}. Enable it in \"Configure vJoy\" or remap it in config.json.");
            }
        }

        if (status != StatusOwn && !AcquireVJD(_device))
        {
            throw new PadUnavailableException($"could not acquire vJoy device {_device}.");
        }

        _acquired = true;
        ResetVJD(_device);

        // Fall back to vJoy's stock range if the driver will not tell us.
        var min = 0;
        var max = 32767;
        if (!GetVJDAxisMin(_device, _steeringAxis, ref min)) min = 0;
        if (!GetVJDAxisMax(_device, _steeringAxis, ref max)) max = 32767;
        if (max <= min) { min = 0; max = 32767; }

        _axisMin = min;
        _axisMax = max;
        _buttonCount = GetVJDButtonNumber(_device);

        var version = GetvJoyVersion();
        _description =
            $"vJoy device {_device} (driver 0x{version:X})   axes {AxisName(_steeringAxis)}/" +
            $"{AxisName(_throttleAxis)}/{AxisName(_brakeAxis)}   range {_axisMin}..{_axisMax}   " +
            $"{_buttonCount} buttons";

        Center();
    }

    public string Describe() => _description;

    /// <summary>
    /// Registry key DirectInput reads to decide a device is force-feedback capable.
    /// Games classify an FFB device as a wheel rather than a gamepad, so without
    /// this the game shows no wheel options and the whole point is lost.
    /// vJoy's own AddvJoyFFB.reg writes it; a bare vJoy install does not.
    /// </summary>
    private const string ForceFeedbackKey =
        @"HKEY_CURRENT_USER\System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_1234&PID_BEAD\OEMForceFeedback";

    public static bool IsForceFeedbackRegistered()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_1234&PID_BEAD\OEMForceFeedback");
            return key is not null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Advice for when the registration is missing, which is the usual cause of "no wheel tab".</summary>
    public static string ForceFeedbackAdvice =>
        """
        The vJoy device is NOT registered as force-feedback capable, so the game will
        very likely treat it as a plain gamepad and show no wheel settings.

        Fix it by running, from the install folder:
            Redist\AddvJoyFFB.reg
        or re-run Steerium-Setup.exe with the vJoy option checked.

        A restart is often needed afterwards - DirectInput caches device capabilities.
        """;

    public byte LargeMotor => 0;
    public byte SmallMotor => 0;
    public bool SupportsRumble => false;

    public PadSnapshot SetState(double steering, double throttle, double brake, int buttons)
    {
        // Steering is bipolar and sits mid-range; the pedals run from the floor up.
        var steer = Bipolar(steering);
        var thr = Unipolar(throttle);
        var brk = Unipolar(brake);

        SetAxis(steer, _device, _steeringAxis);
        SetAxis(thr, _device, _throttleAxis);
        SetAxis(brk, _device, _brakeAxis);

        for (var i = 0; i < ButtonOrder.Length && i < _buttonCount; i++)
        {
            SetBtn((buttons & ButtonOrder[i]) != 0, _device, (byte)(i + 1));
        }

        // Reported in the same shape as the ViGEm path so the console readout and
        // the tests do not need to care which backend is live.
        return new PadSnapshot(
            (short)Math.Round(Math.Clamp(steering, -1.0, 1.0) * 32767.0),
            (byte)Math.Round(Math.Clamp(throttle, 0.0, 1.0) * 255.0),
            (byte)Math.Round(Math.Clamp(brake, 0.0, 1.0) * 255.0),
            buttons);
    }

    public void Center() => SetState(0, 0, 0, 0);

    private int Bipolar(double value)
    {
        var unit = (Math.Clamp(value, -1.0, 1.0) + 1.0) / 2.0;
        return Scale(unit);
    }

    private int Unipolar(double value) => Scale(Math.Clamp(value, 0.0, 1.0));

    private int Scale(double unit) =>
        (int)Math.Round(_axisMin + unit * (_axisMax - _axisMin));

    // ------------------------------------------------------------- axis names ----
    /// <summary>
    /// vJoy reporting "not enabled" almost always means the kernel driver failed to
    /// load, and on a modern PC the single most common reason is Memory Integrity
    /// (HVCI) - a Core Isolation feature that enforces stricter kernel driver
    /// signing than plain Authenticode, which vJoy's community-signed driver does
    /// not meet. Windows will refuse to load it even fully elevated, with no error
    /// visible anywhere except the System event log (Kernel-PnP, event 219, status
    /// 0xC000009A). Detecting this and saying so outright saves someone re-running
    /// "Configure vJoy" repeatedly against a driver that can never load while it is on.
    /// </summary>
    private static string DiagnoseDisabledDriver()
    {
        if (IsMemoryIntegrityEnabled())
        {
            return """
                The vJoy driver could not load. This machine has Memory Integrity
                (Core Isolation) turned on, which is very likely why: it enforces
                stricter kernel driver signing than vJoy's driver satisfies, and
                Windows silently refuses to load it - elevation does not help.

                Confirm this is the cause: Event Viewer > Windows Logs > System,
                look for a Kernel-PnP warning (event 219) mentioning "vjoy" around
                the time you tried to start this. It will say the driver failed to
                load with status 0xC000009A.

                Two ways forward:

                  1. Turn off Memory Integrity - Windows Security > Device security
                     > Core isolation - and restart. This is a real security
                     trade-off (it is a legitimate protection against kernel-level
                     exploits), so weigh that before doing it. It is also a
                     system-wide setting, not specific to Steerium.

                  2. Skip the wheel backend and set "output" back to "vigem" in
                     config.json. The Xbox-controller backend needs no kernel
                     driver beyond ViGEmBus and is unaffected by this.
                """;
        }

        return
            "The vJoy driver is installed but not enabled, and Memory Integrity is not " +
            "the cause here. Open \"Configure vJoy\", enable a device, and try again. If " +
            "that does not help, check Event Viewer > Windows Logs > System for a " +
            "Kernel-PnP warning (event 219) mentioning \"vjoy\" - it will name the real reason.";
    }

    /// <summary>True if Hypervisor-enforced Code Integrity (Memory Integrity) is running.</summary>
    internal static bool IsMemoryIntegrityEnabled()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity");
            return key?.GetValue("Enabled") is int enabled && enabled != 0;
        }
        catch
        {
            return false;
        }
    }

    internal static uint ResolveAxis(string name, string field) =>
        (name ?? "").Trim().ToUpperInvariant() switch
        {
            "X" => 0x30,
            "Y" => 0x31,
            "Z" => 0x32,
            "RX" => 0x33,
            "RY" => 0x34,
            "RZ" => 0x35,
            "SL0" or "SLIDER0" or "SLIDER" => 0x36,
            "SL1" or "SLIDER1" or "DIAL" => 0x37,
            _ => throw new PadUnavailableException(
                $"'{name}' is not a usable value for {field}. Pick one of: " +
                "X, Y, Z, RX, RY, RZ, SL0, SL1.")
        };

    internal static string AxisName(uint usage) => usage switch
    {
        0x30 => "X",
        0x31 => "Y",
        0x32 => "Z",
        0x33 => "RX",
        0x34 => "RY",
        0x35 => "RZ",
        0x36 => "SL0",
        0x37 => "SL1",
        _ => $"0x{usage:X}"
    };

    public void Dispose()
    {
        if (!_acquired) return;

        try
        {
            Center();
            RelinquishVJD(_device);
        }
        catch
        {
            // Driver already gone; nothing useful to do.
        }

        _acquired = false;
    }

    // ---------------------------------------------------------------- interop ----
    // Win32 LONG is 32-bit, so these use int rather than long.
    [DllImport("vJoyInterface.dll")] private static extern bool vJoyEnabled();
    [DllImport("vJoyInterface.dll")] private static extern short GetvJoyVersion();
    [DllImport("vJoyInterface.dll")] private static extern int GetVJDStatus(uint rID);
    [DllImport("vJoyInterface.dll")] private static extern bool AcquireVJD(uint rID);
    [DllImport("vJoyInterface.dll")] private static extern void RelinquishVJD(uint rID);
    [DllImport("vJoyInterface.dll")] private static extern bool ResetVJD(uint rID);
    [DllImport("vJoyInterface.dll")] private static extern bool SetAxis(int value, uint rID, uint axis);
    [DllImport("vJoyInterface.dll")] private static extern bool SetBtn(bool value, uint rID, byte nBtn);
    [DllImport("vJoyInterface.dll")] private static extern bool GetVJDAxisExist(uint rID, uint axis);
    [DllImport("vJoyInterface.dll")] private static extern bool GetVJDAxisMin(uint rID, uint axis, ref int min);
    [DllImport("vJoyInterface.dll")] private static extern bool GetVJDAxisMax(uint rID, uint axis, ref int max);
    [DllImport("vJoyInterface.dll")] private static extern int GetVJDButtonNumber(uint rID);
}
