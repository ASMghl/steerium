using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Steerium;

public readonly record struct Quat(double X, double Y, double Z, double W);

/// <summary>
/// One frame from the phone.
///
/// <paramref name="Buttons"/> is a held bitmask in <see cref="PadButtons"/> layout.
/// <paramref name="Recenter"/> and <paramref name="CruiseToggle"/> stay monotonic
/// counters because they are discrete actions rather than held state, so each one
/// must survive a dropped packet.
/// </summary>
public readonly record struct Sample(
    Quat Rotation,
    double Throttle,
    double Brake,
    int Buttons,
    int Recenter,
    double RangeDegrees = 0,
    int CruiseToggle = 0)
{
    public static Sample Neutral => new(new Quat(0, 0, 0, 1), 0, 0, 0, 0);
}

/// <summary>
/// The stream of samples from the phone, over whichever transport carried it.
///
/// <para>
/// This owns no socket type of its own: the samples arrive as a
/// <see cref="NetworkStream"/>, and past the constructor nothing here cares how
/// that stream was opened.
/// </para>
/// </summary>
public sealed class SensorLink : IDisposable
{
    private readonly IDisposable _owner;
    private readonly FrameReader _reader;
    private readonly StreamWriter _writer;
    private readonly Thread _thread;
    private readonly object _sync = new();
    private readonly object _writeLock = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    private Sample _latest = Sample.Neutral;
    private long _count;
    private double _lastSampleMs;
    private double _hz;
    private int _rateCount;
    private double _rateStartMs;

    private volatile bool _alive = true;

    private SensorLink(Stream stream, IDisposable owner, string description)
    {
        _owner = owner;
        Description = description;
        _reader = new FrameReader(stream);
        _writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true, NewLine = "\n" };

        _thread = new Thread(ReadLoop)
        {
            IsBackground = true,
            Name = "sensor-read",

            // Steering feel is a latency game and this thread is the whole input
            // path. Being descheduled behind background work shows up directly as
            // jitter at the wheel.
            Priority = ThreadPriority.Highest
        };
        _thread.Start();

        // Tells the phone we understand protocol 6, which is its cue to switch from
        // JSON lines to binary frames. An older PC build never sends this, so a new
        // phone paired with one stays on JSON and still works.
        Send($"{{\"hello\":{Frame.Version}}}");
    }

    /// <summary>How this link is carried, for the status line.</summary>
    public string Description { get; }

    /// <summary>
    /// Writes a line back up to the phone. Reads and writes use independent paths
    /// on a network stream, so this is safe alongside ReadLoop.
    /// </summary>
    public void Send(string line)
    {
        if (!_alive) return;
        try
        {
            lock (_writeLock) _writer.WriteLine(line);
        }
        catch
        {
            // The phone hung up mid-write; ReadLoop will notice and close us down.
        }
    }

    public AutoResetEvent SampleReady { get; } = new(false);

    public bool Alive => _alive;

    public string? LastLine => _reader.LastJsonLine;

    public long MalformedLines => _reader.Malformed;

    /// <summary>Protocol version last seen. 1 means an old phone app with no pedals.</summary>
    public int ProtocolVersion { get; private set; } = 1;

    /// <summary>True once a binary frame has arrived, so the UI can say so.</summary>
    public bool Binary { get; private set; }

    public double Hz
    {
        get { lock (_sync) return _hz; }
    }

    public double MillisSinceLastSample
    {
        get { lock (_sync) return _clock.Elapsed.TotalMilliseconds - _lastSampleMs; }
    }

    public static SensorLink Connect(string host, int port, int timeoutMs)
    {
        var client = new TcpClient();
        try
        {
            var connecting = client.ConnectAsync(host, port);
            if (!connecting.Wait(timeoutMs))
                throw new IOException($"no response within {timeoutMs} ms");

            connecting.GetAwaiter().GetResult();
            client.NoDelay = true;
            client.ReceiveTimeout = 5000;
            return new SensorLink(client.GetStream(), client, $"{host}:{port}");
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    /// <summary>Wraps a stream someone else opened.</summary>
    public static SensorLink FromStream(Stream stream, IDisposable owner, string description) =>
        new(stream, owner, description);

    public bool TryGetLatest(out Sample sample, out long count)
    {
        lock (_sync)
        {
            sample = _latest;
            count = _count;
        }
        return count > 0;
    }

    private void ReadLoop()
    {
        try
        {
            while (_alive)
            {
                if (!_reader.TryReadSample(out var sample, out var version)) break;

                ProtocolVersion = version;
                if (version >= Frame.Version) Binary = true;

                lock (_sync)
                {
                    _latest = sample;
                    _count++;

                    var now = _clock.Elapsed.TotalMilliseconds;
                    _lastSampleMs = now;
                    _rateCount++;

                    if (now - _rateStartMs >= 1000.0)
                    {
                        _hz = _rateCount * 1000.0 / (now - _rateStartMs);
                        _rateStartMs = now;
                        _rateCount = 0;
                    }
                }

                SampleReady.Set();
            }
        }
        catch
        {
            // Socket closed, timed out, or torn down during shutdown.
        }
        finally
        {
            _alive = false;
            SampleReady.Set();
        }
    }

    /// <summary>The v5 JSON line format, kept so an older phone app still works.</summary>
    internal static bool TryParseJson(string line, out Sample sample, out int version)
    {
        sample = default;
        version = 1;

        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;

            var rotation = new Quat(
                root.GetProperty("x").GetDouble(),
                root.GetProperty("y").GetDouble(),
                root.GetProperty("z").GetDouble(),
                root.GetProperty("w").GetDouble());

            version = ReadInt(root, "v", 1);

            sample = new Sample(
                rotation,
                ReadDouble(root, "th"),
                ReadDouble(root, "br"),
                ReadInt(root, "btn", 0),
                ReadInt(root, "rc", 0),
                ReadDouble(root, "rng"),
                ReadInt(root, "cz", 0));

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static double ReadDouble(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : 0.0;

    private static int ReadInt(JsonElement element, string name, int fallback) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : fallback;

    public void Dispose()
    {
        _alive = false;
        try { _owner.Dispose(); } catch { }
        SampleReady.Set();
        _thread.Join(500);
        SampleReady.Dispose();
    }
}
