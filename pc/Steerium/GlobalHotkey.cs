using System.Runtime.InteropServices;

namespace Steerium;

/// <summary>
/// A system-wide hotkey, so recentering works while the game has focus.
/// RegisterHotKey with a null window posts WM_HOTKEY to the registering thread's
/// message queue, so the whole thing lives on one dedicated thread.
/// </summary>
public sealed class GlobalHotkey : IDisposable
{
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;
    private const uint ModNoRepeat = 0x4000;

    private const uint WmQuit = 0x0012;
    private const uint WmHotkey = 0x0312;

    private const int HotkeyId = 0xB0B;

    private readonly Thread _thread;
    private readonly Action _onPressed;
    private readonly ManualResetEventSlim _ready = new(false);

    private uint _threadId;
    private string? _registrationError;
    private volatile bool _running = true;

    private GlobalHotkey(uint modifiers, uint virtualKey, Action onPressed)
    {
        _onPressed = onPressed;
        _thread = new Thread(() => Pump(modifiers, virtualKey))
        {
            IsBackground = true,
            Name = "hotkey-pump"
        };
        _thread.Start();
        _ready.Wait(2000);
    }

    public static GlobalHotkey? TryRegister(string spec, Action onPressed, out string? error)
    {
        if (!TryParse(spec, out var modifiers, out var virtualKey, out error))
            return null;

        var hotkey = new GlobalHotkey(modifiers, virtualKey, onPressed);
        if (hotkey._registrationError is null) return hotkey;

        error = hotkey._registrationError;
        hotkey.Dispose();
        return null;
    }

    private void Pump(uint modifiers, uint virtualKey)
    {
        _threadId = GetCurrentThreadId();

        if (!RegisterHotKey(IntPtr.Zero, HotkeyId, modifiers | ModNoRepeat, virtualKey))
        {
            var code = Marshal.GetLastWin32Error();
            _registrationError = code == 1409
                ? "another application already owns that key combination"
                : $"RegisterHotKey failed (Win32 error {code})";
            _ready.Set();
            return;
        }

        _ready.Set();

        while (_running && GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            if (msg.Message != WmHotkey) continue;

            try { _onPressed(); }
            catch { }
        }

        UnregisterHotKey(IntPtr.Zero, HotkeyId);
    }

    private static bool TryParse(string spec, out uint modifiers, out uint virtualKey, out string? error)
    {
        modifiers = 0;
        virtualKey = 0;
        error = null;

        var parts = spec.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            error = $"'{spec}' is not a valid hotkey";
            return false;
        }

        for (var i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= ModControl; break;
                case "alt": modifiers |= ModAlt; break;
                case "shift": modifiers |= ModShift; break;
                case "win" or "windows": modifiers |= ModWin; break;
                default:
                    error = $"unknown modifier '{parts[i]}' in '{spec}'";
                    return false;
            }
        }

        var key = parts[^1].ToUpperInvariant();

        if (key.Length == 1 && (char.IsAsciiLetter(key[0]) || char.IsAsciiDigit(key[0])))
        {
            virtualKey = key[0];
            return true;
        }

        if (key.Length >= 2 && key[0] == 'F' && int.TryParse(key[1..], out var fn) && fn is >= 1 and <= 24)
        {
            virtualKey = (uint)(0x70 + fn - 1);
            return true;
        }

        error = $"unsupported key '{parts[^1]}' in '{spec}' (use a letter, digit, or F1-F24)";
        return false;
    }

    public void Dispose()
    {
        _running = false;
        if (_threadId != 0) PostThreadMessage(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(500);
        _ready.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern int GetMessage(out Msg lpMsg, IntPtr hWnd, uint filterMin, uint filterMax);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
