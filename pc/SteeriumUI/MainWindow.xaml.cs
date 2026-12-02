using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Steerium;
using Forms = System.Windows.Forms;

namespace SteeriumUI;

public partial class MainWindow : Window
{
    private const int MaxLogLines = 500;

    private readonly EngineController _engine = new();
    private readonly DispatcherTimer _tick;
    private readonly Forms.NotifyIcon _tray;

    private SteeringConfig _config = new();
    private bool _loading = true;
    private bool _reallyExit;

    // What the pedal bars are currently drawn at. Eased toward the engine's value
    // each tick (see VisualSmoothing) - display only, never fed back to the game.
    private double _shownThrottle, _shownBrake;
    private long _lastTick = Stopwatch.GetTimestamp();
    private bool _wheelGlowOn;

    private readonly DispatcherTimer _gameWatch;
    private string? _lastGame;

    private List<UserGameProfile> _userProfiles = [];
    private bool _profileIsBuiltIn;
    private (Border Chip, int Mask)[] _testerChips = [];

    public MainWindow()
    {
        InitializeComponent();

        // A Border's CornerRadius rounds its own fill and stroke, but does not clip
        // its children - so the title bar's own square background was drawing right
        // over where the curve should be, cancelling the rounding out. Aero Snap and
        // Alt+Tab read the corner from WindowChrome instead of this window's actual
        // content, so that gets set in XAML rather than here.
        RootBorder.SizeChanged += (_, _) => ClipRootToRoundedCorners();
        ClipRootToRoundedCorners();

        _config = LoadConfig();
        _tray = BuildTrayIcon();

        // The receiver logs from its own thread, so hop to the dispatcher before
        // touching the list. BeginInvoke rather than Invoke: a synchronous marshal
        // would make the receiver's pace depend on the UI's, and a busy window
        // would then throttle the control loop.
        Ui.Sink = line => Dispatcher.BeginInvoke(() => AppendLog(line));

        LoadSettingsIntoUi();

        // 60 Hz. The engine publishes every sample (up to 240 Hz), so this is the
        // display's own rate, chosen to look smooth rather than to keep up.
        _tick = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _tick.Tick += (_, _) => Refresh();
        _tick.Start();

        _engine.Stopped += _ => Dispatcher.BeginInvoke(RefreshPowerButton);

        // Looks for a known game every few seconds. Slow on purpose: a game being
        // started is a once-an-hour event, and the process list is enumerated off
        // the UI thread (see WatchForGameAsync).
        _gameWatch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _gameWatch.Tick += async (_, _) => await WatchForGameAsync();
        _gameWatch.Start();

        Loaded += (_, _) =>
        {
            if (App.Settings.AutoStart) StartEngine();

            StartAmbience();

            // The one authored moment: the dashboard's cards arrive in sequence the
            // first time the window opens. Never replayed on later page changes.
            if (PageDashboard.Content is Panel cards) Motion.StaggerIn(cards);
        };
    }

    /// <summary>Starts (or, with motion off, stops) the slow drift of the background glows.</summary>
    private void StartAmbience()
    {
        if (Motion.Enabled)
        {
            Motion.Drift(GlowA, 70, 40, 22);
            Motion.Drift(GlowB, -60, -50, 27);
        }
        else
        {
            Motion.StopDrift(GlowA);
            Motion.StopDrift(GlowB);
        }
    }

    // ------------------------------------------------------------------ config ----

    private static SteeringConfig LoadConfig()
    {
        try { return SteeringConfig.LoadOrCreate(App.ConfigPath); }
        catch { return new SteeringConfig(); }
    }

    private void SaveConfig()
    {
        if (_loading) return;
        try { _config.Save(App.ConfigPath); }
        catch (Exception ex) { Ui.Log($"ERROR  could not save config: {ex.Message}"); }
    }

    /// <summary>
    /// The full vocabulary <see cref="Steerium.VirtualPad.ResolveButton"/> accepts,
    /// in the same spelling config.json itself uses - so a combo's selected item is
    /// already the exact string to write, with no separate display-name mapping to
    /// keep in step or get wrong.
    /// </summary>
    private static readonly string[] ButtonNames =
    [
        "A", "B", "X", "Y", "LeftShoulder", "RightShoulder", "LeftThumb", "RightThumb",
        "Up", "Down", "Left", "Right", "Start", "Back"
    ];

    private void LoadSettingsIntoUi()
    {
        _loading = true;

        if (GearUpCombo.ItemsSource is null)
        {
            // Populated once, not rebuilt on every LoadSettingsIntoUi call (which
            // happens on every Start too) - these lists never change at runtime.
            GearUpCombo.ItemsSource = ButtonNames;
            GearDownCombo.ItemsSource = ButtonNames;
            HornCombo.ItemsSource = ButtonNames;
            HandbrakeCombo.ItemsSource = ButtonNames;

            _userProfiles = GameProfileStore.Load(App.ProfilesPath);
            RefreshProfileList();

            _testerChips =
            [
                (TestA, PadButtons.A), (TestB, PadButtons.B), (TestX, PadButtons.X), (TestY, PadButtons.Y),
                (TestUp, PadButtons.DpadUp), (TestDown, PadButtons.DpadDown),
                (TestLeft, PadButtons.DpadLeft), (TestRight, PadButtons.DpadRight),
                (TestStart, PadButtons.Start), (TestBack, PadButtons.Back),
                (TestLS, PadButtons.LeftThumb), (TestRS, PadButtons.RightThumb),
                (TestGearUp, PadButtons.GearUp), (TestGearDown, PadButtons.GearDown),
                (TestHorn, PadButtons.Horn), (TestHandbrake, PadButtons.Handbrake)
            ];
        }

        RangeSlider.Value = Math.Clamp(_config.RangeDegrees, 180, 1080);
        DeadzoneSlider.Value = Math.Clamp(_config.DeadzoneDegrees, 0, 15);
        SmoothingSlider.Value = Math.Clamp(_config.Smoothing, 0.05, 1.0);
        InvertSwitch.IsChecked = _config.Invert;
        AutoRecentreSwitch.IsChecked = _config.AutoRecenter;

        RangeValue.Text = $"{_config.RangeDegrees:0}°";
        DeadzoneValue.Text = $"{_config.DeadzoneDegrees:0.0}°";
        SmoothingValue.Text = $"{_config.Smoothing:0.00}";

        ThemeCombo.SelectedIndex = App.Settings.Theme switch
        {
            AppTheme.Dark => 0,
            AppTheme.Light => 1,
            _ => 2
        };

        CloseCombo.SelectedIndex = App.Settings.OnClose switch
        {
            CloseAction.Tray => 0,
            CloseAction.Minimize => 1,
            _ => 2
        };

        AutoStartSwitch.IsChecked = App.Settings.AutoStart;
        SplashSwitch.IsChecked = App.Settings.ShowSplash;
        MotionSwitch.IsChecked = App.Settings.ReduceMotion;
        AutoApplySwitch.IsChecked = App.Settings.AutoApplyProfile;

        ConnectionModeCombo.SelectedIndex = App.Settings.ConnectionMode == ConnectionMode.WiFi ? 1 : 0;
        WifiHostBox.Text = App.Settings.WifiHost;
        WifiHostPanel.Visibility = App.Settings.ConnectionMode == ConnectionMode.WiFi
            ? Visibility.Visible : Visibility.Collapsed;

        ConfigPathLabel.Text = $"Settings file: {App.ConfigPath}";

        _loading = false;
    }

    // ------------------------------------------------------------------ engine ----

    /// <summary>
    /// USB mode passes nothing extra - the receiver's own adb-forward path is the
    /// default. Wi-Fi mode passes --host, which by itself is what turns that
    /// default off (see Options / Program.Run): no separate --no-adb needed.
    /// </summary>
    private string[] BuildArgs()
    {
        if (App.Settings.ConnectionMode == ConnectionMode.WiFi && App.Settings.WifiHost.Length > 0)
            return ["--config", App.ConfigPath, "--host", App.Settings.WifiHost];

        return ["--config", App.ConfigPath];
    }

    private void StartEngine()
    {
        if (_engine.IsRunning) return;

        if (App.Settings.ConnectionMode == ConnectionMode.WiFi && App.Settings.WifiHost.Length == 0)
        {
            Ui.Log("ERROR  enter the phone's address in Settings > Connection first, or switch back to USB.");
            return;
        }

        // Re-read from disk rather than trusting the in-memory copy: the receiver
        // loads the file itself, and the console build (or a text editor) may have
        // rewritten it since. Keeping the window's own view in step avoids showing
        // one range while steering by another.
        _config = LoadConfig();
        LoadSettingsIntoUi();

        try
        {
            _engine.Start(BuildArgs());
        }
        catch (Exception ex)
        {
            Ui.Log($"ERROR  could not start: {ex.Message}");
        }

        RefreshPowerButton();
    }

    private async void StopEngine()
    {
        await _engine.StopAsync();
        RefreshPowerButton();
    }

    private void Power_Click(object sender, RoutedEventArgs e)
    {
        if (_engine.IsRunning) StopEngine();
        else StartEngine();
    }

    private void RefreshPowerButton()
    {
        // Start is the page's one filled button; once running it steps back to a
        // plain one, so "Stop" never reads as the call to action.
        var running = _engine.IsRunning;
        PowerButton.Content = running ? "Stop" : "Start";
        PowerButton.Style = (Style)FindResource(running ? "GhostButton" : "PrimaryButton");
    }

    private void Recentre_Click(object sender, RoutedEventArgs e)
    {
        // Nothing to recentre against unless a session is live.
        if (!_engine.IsRunning) return;
        _engine.State.RecenterRequested = true;
    }

    // ------------------------------------------------------------------ render ----

    private void Refresh()
    {
        var s = _engine.State;

        var live = s.Connected && !s.SignalLost;

        Wheel.Active = live;
        Wheel.Angle = s.SteeringDegrees;
        Wheel.Range = _config.RangeDegrees;

        var throttle = Math.Clamp(s.Throttle, 0, 1);
        var brake = Math.Clamp(s.Brake, 0, 1);

        // The bars live inside a Grid whose width is the card's, so scale against
        // the track's rendered width rather than a hardcoded number.
        var now = Stopwatch.GetTimestamp();
        var dt = Math.Clamp((now - _lastTick) / (double)Stopwatch.Frequency, 0.0, 0.1);
        _lastTick = now;
        _shownThrottle = VisualSmoothing.Approach(_shownThrottle, throttle, dt);
        _shownBrake = VisualSmoothing.Approach(_shownBrake, brake, dt);

        var trackWidth = Math.Max(0, ((FrameworkElement)ThrottleBar.Parent).ActualWidth);
        ThrottleBar.Width = trackWidth * _shownThrottle;
        BrakeBar.Width = trackWidth * _shownBrake;

        if (live != _wheelGlowOn)
        {
            _wheelGlowOn = live;
            Motion.Fade(WheelGlow, live ? 1 : 0, 450);
        }
        // Not "P0": that formats as "0 %" with a space, which reads as a typo in a
        // readout this size.
        ThrottleValue.Text = $"{throttle * 100:0}%";
        BrakeValue.Text = $"{brake * 100:0}%";

        HzValue.Text = live ? $"{s.Hz:0} Hz" : "—";
        DriftValue.Text = $"{s.DriftDegrees:+0.0;-0.0;0.0}°";

        if (s.ThrottleLockEngaged)
        {
            LockValue.Text = $"{s.LockedThrottle * 100:0}%";
            LockValue.Foreground = (Brush)FindResource("CruiseOn");
            LockDetail.Text = "Holding — brake hard to release";
        }
        else
        {
            LockValue.Text = "Off";
            LockValue.Foreground = (Brush)FindResource("Text");
            LockDetail.Text = "Tap CRUISE on the phone";
        }

        var buttons = PadButtons.Describe(s.Buttons);
        ButtonsValue.Text = buttons == "-" ? "—" : buttons;

        UpdateTesterChips(s.Buttons);
        UpdateStatusCard(s);
    }

    /// <summary>
    /// Only touched while the Game Profiles page is actually visible, since it
    /// walks all sixteen chips every tick - cheap, but no reason to pay it while
    /// looking at Dashboard or Settings instead.
    /// </summary>
    private void UpdateTesterChips(int buttons)
    {
        if (PageProfiles.Visibility != Visibility.Visible || _testerChips.Length == 0) return;

        var heldBg = (Brush)FindResource("SurfaceHover");
        var heldBorder = (Brush)FindResource("Accent");
        var idleBg = (Brush)FindResource("SurfaceRaised");
        var idleBorder = (Brush)FindResource("Hairline");
        var heldText = (Brush)FindResource("AccentText");
        var idleText = (Brush)FindResource("TextMuted");

        foreach (var (chip, mask) in _testerChips)
        {
            var held = (buttons & mask) != 0;
            chip.Background = held ? heldBg : idleBg;
            chip.BorderBrush = held ? heldBorder : idleBorder;
            if (chip.Child is TextBlock label) label.Foreground = held ? heldText : idleText;
        }
    }

    private void UpdateStatusCard(EngineState s)
    {
        string text, detail, brush;

        if (!_engine.IsRunning)
        {
            text = "Stopped";
            detail = "Not running";
            brush = "TextFaint";
        }
        else if (s.LastError is { } err)
        {
            text = "Problem";
            detail = err;
            brush = "Brake";
        }
        else if (s.SignalLost)
        {
            text = "No signal";
            detail = "Connected, but nothing is arriving — controls centred";
            brush = "Warn";
        }
        else if (s.Connected)
        {
            text = "Connected";
            detail = s.PadDescription ?? "";
            brush = "Accent";
        }
        else
        {
            text = "Waiting";
            detail = $"Looking for the phone on {s.Endpoint}";
            brush = "Warn";
        }

        StatusText.Text = text;
        StatusDetail.Text = detail;
        var lampBrush = (Brush)FindResource(brush);
        StatusLamp.Fill = lampBrush;
        StatusPulse.Fill = lampBrush;
        Motion.SetPulse(StatusPulse, _engine.IsRunning && s.Connected && !s.SignalLost);
    }

    private void AppendLog(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;

        LogList.Items.Add($"{DateTime.Now:HH:mm:ss}  {line}");
        while (LogList.Items.Count > MaxLogLines) LogList.Items.RemoveAt(0);

        // Only follow the tail when the user has not scrolled away to read
        // something - yanking the view back mid-read is worse than a stale scroll.
        if (LogList.Items.Count > 0 && PageActivity.Visibility == Visibility.Visible)
        {
            LogList.ScrollIntoView(LogList.Items[^1]);
        }
    }

    // --------------------------------------------------------------- settings ----

    private void Range_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _config.RangeDegrees = e.NewValue;
        RangeValue.Text = $"{e.NewValue:0}°";
        SaveConfig();
    }

    private void Deadzone_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _config.DeadzoneDegrees = e.NewValue;
        DeadzoneValue.Text = $"{e.NewValue:0.0}°";
        SaveConfig();
    }

    private void Smoothing_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _config.Smoothing = e.NewValue;
        SmoothingValue.Text = $"{e.NewValue:0.00}";
        SaveConfig();
    }

    private void Invert_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _config.Invert = InvertSwitch.IsChecked == true;
        SaveConfig();
    }

    private void AutoRecentre_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _config.AutoRecenter = AutoRecentreSwitch.IsChecked == true;
        SaveConfig();
    }

    // -------------------------------------------------------- game profiles ----

    /// <summary>
    /// All names across both lists at once - built-in and user profiles share one
    /// namespace, so a duplicate or rename never has to guess which list it might
    /// collide with.
    /// </summary>
    private IEnumerable<string> AllProfileNames =>
        GameProfile.All.Select(p => p.Name).Concat(_userProfiles.Select(p => p.Name));

    private void RefreshProfileList(string? select = null)
    {
        var names = AllProfileNames.ToArray();
        ProfileCombo.ItemsSource = names;
        ProfileCombo.SelectedItem = select is not null && names.Contains(select) ? select : names.FirstOrDefault();
    }

    /// <summary>
    /// Loads the selected profile's four buttons into the mapping combos below, and
    /// locks them read-only for a built-in template - a template is a starting
    /// point, not something edited in place; Duplicate makes an editable copy.
    /// </summary>
    private void Profile_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (ProfileCombo.SelectedItem is not string name) return;

        var builtIn = GameProfile.All.FirstOrDefault(p => p.Name == name);
        var user = _userProfiles.FirstOrDefault(p => p.Name == name);
        _profileIsBuiltIn = builtIn is not null;

        string gearUp, gearDown, horn, handbrake;
        if (builtIn is not null)
        {
            (gearUp, gearDown, horn, handbrake) =
                (builtIn.GearUpButton, builtIn.GearDownButton, builtIn.HornButton, builtIn.HandbrakeButton);
            ProfileNote.Text = builtIn.Note + " Duplicate it to customise.";
            ProfileNameRow.Visibility = Visibility.Collapsed;
        }
        else if (user is not null)
        {
            (gearUp, gearDown, horn, handbrake) =
                (user.GearUpButton, user.GearDownButton, user.HornButton, user.HandbrakeButton);
            ProfileNote.Text = "Custom profile - changes below save automatically.";
            ProfileNameRow.Visibility = Visibility.Visible;
            ProfileNameBox.Text = user.Name;
        }
        else return;

        var wasLoading = _loading;
        _loading = true;
        GearUpCombo.SelectedItem = gearUp;
        GearDownCombo.SelectedItem = gearDown;
        HornCombo.SelectedItem = horn;
        HandbrakeCombo.SelectedItem = handbrake;
        _loading = wasLoading;

        GearUpCombo.IsEnabled = !_profileIsBuiltIn;
        GearDownCombo.IsEnabled = !_profileIsBuiltIn;
        HornCombo.IsEnabled = !_profileIsBuiltIn;
        HandbrakeCombo.IsEnabled = !_profileIsBuiltIn;
        DeleteProfileButton.IsEnabled = !_profileIsBuiltIn;
        ResetProfileButton.IsEnabled = !_profileIsBuiltIn;
    }

    /// <summary>Edits to a custom profile's mapping save immediately - there is no
    /// separate "save" step, the same as every other control on this page.</summary>
    private void ProfileButtonMapping_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _profileIsBuiltIn) return;
        if (ProfileCombo.SelectedItem is not string name) return;

        var user = _userProfiles.FirstOrDefault(p => p.Name == name);
        if (user is null) return;

        if (GearUpCombo.SelectedItem is string gearUp) user.GearUpButton = gearUp;
        if (GearDownCombo.SelectedItem is string gearDown) user.GearDownButton = gearDown;
        if (HornCombo.SelectedItem is string horn) user.HornButton = horn;
        if (HandbrakeCombo.SelectedItem is string handbrake) user.HandbrakeButton = handbrake;

        GameProfileStore.Save(App.ProfilesPath, _userProfiles);
    }

    /// <summary>
    /// Makes an editable copy of whichever profile - built-in or custom - is
    /// currently selected, and hands focus to its name. This is also how a brand
    /// new profile gets made: duplicate a template close to what you want, rename
    /// it, then adjust.
    /// </summary>
    private void DuplicateProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileCombo.SelectedItem is not string name) return;

        var builtIn = GameProfile.All.FirstOrDefault(p => p.Name == name);
        var user = _userProfiles.FirstOrDefault(p => p.Name == name);

        var copy = builtIn is not null
            ? new UserGameProfile
            {
                GearUpButton = builtIn.GearUpButton, GearDownButton = builtIn.GearDownButton,
                HornButton = builtIn.HornButton, HandbrakeButton = builtIn.HandbrakeButton
            }
            : user is not null
                ? new UserGameProfile
                {
                    GearUpButton = user.GearUpButton, GearDownButton = user.GearDownButton,
                    HornButton = user.HornButton, HandbrakeButton = user.HandbrakeButton
                }
                : null;
        if (copy is null) return;

        copy.Name = GameProfileStore.UniqueName(AllProfileNames, $"{name} copy");
        _userProfiles.Add(copy);
        GameProfileStore.Save(App.ProfilesPath, _userProfiles);

        RefreshProfileList(copy.Name);
        ProfileNameBox.Focus();
        ProfileNameBox.SelectAll();
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_profileIsBuiltIn) return;
        if (ProfileCombo.SelectedItem is not string name) return;

        var user = _userProfiles.FirstOrDefault(p => p.Name == name);
        if (user is null) return;

        _userProfiles.Remove(user);
        GameProfileStore.Save(App.ProfilesPath, _userProfiles);
        RefreshProfileList();
    }

    private void ProfileName_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_profileIsBuiltIn) return;
        if (ProfileCombo.SelectedItem is not string oldName) return;

        var user = _userProfiles.FirstOrDefault(p => p.Name == oldName);
        if (user is null) return;

        var wanted = ProfileNameBox.Text.Trim();
        if (wanted.Length == 0 || wanted == oldName)
        {
            ProfileNameBox.Text = oldName;
            return;
        }

        var takenByOthers = GameProfile.All.Select(p => p.Name)
            .Concat(_userProfiles.Where(p => p != user).Select(p => p.Name));
        user.Name = GameProfileStore.UniqueName(takenByOthers, wanted);
        GameProfileStore.Save(App.ProfilesPath, _userProfiles);

        RefreshProfileList(user.Name);
    }

    /// <summary>
    /// Writes the selected profile's four buttons into the live config and saves -
    /// the one thing that actually changes what the receiver does. Building or
    /// editing a profile above never touches config.json by itself; only this does.
    /// </summary>
    private async void RunProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileCombo.SelectedItem is not string name) return;

        ProfileNote.Text = _engine.IsRunning ? $"Applying \"{name}\" - reconnecting..." : $"\"{name}\" is set.";
        if (await ApplyProfileAsync(name))
            ProfileNote.Text = $"Running \"{name}\" now.";
    }

    /// <summary>
    /// Writes a profile's four buttons into config.json, and - because the virtual
    /// controller is built once from those values when the receiver starts - restarts
    /// the receiver if it is running, so the change really is live. Without that, a
    /// "Run profile" mid-session would save a mapping the game never saw.
    /// </summary>
    private async Task<bool> ApplyProfileAsync(string name)
    {
        var builtIn = GameProfile.All.FirstOrDefault(p => p.Name == name);
        var user = _userProfiles.FirstOrDefault(p => p.Name == name);

        string gearUp, gearDown, horn, handbrake;
        if (builtIn is not null)
            (gearUp, gearDown, horn, handbrake) =
                (builtIn.GearUpButton, builtIn.GearDownButton, builtIn.HornButton, builtIn.HandbrakeButton);
        else if (user is not null)
            (gearUp, gearDown, horn, handbrake) =
                (user.GearUpButton, user.GearDownButton, user.HornButton, user.HandbrakeButton);
        else return false;

        _config.GearUpButton = gearUp;
        _config.GearDownButton = gearDown;
        _config.HornButton = horn;
        _config.HandbrakeButton = handbrake;
        SaveConfig();

        if (_engine.IsRunning)
        {
            await _engine.StopAsync();
            StartEngine();
        }

        return true;
    }

    /// <summary>
    /// Looks for a game from <see cref="GameDetector.Known"/> and, when one newly
    /// appears, applies its built-in profile. Only acts on a change (none -> game, or
    /// one game -> another), so it never fights a mapping someone set by hand while
    /// the same game stays open.
    /// </summary>
    private async Task WatchForGameAsync()
    {
        if (!App.Settings.AutoApplyProfile) return;

        string[] running;
        try
        {
            running = await Task.Run(() => Process.GetProcesses().Select(p =>
            {
                try { return p.ProcessName; }
                catch { return ""; }
                finally { p.Dispose(); }
            }).ToArray());
        }
        catch
        {
            return;
        }

        var game = GameDetector.Match(running);
        if (game?.ProfileName == _lastGame) return;
        _lastGame = game?.ProfileName;

        if (game is null)
        {
            AutoApplyStatus.Text = "";
            return;
        }

        if (await ApplyProfileAsync(game.ProfileName))
        {
            AutoApplyStatus.Text = $"Applied \"{game.ProfileName}\" because the game is running.";
            AppendLog($"profile  {game.ProfileName} detected - mapping applied");

            if (AllProfileNames.Contains(game.ProfileName)) ProfileCombo.SelectedItem = game.ProfileName;
        }
    }
    /// <summary>Puts a custom profile's mapping back to the app's own defaults - not
    /// available for a built-in, which is already exactly what it was written as.</summary>
    private void ResetProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_profileIsBuiltIn) return;
        if (ProfileCombo.SelectedItem is not string name) return;

        var user = _userProfiles.FirstOrDefault(p => p.Name == name);
        if (user is null) return;

        user.GearUpButton = "RightShoulder";
        user.GearDownButton = "LeftShoulder";
        user.HornButton = "LeftThumb";
        user.HandbrakeButton = "A";
        GameProfileStore.Save(App.ProfilesPath, _userProfiles);

        var wasLoading = _loading;
        _loading = true;
        GearUpCombo.SelectedItem = user.GearUpButton;
        GearDownCombo.SelectedItem = user.GearDownButton;
        HornCombo.SelectedItem = user.HornButton;
        HandbrakeCombo.SelectedItem = user.HandbrakeButton;
        _loading = wasLoading;
    }

    private void Theme_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;

        App.Settings.Theme = ThemeCombo.SelectedIndex switch
        {
            0 => AppTheme.Dark,
            1 => AppTheme.Light,
            _ => AppTheme.System
        };
        ThemeManager.Apply(App.Settings.Theme);
        App.Settings.Save();
    }

    private void CloseAction_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;

        App.Settings.OnClose = CloseCombo.SelectedIndex switch
        {
            0 => CloseAction.Tray,
            1 => CloseAction.Minimize,
            _ => CloseAction.Exit
        };
        App.Settings.Save();
    }

    private void AutoStart_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.AutoStart = AutoStartSwitch.IsChecked == true;
        App.Settings.Save();
    }

    private void Splash_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.ShowSplash = SplashSwitch.IsChecked == true;
        App.Settings.Save();
    }

    private void ReduceMotion_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.ReduceMotion = MotionSwitch.IsChecked == true;
        App.Settings.Save();
        StartAmbience();
    }

    private void AutoApply_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        App.Settings.AutoApplyProfile = AutoApplySwitch.IsChecked == true;
        App.Settings.Save();

        // Forget what was last seen, so turning it back on with a game already
        // running applies that game's profile at the next look instead of waiting
        // for it to be restarted.
        _lastGame = null;
        if (!App.Settings.AutoApplyProfile) AutoApplyStatus.Text = "";
    }

    private void ConnectionMode_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;

        App.Settings.ConnectionMode = ConnectionModeCombo.SelectedIndex == 1 ? ConnectionMode.WiFi : ConnectionMode.Usb;
        WifiHostPanel.Visibility = App.Settings.ConnectionMode == ConnectionMode.WiFi
            ? Visibility.Visible : Visibility.Collapsed;
        App.Settings.Save();
    }

    private void WifiHost_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        App.Settings.WifiHost = WifiHostBox.Text.Trim();
        App.Settings.Save();
    }

    /// <summary>
    /// Created on demand rather than only when a session has actually logged
    /// something - Diagnostics wants a working button the first time Settings is
    /// opened, not just after the receiver has run at least once.
    /// </summary>
    private void OpenLogsFolder_Click(object sender, RoutedEventArgs e)
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Steerium", "logs");
        try
        {
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Ui.Log($"ERROR  could not open the logs folder: {ex.Message}");
        }
    }

    // ------------------------------------------------------------------- chrome ----

    private void Nav_Changed(object sender, RoutedEventArgs e)
    {
        // Fires during InitializeComponent, before the pages exist.
        if (PageDashboard is null) return;

        PageDashboard.Visibility = NavDashboard.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = NavSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageProfiles.Visibility = NavProfiles.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageActivity.Visibility = NavActivity.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        UIElement shown = NavDashboard.IsChecked == true ? PageDashboard
            : NavSettings.IsChecked == true ? PageSettings
            : NavProfiles.IsChecked == true ? PageProfiles
            : PageActivity;
        Motion.PageIn(shown);
    }

    private void TitleBar_Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "" : "";

        // Maximized fills the screen edge to edge; a rounded clip there just cuts a
        // few real pixels off each corner for no reason, since there is no window
        // edge left to round against.
        ClipRootToRoundedCorners();
    }

    /// <summary>
    /// A Border's CornerRadius paints its own background and stroke rounded, but
    /// WPF does not clip a Border's children to that shape - so without this, the
    /// title bar's own square fill draws straight through where the curve should
    /// be, and the window reads as square despite CornerRadius="10" being set.
    /// </summary>
    private void ClipRootToRoundedCorners()
    {
        if (RootBorder.ActualWidth <= 0 || RootBorder.ActualHeight <= 0) return;

        var radius = WindowState == WindowState.Maximized ? 0.0 : RootBorder.CornerRadius.TopLeft;

        RootBorder.Clip = new RectangleGeometry(
            new Rect(0, 0, RootBorder.ActualWidth, RootBorder.ActualHeight), radius, radius);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_reallyExit)
        {
            base.OnClosing(e);
            return;
        }

        switch (App.Settings.OnClose)
        {
            case CloseAction.Tray:
                e.Cancel = true;
                Hide();
                _tray.Visible = true;
                break;

            case CloseAction.Minimize:
                e.Cancel = true;
                WindowState = WindowState.Minimized;
                break;

            default:
                ExitApp();
                e.Cancel = true;
                break;
        }
    }

    private async void ExitApp()
    {
        _reallyExit = true;
        _tick.Stop();
        Ui.Sink = null;

        // Stop the receiver before tearing the window down, so the virtual pad is
        // released and centred rather than left asserted at whatever the last
        // frame said - a game still running would otherwise see a stuck stick.
        await _engine.StopAsync();

        _tray.Visible = false;
        _tray.Dispose();

        Application.Current.Shutdown();
    }

    // --------------------------------------------------------------------- tray ----

    private Forms.NotifyIcon BuildTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Steerium", null, (_, _) => RestoreFromTray());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());

        var icon = new Forms.NotifyIcon
        {
            Text = "Steerium",
            ContextMenuStrip = menu,
            Visible = false,
            Icon = System.Drawing.SystemIcons.Application
        };

        try
        {
            var loaded = LoadTrayIcon();
            if (loaded is not null) icon.Icon = loaded;
        }
        catch
        {
            // The stock icon is a fine fallback; a failure here must not stop the
            // window opening.
        }

        icon.DoubleClick += (_, _) => RestoreFromTray();
        return icon;
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, int count);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    /// <summary>
    /// The tray icon, taken out of this executable's own resources.
    ///
    /// <para>
    /// Not loaded from a Steerium.ico beside the exe, which is what this used to try:
    /// <c>&lt;ApplicationIcon&gt;</c> compiles the icon into the binary as a Win32
    /// resource and does not copy the .ico to the output folder, so that File.Exists
    /// check never once passed and the tray silently fell back to the generic
    /// Windows placeholder. The exe's own resource cannot go missing.
    /// </para>
    ///
    /// <para>
    /// ExtractIconEx rather than the tidier <c>Icon.ExtractAssociatedIcon</c> because
    /// that returns a single 32x32 frame, and constructing a 16x16 Icon from it is a
    /// no-op - there is only the one frame to pick from. Our .ico carries a purpose-
    /// drawn 16x16, which is the size the tray actually draws, and ExtractIconEx is
    /// what hands it over instead of a muddy downscale of the large one.
    /// </para>
    /// </summary>
    private static System.Drawing.Icon? LoadTrayIcon()
    {
        var exe = Environment.ProcessPath;
        if (exe is null) return null;

        var large = new IntPtr[1];
        var small = new IntPtr[1];

        if (ExtractIconEx(exe, 0, large, small, 1) <= 0) return null;

        try
        {
            var handle = small[0] != IntPtr.Zero ? small[0] : large[0];
            if (handle == IntPtr.Zero) return null;

            // FromHandle does not take ownership, so clone before the handles below
            // are destroyed - otherwise the NotifyIcon ends up holding a freed icon.
            using var borrowed = System.Drawing.Icon.FromHandle(handle);
            return (System.Drawing.Icon)borrowed.Clone();
        }
        finally
        {
            if (large[0] != IntPtr.Zero) DestroyIcon(large[0]);
            if (small[0] != IntPtr.Zero) DestroyIcon(small[0]);
        }
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
        _tray.Visible = false;
    }
}
