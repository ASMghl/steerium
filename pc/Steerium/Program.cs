using System.Diagnostics;

namespace Steerium;

internal sealed class RunState
{
    public volatile bool Running = true;
}

internal static class Program
{
    private static int Main(string[] args)
    {
        Options options;
        try
        {
            options = Options.Parse(args);
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            PauseIfInteractive();
            return 1;
        }

        if (options.Help)
        {
            PrintHelp();
            return 0;
        }

        var state = new RunState();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            state.Running = false;
        };

        return Run(options, state, new EngineState());
    }

    /// <summary>
    /// The whole receiver, from config to teardown, with the console-only parts
    /// (argument parsing, Ctrl+C, "press any key") left to the caller.
    ///
    /// Split out so the WPF window can run exactly the same loop in-process rather
    /// than shelling out to the exe and scraping its output, or worse, growing a
    /// second copy of the loop that drifts from this one.
    /// </summary>
    internal static int Run(Options options, RunState state, EngineState engine)
    {
        DiagnosticLog.Start();

        var configPath = Path.IsPathRooted(options.ConfigPath)
            ? options.ConfigPath
            : Path.Combine(AppContext.BaseDirectory, options.ConfigPath);

        SteeringConfig config;
        try
        {
            config = SteeringConfig.LoadOrCreate(configPath);
        }
        catch (Exception ex)
        {
            Ui.Log($"ERROR  could not read {configPath}: {ex.Message}");
            PauseIfInteractive();
            return 1;
        }

        var host = options.Host ?? "127.0.0.1";
        var port = options.Port ?? config.Port;
        var useAdb = options.Host is null && !options.NoAdb && config.AutoAdbForward;

        // Candidate local ports for the USB tunnel, fastest first. Filled in once
        // adb has set the forwards up.
        int[] usbPorts = [port];

        Ui.Log($"Steerium receiver    config {configPath}");

        if (useAdb)
        {
            var adb = new Adb(config.AdbPath);
            if (!adb.EnsureForward(port, config.PhonePort, out var adbError))
            {
                Ui.Log($"ERROR  {adbError}");
                Ui.Log("");
                Ui.Log("To test over Wi-Fi instead, start the phone app, note the address it shows,");
                Ui.Log("then run:  Steerium.exe --host <phone-ip> --no-pad --raw");
                PauseIfInteractive();
                return 2;
            }

            usbPorts = new[] { adb.AbstractPort, adb.TcpPort }.OfType<int>().ToArray();

            Ui.Log($"adb                    {adb.ExecutablePath}");
            if (adb.AbstractPort is int fast)
            {
                Ui.Log($"forward                localhost:{fast} -> {adb.DeviceSerial} " +
                       $"localabstract:{Adb.LocalSocketName}  (skips the phone's TCP stack)");
            }
            if (adb.TcpPort is int slow)
            {
                Ui.Log($"fallback               localhost:{slow} -> {adb.DeviceSerial} tcp:{config.PhonePort}");
            }
        }
        else
        {
            Ui.Log($"adb forward            skipped (direct connect to {host}:{port})");
        }

        IPadOutput? pad = null;
        var wantPad = !options.NoPad && !options.Probe && !options.Raw;
        var useVJoy = config.Output.Trim().Equals("vjoy", StringComparison.OrdinalIgnoreCase);

        if (wantPad)
        {
            try
            {
                pad = useVJoy
                    ? new VJoyPad(config)
                    : new VirtualPad(config.GearUpButton, config.GearDownButton, config.HornButton,
                                     config.HandbrakeButton);

                Ui.Log($"virtual controller     {pad.Describe()}");

                if (useVJoy)
                {
                    if (VJoyPad.IsForceFeedbackRegistered())
                    {
                        Ui.Log("                       registered as force feedback - the game should " +
                               "offer wheel settings");
                    }
                    else
                    {
                        Ui.Log("");
                        Ui.Log(VJoyPad.ForceFeedbackAdvice);
                        Ui.Log("");
                    }

                    Ui.Log("                       every control starts UNASSIGNED - bind them in the " +
                           "game's wheel settings");
                    Ui.Log("                       by steering the phone when it asks for an input");
                }
                else
                {
                    Ui.Log($"gears                  up {config.GearUpButton} / down {config.GearDownButton}" +
                           $"   horn {config.HornButton}   handbrake {config.HandbrakeButton}" +
                           $"   min hold {config.ButtonMinHoldMs} ms");
                }
            }
            catch (PadUnavailableException ex)
            {
                Ui.Log("");
                Ui.Log(ex.Message);
                PauseIfInteractive();
                return 3;
            }
            catch (Exception ex)
            {
                Ui.Log($"ERROR  virtual controller could not be created: {ex.Message}");
                PauseIfInteractive();
                return 3;
            }
        }
        else
        {
            Ui.Log("virtual controller     disabled");
        }

        var pipeline = new SteeringPipeline(config);

        engine.PadDescription = pad?.Describe() ?? "disabled";
        engine.Endpoint = $"{host}:{port}";

        ForzaTelemetry? telemetry = null;
        if (config.TelemetryEnabled && config.SpeedCompensation > 0)
        {
            try
            {
                telemetry = ForzaTelemetry.Listen(config.TelemetryPort);
                Ui.Log($"speed compensation     listening on UDP {config.TelemetryPort}   " +
                       $"strength {config.SpeedCompensation:0.0}   eases to {config.MaxSpeedGain:0.0}x " +
                       $"over {config.SpeedGainSmoothingMs:0} ms");
                Ui.Log($"                       turn on Data Out in Forza and point it at " +
                       $"127.0.0.1:{config.TelemetryPort}");

                if (config.HapticsFromTelemetry)
                {
                    Ui.Log($"haptics                from telemetry - engine {config.EngineHaptics:0.00} " +
                           $"above {config.EngineHapticsThreshold:P0} revs, slip {config.SlipHaptics:0.00}, " +
                           $"surface {config.SurfaceHaptics:0.00}");
                }
            }
            catch (Exception ex)
            {
                Ui.Log($"speed compensation     unavailable: {ex.Message}");
            }
        }
        else
        {
            Ui.Log("speed compensation     off");
        }

        var hotkey = GlobalHotkey.TryRegister(config.RecenterHotkey, () =>
        {
            pipeline.Recenter();
            Ui.Log($"recentered ({config.RecenterHotkey})");
        }, out var hotkeyError);

        Ui.Log(hotkey is not null
            ? $"recenter hotkey        {config.RecenterHotkey} (works while the game has focus)"
            : $"recenter hotkey        unavailable: {hotkeyError}");

        Ui.Log($"steering axis          {config.SteeringAxis}   range {config.RangeDegrees:0}deg   " +
               $"deadzone {config.DeadzoneDegrees:0.0}deg   ema {config.Smoothing:0.00}");
        Ui.Log($"pedals                 deadzone {config.PedalDeadzone:0.00}   " +
               $"curve thr {config.ThrottleCurve:0.0} / brk {config.BrakeCurve:0.0}   " +
               $"ema {config.PedalSmoothing:0.00}");
        Ui.Log("");
        PrintKeys();
        Ui.Log("");

        engine.Running = true;

        try
        {
            while (state.Running)
            {
                SensorLink link;
                try
                {
                    link = ConnectOverUsb(host, usbPorts);
                }
                catch (Exception ex)
                {
                    Ui.Status($"waiting for the phone app on {host}:{port} ... ({ex.Message})");
                    engine.ClearLive();
                    pad?.Center();
                    Idle(750, pipeline, config, configPath, state);
                    continue;
                }

                Ui.ClearStatus();
                Ui.Log($"stream connected       {link.Description}");
                engine.Endpoint = link.Description;
                pipeline.Reset();

                engine.Connected = true;
                engine.LastError = null;

                Session(link, pipeline, pad, config, options, configPath, state, telemetry, engine);

                link.Dispose();
                pad?.Center();
                engine.ClearLive();

                if (state.Running)
                {
                    Ui.ClearStatus();
                    Ui.Log("stream closed          reconnecting...");
                }
            }
        }
        finally
        {
            Ui.ClearStatus();
            hotkey?.Dispose();
            pad?.Dispose();
            telemetry?.Dispose();

            engine.ClearLive();
            engine.Running = false;
        }

        Ui.Log("stopped");
        return 0;
    }

    /// <summary>
    /// Holds the window open after a fatal startup error, so a double-clicked
    /// console app does not just flash and vanish before its own error message can
    /// be read - which looks identical to "will not run at all" from the outside.
    /// Skipped when input is redirected: tests and automation have nobody to wait
    /// for, and Console.ReadKey would either throw or hang forever there.
    /// </summary>
    private static void PauseIfInteractive()
    {
        // A WPF host has no console to read from and nobody watching it, so this
        // would either throw or hang the window's startup thread forever.
        if (Ui.ConsoleQuiet) return;
        if (Console.IsInputRedirected) return;

        Ui.Log("");
        Ui.Log("Press any key to close...");
        try { Console.ReadKey(true); } catch { }
    }

    private static void Session(
        SensorLink link,
        SteeringPipeline pipeline,
        IPadOutput? pad,
        SteeringConfig config,
        Options options,
        string configPath,
        RunState state,
        ForzaTelemetry? telemetry,
        EngineState engine)
    {
        long processed = 0;
        var snapshot = PadSnapshot.Neutral;
        var signalLost = false;

        var latch = new ButtonLatch();
        var remoteRecenter = new ShiftPulse();
        var remoteRecenterSeen = 0;

        // Local to the session, like remoteRecenter above: a dropped and
        // re-established link means we no longer know what is true, so cruise
        // (like steering and pedals) starts over rather than carrying a stale
        // target across the gap.
        var cruise = new CruiseControl();
        var cruisePulse = new ShiftPulse();
        var cruiseSeen = 0;
        var lastCruiseSent = false;
        long lastCruiseSentMs = 0;

        byte lastLarge = 0, lastSmall = 0;
        long lastRumbleSent = 0;
        var gainSmoother = new SpeedGainSmoother();

        var renderClock = Stopwatch.StartNew();
        var keyClock = Stopwatch.StartNew();
        var diagClock = Stopwatch.StartNew();

        while (state.Running && link.Alive)
        {
            link.SampleReady.WaitOne(25);

            var now = Environment.TickCount64;
            var fresh = link.TryGetLatest(out var sample, out var count) && count != processed;

            if (fresh)
            {
                processed = count;
                signalLost = false;

                if (options.Raw)
                {
                    Ui.Log(link.LastLine ?? "");
                    continue;
                }

                // The phone's sensitivity slider wins while it is connected.
                pipeline.RangeOverride =
                    config.UseRemoteRange && sample.RangeDegrees > 1.0 ? sample.RangeDegrees : null;

                // Cancel the game's speed-sensitive steering, so a given phone angle
                // means the same thing parked or at 300 km/h. Eased rather than set
                // directly: telemetry starting, stopping or jumping must not step
                // the steering ratio under your hands.
                var targetGain = telemetry is { Active: true }
                    ? SpeedCompensation.Gain(telemetry.SpeedKph, config.SpeedCompensation, config.MaxSpeedGain)
                    : 1.0;

                pipeline.SpeedGain = gainSmoother.Update(targetGain, now, config.SpeedGainSmoothingMs);

                if (config.AcceptRemoteRecenter)
                {
                    remoteRecenter.Observe(sample.Recenter, now, 1);
                    if (remoteRecenter.Fired > remoteRecenterSeen)
                    {
                        remoteRecenterSeen = remoteRecenter.Fired;
                        pipeline.Recenter();
                        Ui.Log("recentered (from the phone)");
                    }
                }

                cruisePulse.Observe(sample.CruiseToggle, now, 1);
                if (cruisePulse.Fired > cruiseSeen)
                {
                    cruiseSeen = cruisePulse.Fired;
                    var result = cruise.Toggle(sample.Throttle, config);
                    Ui.Log(result switch
                    {
                        CruiseToggleResult.Engaged => $"throttle lock ON at {cruise.LockedThrottle:P0}",
                        CruiseToggleResult.Disengaged => "throttle lock OFF",
                        CruiseToggleResult.NoThrottle =>
                            "throttle lock: hold some throttle first, then tap CRUISE",
                        _ => "throttle lock: ?"
                    });
                }

                // Cruise, when it has something to say, overrides the pedal rather
                // than fighting it: a harder press of the phone's own throttle than
                // whatever cruise is currently asking for passes straight through,
                // the same "kick down" a real cruise control gives way to.
                var cruiseThrottle = cruise.Update(sample.Brake, config);
                if (cruiseThrottle is { } ct)
                {
                    sample = sample with { Throttle = Math.Max(sample.Throttle, ct) };
                }

                // Drift correction runs inside the pipeline (see DriftCompensator),
                // which is why the clock has to come in with the sample.
                pipeline.Update(sample, now);
            }

            if (!options.Raw && !signalLost)
            {
                // Held bits when a frame arrives; on an idle tick, pass nothing new
                // so any minimum-hold still expires on schedule.
                var buttons = latch.Apply(fresh ? sample.Buttons : 0, now, config.ButtonMinHoldMs);

                snapshot = pad?.SetState(pipeline.Output, pipeline.Throttle, pipeline.Brake, buttons)
                           ?? Simulate(pipeline, buttons);
            }

            if (!signalLost && link.MillisSinceLastSample > config.SignalTimeoutMs)
            {
                signalLost = true;
                pipeline.CenterOutput();
                latch.Reset();
                cruise.Reset();
                pad?.Center();
                snapshot = PadSnapshot.Neutral;
            }

            // Push vibration down to the phone. Only on a change, or as a slow
            // keep-alive, so a constant force does not flood the link.
            //
            // Telemetry is preferred where available: it is the only source on the
            // vJoy backend, which has no motors, and richer than the game's rumble
            // even on ViGEm. Pad motors are the fallback.
            if (config.SendRumbleToPhone)
            {
                byte large = 0, small = 0;

                if (config.HapticsFromTelemetry && telemetry is { Active: true })
                {
                    (large, small) = TelemetryHaptics.Motors(telemetry.Frame, config);
                }
                else if (pad is { SupportsRumble: true })
                {
                    large = pad.LargeMotor;
                    small = pad.SmallMotor;
                }

                var changed = large != lastLarge || small != lastSmall;

                if (changed || now - lastRumbleSent > 250)
                {
                    link.Send($"{{\"r\":[{large},{small}]}}");
                    lastLarge = large;
                    lastSmall = small;
                    lastRumbleSent = now;
                }
            }

            // The CRUISE button's colour has to reflect the truth, including an
            // automatic disengage from braking or lost telemetry that the phone has
            // no way to know about on its own - so this is unconditional, not
            // gated behind SendRumbleToPhone, which is a separate, unrelated
            // preference about the vibration motor.
            if (cruise.Engaged != lastCruiseSent || now - lastCruiseSentMs > 1000)
            {
                link.Send($"{{\"cc\":{(cruise.Engaged ? 1 : 0)}}}");
                lastCruiseSent = cruise.Engaged;
                lastCruiseSentMs = now;
            }

            if (keyClock.ElapsedMilliseconds >= 40)
            {
                keyClock.Restart();
                HandleKeys(pipeline, config, configPath, state);
            }

            // Drained here, on this thread, so it lands between pipeline updates
            // rather than racing one from whichever thread asked.
            if (engine.RecenterRequested)
            {
                engine.RecenterRequested = false;
                pipeline.Recenter();
                Ui.Log("recentered (from the app)");
            }

            // Published every iteration rather than on the 50 ms render tick: the
            // GUI reads this on its own schedule and a wheel that updates at 20 Hz
            // looks stepped next to the game it is steering.
            engine.SignalLost = signalLost;
            engine.Steering = pipeline.Output;
            // WheelDegrees, not AngleDegrees: the readout has to agree with the
            // direction the car turns, and Invert sits between the two.
            engine.SteeringDegrees = pipeline.WheelDegrees;
            engine.Throttle = pipeline.Throttle;
            engine.Brake = pipeline.Brake;
            engine.Buttons = snapshot.Buttons;
            engine.Hz = link.Hz;
            engine.DriftDegrees = pipeline.DriftBias;
            engine.ThrottleLockEngaged = cruise.Engaged;
            engine.LockedThrottle = cruise.LockedThrottle;

            if (!options.Raw && renderClock.ElapsedMilliseconds >= 50)
            {
                renderClock.Restart();
                var rumble = $"{lastLarge,3}/{lastSmall,-3}";
                var speed = telemetry is { Active: true }
                    ? $"{telemetry.SpeedKph,3:0}kph x{pipeline.SpeedGain:0.00}"
                    : "  no telem  ";
                Ui.Status(StatusLine(link, pipeline, config, options, snapshot, signalLost, rumble, speed, cruise));
            }

            // Slow enough to never be the flood it exists to help diagnose, fast
            // enough that a problem lasting even a few seconds leaves a trace: an
            // Hz dip, a bias jump, a signal-lost stretch, all lined up against the
            // clock afterwards instead of needing to be caught live.
            if (diagClock.ElapsedMilliseconds >= 3000)
            {
                diagClock.Restart();
                DiagnosticLog.Snapshot(link.Description, link.Hz, pipeline.DriftBias, pipeline.WheelDegrees, signalLost);
            }
        }
    }

    private static PadSnapshot Simulate(SteeringPipeline pipeline, int buttons) => new(
        (short)Math.Round(Math.Clamp(pipeline.Output, -1.0, 1.0) * 32767.0),
        (byte)Math.Round(Math.Clamp(pipeline.Throttle, 0.0, 1.0) * 255.0),
        (byte)Math.Round(Math.Clamp(pipeline.Brake, 0.0, 1.0) * 255.0),
        buttons);

    private static string StatusLine(
        SensorLink link,
        SteeringPipeline pipeline,
        SteeringConfig config,
        Options options,
        PadSnapshot pad,
        bool signalLost,
        string rumble,
        string speed,
        CruiseControl cruise)
    {
        if (signalLost)
            return $"[NO SIGNAL]  nothing received for {link.MillisSinceLastSample:0} ms - controls centered";

        if (options.Probe)
        {
            var a = pipeline.Angles;
            return $"[PROBE] {link.Hz,3:0}Hz  " +
                   $"gravityRoll {Ui.Degrees(pipeline.GravityRollDegrees)}  |  " +
                   $"twistX {Ui.Degrees(a.TwistX)}  twistY {Ui.Degrees(a.TwistY)}  twistZ {Ui.Degrees(a.TwistZ)}  |  " +
                   $"roll {Ui.Degrees(a.Roll)}  pitch {Ui.Degrees(a.Pitch)}  yaw {Ui.Degrees(a.Yaw)}";
        }

        var range = pipeline.RangeOverride is { } r ? $"{r:0}d*" : $"{config.RangeDegrees:0}d";

        // How far the sensor's centre has wandered and been corrected back. Shown so
        // that a complaint of "it pulls to one side" can be checked rather than
        // guessed at: this number creeping up means correction is working, and it
        // sitting at zero while the car pulls means the cause is somewhere else.
        var drift = config.AutoRecenter ? $"drift {pipeline.DriftBias,5:+0.0;-0.0;0.0}d  " : "";
        var cruiseText = cruise.Engaged ? $"lock {cruise.LockedThrottle,4:P0}  " : "";

        // Width 6 covers the widest realistic value: "1080d*" (remote override at
        // the top of the phone's slider range).
        return $"[LIVE] {link.Hz,4:0}Hz {range,6} {speed}  steer {Ui.Unit(pipeline.Output)} ({pad.Steering,6})  " +
               drift + cruiseText +
               $"thr {Ui.Bar(pipeline.Throttle)} {pad.Throttle,3}  " +
               $"brk {Ui.Bar(pipeline.Brake)} {pad.Brake,3}  " +
               $"btn {PadButtons.Describe(pad.Buttons),-10}  " +
               $"rmbl {rumble}";
    }

    private static void HandleKeys(SteeringPipeline pipeline, SteeringConfig config, string configPath, RunState state)
    {
        while (KeyAvailable())
        {
            var key = Console.ReadKey(true);

            if (key.Key == ConsoleKey.Escape)
            {
                state.Running = false;
                return;
            }

            switch (char.ToLowerInvariant(key.KeyChar))
            {
                case 'r':
                    pipeline.Recenter();
                    Ui.Log("recentered");
                    break;

                case 'i':
                    config.Invert = !config.Invert;
                    Ui.Log($"invert = {config.Invert}");
                    break;

                case 'a':
                    config.SteeringAxis = SteeringPipeline.NextAxis(config.SteeringAxis);
                    Ui.Log($"steering axis = {config.SteeringAxis}");
                    break;

                case '[':
                    config.RangeDegrees = Math.Max(10.0, config.RangeDegrees - 5.0);
                    Ui.Log($"range = {config.RangeDegrees:0} deg");
                    break;

                case ']':
                    config.RangeDegrees = Math.Min(180.0, config.RangeDegrees + 5.0);
                    Ui.Log($"range = {config.RangeDegrees:0} deg");
                    break;

                case '-':
                    config.Smoothing = Math.Max(0.02, config.Smoothing - 0.05);
                    Ui.Log($"smoothing = {config.Smoothing:0.00}");
                    break;

                case '=' or '+':
                    config.Smoothing = Math.Min(1.0, config.Smoothing + 0.05);
                    Ui.Log($"smoothing = {config.Smoothing:0.00}");
                    break;

                case 'd':
                    config.DeadzoneDegrees = config.DeadzoneDegrees >= 5.0
                        ? 0.0
                        : config.DeadzoneDegrees + 0.5;
                    Ui.Log($"deadzone = {config.DeadzoneDegrees:0.0} deg");
                    break;

                case 's':
                    try
                    {
                        config.Save(configPath);
                        Ui.Log($"saved {configPath}");
                    }
                    catch (Exception ex)
                    {
                        Ui.Log($"could not save config: {ex.Message}");
                    }
                    break;

                case 'q':
                    state.Running = false;
                    return;
            }
        }
    }

    private static void Idle(int millis, SteeringPipeline pipeline, SteeringConfig config, string configPath, RunState state)
    {
        var clock = Stopwatch.StartNew();
        while (state.Running && clock.ElapsedMilliseconds < millis)
        {
            HandleKeys(pipeline, config, configPath, state);
            Thread.Sleep(40);
        }
    }

    private static bool KeyAvailable()
    {
        try { return Console.KeyAvailable; }
        catch { return false; }
    }

    /// <summary>
    /// Tries each forwarded port in turn, fastest first.
    ///
    /// <para>
    /// Both forwards exist whether or not the phone is listening behind them, so
    /// which one works can only be discovered by connecting. A phone on the current
    /// build answers on the abstract socket; an older one only has the TCP listener,
    /// and refuses the first immediately - so the cost of preferring the fast path
    /// is one refused connection on a stale install, not a timeout.
    /// </para>
    /// </summary>
    private static SensorLink ConnectOverUsb(string host, int[] ports)
    {
        Exception? last = null;

        foreach (var candidate in ports)
        {
            try { return SensorLink.Connect(host, candidate, 3000); }
            catch (Exception ex) { last = ex; }
        }

        throw last ?? new IOException("no usable adb forward");
    }

    private static void PrintKeys()
    {
        Ui.Log("keys   R recenter   A cycle axis   I invert   [ ] range   - = smoothing   D deadzone");
        Ui.Log("       S save config   Q or Esc quit");
    }

    private static void PrintHelp()
    {
        Console.WriteLine(
            """
            Steerium - turns an Android phone's orientation into a virtual Xbox 360 steering axis.

            Usage:
              Steerium.exe [options]

            Options:
              --config <path>   Config file (default: config.json next to the exe, created if missing)
              --host <address>  Connect straight to this address instead of running 'adb forward'
              --port <number>   Override the port from the config
              --no-adb          Skip the adb forward step
              --no-pad          Skip the virtual controller; print the steering value only
              --probe           Print every candidate angle at once so you can pick "steeringAxis"
              --raw             Dump the samples coming off the phone as they arrive
              -h, --help        Show this help

            Typical staged bring-up:
              Steerium.exe --host <phone-ip> --no-adb --no-pad --raw   Wi-Fi sanity check
              Steerium.exe --no-pad --probe                            pick the steering axis over USB
              Steerium.exe --no-pad                                    tune range / deadzone / smoothing
              Steerium.exe                                             drive the virtual controller
            """);
    }
}
