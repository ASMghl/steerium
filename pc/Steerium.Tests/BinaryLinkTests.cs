using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Steerium;
using Xunit;

namespace Steerium.Tests;

/// <summary>
/// The v6 path end to end over a real socket: the PC announces itself, the phone
/// upgrades from JSON to binary mid-stream, and everything keeps working across
/// the switch.
///
/// <para>
/// <see cref="FrameTests"/> covers the codec and the framing reader in isolation.
/// What it cannot show is that the hello actually reaches the phone in time to
/// matter, or that a connection which changes format halfway through does not
/// drop a sample - both of which only exist once there is a socket involved.
/// </para>
/// </summary>
public class BinaryLinkTests
{
    /// <summary>
    /// A phone that starts on JSON and switches to binary the moment it sees the
    /// PC's hello, exactly as the real app does.
    /// </summary>
    private sealed class UpgradingPhone : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cancel = new();

        public int Port { get; }

        /// <summary>Set once the hello arrives, so tests can wait on the switch.</summary>
        public volatile bool SawHello;

        /// <summary>Counts what actually went out, per format.</summary>
        public int JsonSent;
        public int BinarySent;

        public UpgradingPhone()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _ = Task.Run(PumpAsync);
        }

        private async Task PumpAsync()
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(_cancel.Token);
                client.NoDelay = true;
                var stream = client.GetStream();

                var reader = new StreamReader(stream);
                _ = Task.Run(async () =>
                {
                    try
                    {
                        while (!_cancel.IsCancellationRequested)
                        {
                            var line = await reader.ReadLineAsync();
                            if (line is null) break;
                            if (line.Contains("\"hello\"")) SawHello = true;
                        }
                    }
                    catch { }
                });

                var buf = new byte[Frame.Size];
                for (var i = 1; !_cancel.IsCancellationRequested; i++)
                {
                    if (SawHello)
                    {
                        WriteFrame(buf, recenter: i);
                        await stream.WriteAsync(buf, _cancel.Token);
                        Interlocked.Increment(ref BinarySent);
                    }
                    else
                    {
                        var line = $"{{\"v\":5,\"t\":{i},\"x\":0,\"y\":0,\"z\":0,\"w\":1," +
                                   $"\"th\":0,\"br\":0,\"btn\":0,\"rc\":{i},\"rng\":900,\"cz\":0}}\n";
                        await stream.WriteAsync(System.Text.Encoding.ASCII.GetBytes(line), _cancel.Token);
                        Interlocked.Increment(ref JsonSent);
                    }

                    await stream.FlushAsync(_cancel.Token);
                    await Task.Delay(4, _cancel.Token);
                }
            }
            catch
            {
                // Cancelled or the receiver hung up; both are normal here.
            }
        }

        public void Dispose()
        {
            _cancel.Cancel();
            _listener.Stop();
            _cancel.Dispose();
        }
    }

    private static void WriteFrame(byte[] b, int recenter)
    {
        Array.Clear(b);
        b[0] = Frame.Sync0;
        b[1] = Frame.Sync1;
        b[2] = Frame.Version;
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(14), 32767);   // w = 1
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(24), (ushort)recenter);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(28), 900);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(30), (ushort)Frame.Checksum(b));
    }

    private static bool WaitFor(Func<bool> condition, int timeoutMs = 4000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (condition()) return true;
            Thread.Sleep(10);
        }
        return false;
    }

    [Fact]
    public void The_phone_is_told_to_upgrade_and_the_link_follows()
    {
        using var phone = new UpgradingPhone();
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => phone.SawHello), "the phone never received the hello");
        Assert.True(WaitFor(() => link.Binary), "the link never saw a binary frame");
        Assert.Equal(Frame.Version, link.ProtocolVersion);
    }

    [Fact]
    public void Samples_keep_arriving_across_the_format_switch()
    {
        using var phone = new UpgradingPhone();
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.Binary), "never switched to binary");
        Assert.True(WaitFor(() => phone.BinarySent > 20), "not enough binary frames were sent");

        Assert.True(link.TryGetLatest(out var sample, out var count));

        // Every frame the phone sent should have been decoded. A little slack for
        // the one in flight when we looked.
        Assert.True(count >= phone.JsonSent + phone.BinarySent - 2,
            $"decoded {count} of {phone.JsonSent + phone.BinarySent} sent");

        Assert.Equal(0, link.MalformedLines);
        Assert.Equal(900, sample.RangeDegrees);
        Assert.True(sample.Recenter > 0);
    }

    [Fact]
    public void The_link_stays_alive_and_reports_a_rate_on_the_binary_path()
    {
        using var phone = new UpgradingPhone();
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.Binary));
        Assert.True(WaitFor(() => link.Hz > 0, 4000), "no rate was ever computed");
        Assert.True(link.Alive);
        Assert.InRange(link.Hz, 20.0, 400.0);
    }
}
