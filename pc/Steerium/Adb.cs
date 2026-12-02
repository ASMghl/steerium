using System.Diagnostics;

namespace Steerium;

public sealed class Adb
{
    private readonly string _exe;

    public Adb(string configuredPath) => _exe = Resolve(configuredPath);

    public string ExecutablePath => _exe;

    public string DeviceSerial { get; private set; } = "";

    /// <summary>
    /// Local port wired to the phone's abstract socket, or null if that forward
    /// could not be set up. Try this one first: it skips the phone's TCP stack.
    /// </summary>
    public int? AbstractPort { get; private set; }

    /// <summary>Local port wired to the phone's TCP listener. The fallback.</summary>
    public int? TcpPort { get; private set; }

    /// <summary>Must match SteeringService.LOCAL_SOCKET in the phone app.</summary>
    public const string LocalSocketName = "steerium";

    public bool EnsureForward(int pcPort, int phonePort, out string error)
    {
        error = "";

        var version = Run("version");
        if (version.Failed)
        {
            error = $"could not run adb ('{_exe}'). Install Android platform-tools and put adb.exe on PATH, " +
                    $"or set \"adbPath\" in config.json.\n       {version.Detail}";
            return false;
        }

        Run("start-server");

        var devices = Run("devices");
        if (devices.Failed)
        {
            error = $"'adb devices' failed.\n       {devices.Detail}";
            return false;
        }

        if (!TryPickDevice(devices.StdOut, out var serial, out var deviceError))
        {
            error = deviceError;
            return false;
        }

        DeviceSerial = serial;

        // Two forwards, not one, because `adb forward` reports success as soon as
        // it registers the mapping - it never checks that anything is listening on
        // the far end. A phone running an older build has no abstract socket, and
        // the only way to find that out is to try connecting. So both are set up
        // and the caller picks per attempt: no state, no guessing wrong.
        //
        // The abstract socket is worth this trouble. `adb forward tcp:N tcp:N` puts
        // the PC's bytes through the phone's whole loopback TCP stack - handshake,
        // congestion control, Nagle, socket buffers - to reach a process on the same
        // device, over a cable that is already reliable and ordered. Forwarding to
        // localabstract: hands adbd the app's Unix socket and skips all of it.
        var abstractForward = Run($"-s {serial} forward tcp:{pcPort} localabstract:{LocalSocketName}");
        AbstractPort = abstractForward.Failed ? null : pcPort;

        var fallbackPort = pcPort + 1;
        var tcpForward = Run($"-s {serial} forward tcp:{fallbackPort} tcp:{phonePort}");
        TcpPort = tcpForward.Failed ? null : fallbackPort;

        if (AbstractPort is null && TcpPort is null)
        {
            error = $"'adb forward' failed for both tcp:{pcPort} and tcp:{fallbackPort}."
                  + "\n       " + tcpForward.Detail;
            return false;
        }

        return true;
    }

    private static bool TryPickDevice(string devicesOutput, out string serial, out string error)
    {
        serial = "";
        error = "";

        var ready = new List<string>();
        var unauthorized = new List<string>();
        var offline = new List<string>();

        foreach (var raw in devicesOutput.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase)) continue;
            if (line.StartsWith('*')) continue;

            var parts = line.Split(['\t', ' '], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;

            switch (parts[1])
            {
                case "device": ready.Add(parts[0]); break;
                case "unauthorized": unauthorized.Add(parts[0]); break;
                case "offline": offline.Add(parts[0]); break;
            }
        }

        if (ready.Count > 0)
        {
            serial = ready[0];
            return true;
        }

        if (unauthorized.Count > 0)
        {
            error = $"device {unauthorized[0]} is unauthorized. Unlock the phone and accept the " +
                    "'Allow USB debugging?' prompt (tick 'Always allow from this computer').";
            return false;
        }

        if (offline.Count > 0)
        {
            error = $"device {offline[0]} is offline. Unplug and replug the cable, then retry.";
            return false;
        }

        error = "no device found. Check that: the phone is plugged in with a data-capable USB cable, " +
                "Developer options -> USB debugging is enabled, and the USB mode is File transfer / MTP " +
                "rather than Charging only.";
        return false;
    }

    private ProcResult Run(string arguments, int timeoutMs = 15000)
    {
        var psi = new ProcessStartInfo
        {
            FileName = _exe,
            Arguments = arguments,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        try
        {
            using var process = Process.Start(psi);
            if (process is null) return new ProcResult(-1, "", "process did not start");

            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();

            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(true); } catch { }
                return new ProcResult(-1, stdout, $"adb {arguments} timed out after {timeoutMs} ms");
            }

            return new ProcResult(process.ExitCode, stdout, stderr);
        }
        catch (Exception ex)
        {
            return new ProcResult(-1, "", ex.Message);
        }
    }

    private static string Resolve(string configured)
    {
        if (!string.IsNullOrWhiteSpace(configured))
            return configured;

        foreach (var candidate in Candidates())
        {
            if (!string.IsNullOrWhiteSpace(candidate) && File.Exists(candidate))
                return candidate;
        }

        return "adb";
    }

    private static IEnumerable<string> Candidates()
    {
        yield return Path.Combine(AppContext.BaseDirectory, "adb.exe");
        yield return Path.Combine(AppContext.BaseDirectory, "platform-tools", "adb.exe");

        foreach (var variable in new[] { "ANDROID_HOME", "ANDROID_SDK_ROOT" })
        {
            var root = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(root))
                yield return Path.Combine(root, "platform-tools", "adb.exe");
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return Path.Combine(localAppData, "Android", "Sdk", "platform-tools", "adb.exe");
        yield return Path.Combine(localAppData, "Programs", "scrcpy", "adb.exe");

        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        yield return Path.Combine(programFilesX86, "Android", "android-sdk", "platform-tools", "adb.exe");
    }

    private readonly record struct ProcResult(int ExitCode, string StdOut, string StdErr)
    {
        public bool Failed => ExitCode != 0;

        public string Detail
        {
            get
            {
                var text = string.IsNullOrWhiteSpace(StdErr) ? StdOut : StdErr;
                return text.Trim().Replace("\n", "\n       ");
            }
        }
    }
}
