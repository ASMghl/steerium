using System.IO;
using System.Windows;
using Steerium;

namespace SteeriumUI;

public partial class App : Application
{
    public static UiSettings Settings { get; private set; } = new();
    public static string ConfigPath { get; private set; } = "config.json";
    public static string ProfilesPath { get; private set; } = "profiles.json";

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // No console is attached to a WinExe, so the receiver's console writes
        // would be thrown away at best. Route its log to the window instead.
        Ui.ConsoleQuiet = true;

        var dataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Steerium");
        Directory.CreateDirectory(dataDir);

        // A standard install puts the app in Program Files, which a non-admin
        // session cannot write back into - every Save() was failing silently there
        // (config.json's own Save surfaces the error in the log; ui.json's did not,
        // which is what made every preference look like it "reset on relaunch").
        // LocalApplicationData is always writable by the user running the app.
        ConfigPath = MigrateToWritableLocation(Path.Combine(AppContext.BaseDirectory, "config.json"),
            Path.Combine(dataDir, "config.json"));
        Settings = UiSettings.Load(MigrateToWritableLocation(Path.Combine(AppContext.BaseDirectory, "ui.json"),
            Path.Combine(dataDir, "ui.json")));
        ProfilesPath = Path.Combine(dataDir, "profiles.json");

        ThemeManager.Apply(Settings.Theme);

        if (Settings.ShowSplash)
        {
            var splash = new SplashWindow();
            splash.Show();

            // Long enough to read the wordmark, short enough not to be in the way.
            // Awaited rather than slept so the splash actually renders and animates.
            await Task.Delay(Motion.Enabled ? 1250 : 600);
            splash.Close();
        }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    /// <summary>
    /// Returns <paramref name="newPath"/>, first copying <paramref name="oldPath"/>
    /// there if the new location does not have a file of its own yet - so a machine
    /// that already has a working config.json (written by the installer at elevated
    /// install time, with a real adbPath and driver-detected output backend) keeps
    /// it instead of silently starting over with defaults.
    /// </summary>
    private static string MigrateToWritableLocation(string oldPath, string newPath)
    {
        if (!File.Exists(newPath) && File.Exists(oldPath))
        {
            try { File.Copy(oldPath, newPath); }
            catch { /* newPath simply gets created fresh on first Save() instead */ }
        }

        return newPath;
    }
}
