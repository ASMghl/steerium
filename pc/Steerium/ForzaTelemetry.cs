using System.Net;
using System.Net.Sockets;

namespace Steerium;

/// <summary>
/// Listens to Forza's "Data Out" UDP telemetry, purely to learn how fast the car
/// is going.
///
/// Speed is read as the magnitude of the velocity vector at bytes 32/36/40 rather
/// than from the Dash format's own Speed field at 244. Velocity sits in the base
/// "Sled" block that every Forza layout shares, so this works across FM7, FH4 and
/// FH5 and does not break when a title appends fields or shifts the tail.
/// </summary>
public sealed class ForzaTelemetry : IDisposable
{
    private readonly UdpClient _client;
    private readonly Thread _thread;
    private readonly object _sync = new();

    private volatile bool _alive = true;
    private ForzaFrame _frame = ForzaFrame.Empty;
    private long _lastPacketTicks;
    private long _packets;

    private ForzaTelemetry(UdpClient client)
    {
        _client = client;
        _thread = new Thread(ReadLoop) { IsBackground = true, Name = "forza-telemetry" };
        _thread.Start();
    }

    public static ForzaTelemetry Listen(int port)
    {
        var client = new UdpClient(new IPEndPoint(IPAddress.Any, port));
        return new ForzaTelemetry(client);
    }

    public long Packets => Interlocked.Read(ref _packets);

    /// <summary>True when a packet arrived recently enough to trust.</summary>
    public bool Active
    {
        get
        {
            var last = Interlocked.Read(ref _lastPacketTicks);
            if (last == 0) return false;
            return (DateTime.UtcNow.Ticks - last) < TimeSpan.TicksPerSecond * 2;
        }
    }

    public ForzaFrame Frame
    {
        get { lock (_sync) return _frame; }
    }

    public bool RaceOn => Frame.RaceOn;

    public double SpeedKph => Frame.SpeedKph;

    private void ReadLoop()
    {
        var any = new IPEndPoint(IPAddress.Any, 0);

        while (_alive)
        {
            try
            {
                var datagram = _client.Receive(ref any);
                if (!TryParse(datagram, out var parsed)) continue;

                lock (_sync) _frame = parsed;

                Interlocked.Increment(ref _packets);
                Interlocked.Exchange(ref _lastPacketTicks, DateTime.UtcNow.Ticks);
            }
            catch (SocketException)
            {
                if (!_alive) break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
        }
    }

    /// <summary>
    /// Pulls the fields we use out of a Forza Data Out datagram.
    ///
    /// Offsets, all within the shared Sled block:
    ///   0   IsRaceOn            8   EngineMaxRpm      16  CurrentEngineRpm
    ///   32  Velocity X/Y/Z      116 WheelOnRumbleStrip x4
    ///   148 SurfaceRumble x4    180 TyreCombinedSlip x4
    ///
    /// Only speed needs the first 44 bytes; the haptic fields are read when the
    /// datagram is long enough and left at zero otherwise, so a truncated or
    /// unfamiliar layout degrades rather than being rejected outright.
    /// </summary>
    internal static bool TryParse(byte[] datagram, out ForzaFrame frame)
    {
        frame = ForzaFrame.Empty;

        if (datagram is null || datagram.Length < 44) return false;

        var raceOn = BitConverter.ToInt32(datagram, 0) != 0;

        var vx = BitConverter.ToSingle(datagram, 32);
        var vy = BitConverter.ToSingle(datagram, 36);
        var vz = BitConverter.ToSingle(datagram, 40);

        if (!Finite(vx) || !Finite(vy) || !Finite(vz)) return false;

        var speed = Math.Sqrt((double)vx * vx + (double)vy * vy + (double)vz * vz);

        // 200 m/s is 720 km/h - past anything drivable, so treat it as a bad frame
        // rather than letting garbage drive the compensation.
        if (speed > 200.0) return false;

        double rpmFraction = 0, maxSlip = 0, maxSurface = 0;
        var onStrip = false;

        if (datagram.Length >= 232)
        {
            var maxRpm = BitConverter.ToSingle(datagram, 8);
            var rpm = BitConverter.ToSingle(datagram, 16);
            if (Finite(maxRpm) && Finite(rpm) && maxRpm > 1f)
            {
                rpmFraction = Math.Clamp(rpm / maxRpm, 0.0, 1.0);
            }

            maxSurface = MaxOfFour(datagram, 148);
            maxSlip = MaxOfFour(datagram, 180);

            for (var i = 0; i < 4; i++)
            {
                var strip = BitConverter.ToSingle(datagram, 116 + i * 4);
                if (Finite(strip) && strip > 0.1f) onStrip = true;
            }
        }

        frame = new ForzaFrame(raceOn, speed, rpmFraction, maxSlip, maxSurface, onStrip);
        return true;
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    /// <summary>Largest of four consecutive per-wheel floats, ignoring bad values.</summary>
    private static double MaxOfFour(byte[] datagram, int offset)
    {
        var largest = 0.0;
        for (var i = 0; i < 4; i++)
        {
            var value = BitConverter.ToSingle(datagram, offset + i * 4);
            if (Finite(value) && value > largest) largest = value;
        }
        return largest;
    }

    public void Dispose()
    {
        _alive = false;
        try { _client.Close(); } catch { }
        _thread.Join(500);
        _client.Dispose();
    }
}
