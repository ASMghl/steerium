using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Steerium;

namespace Steerium.Tests;

/// <summary>
/// Drives the real receiver against a stand-in phone over a real loopback socket.
/// Covers everything between the wire and the pad values except ViGEm itself.
/// </summary>
public class ReceiverIntegrationTests
{
    private sealed class FakePhone : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cancel = new();
        private readonly Task _pump;

        public int Port { get; }

        /// <summary>Called per frame with the frame index; returns the JSON line to send.</summary>
        public Func<int, string> Frame { get; set; } = _ => Line(0, 0, 0, 1);

        /// <summary>Lines the PC sent back down the socket, e.g. rumble.</summary>
        public System.Collections.Concurrent.ConcurrentQueue<string> Inbound { get; } = new();

        public IReadOnlyList<string> Received => Inbound.ToArray();

        public FakePhone()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _pump = Task.Run(PumpAsync);
        }

        private async Task PumpAsync()
        {
            try
            {
                using var client = await _listener.AcceptTcpClientAsync(_cancel.Token);
                var stream = client.GetStream();
                await using var writer = new StreamWriter(stream) { AutoFlush = true };

                // Mirror the real phone: a second thread drains whatever the PC
                // sends back, so the reverse channel can be asserted on.
                var reader = new StreamReader(stream);
                _ = Task.Run(async () =>
                {
                    try
                    {
                        while (!_cancel.IsCancellationRequested)
                        {
                            var line = await reader.ReadLineAsync();
                            if (line is null) break;
                            Inbound.Enqueue(line);
                        }
                    }
                    catch { }
                });

                for (var i = 0; !_cancel.IsCancellationRequested; i++)
                {
                    await writer.WriteLineAsync(Frame(i));
                    await Task.Delay(5, _cancel.Token);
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
            try { _listener.Stop(); } catch { }
            try { _pump.Wait(2000); } catch { }
            _cancel.Dispose();
        }
    }

    private static string Line(
        double x, double y, double z, double w,
        double throttle = 0, double brake = 0,
        int buttons = 0, int recenter = 0, int range = 0) =>
        string.Format(
            CultureInfo.InvariantCulture,
            "{{\"v\":4,\"t\":0,\"x\":{0:F6},\"y\":{1:F6},\"z\":{2:F6},\"w\":{3:F6}," +
            "\"th\":{4:F3},\"br\":{5:F3},\"btn\":{6},\"rc\":{7},\"rng\":{8}}}",
            x, y, z, w, throttle, brake, buttons, recenter, range);

    private static string SpinZ(double degrees, double throttle = 0, double brake = 0,
                                int buttons = 0, int recenter = 0, int range = 0)
    {
        var half = degrees * Math.PI / 360.0;
        return Line(0, 0, Math.Sin(half), Math.Cos(half), throttle, brake, buttons, recenter, range);
    }

    private static bool WaitFor(Func<bool> condition, int timeoutMs = 5000)
    {
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return true;
            Thread.Sleep(10);
        }
        return condition();
    }

    // ---------------------------------------------------------------------------

    [Fact]
    public void Connects_and_receives_a_live_stream()
    {
        using var phone = new FakePhone();
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.TryGetLatest(out _, out var n) && n > 20),
            "expected at least 20 frames within the timeout");

        Assert.True(link.Alive);
        Assert.Equal(0, link.MalformedLines);
        Assert.Equal(4, link.ProtocolVersion);
    }

    [Fact]
    public void The_phones_steering_range_arrives_and_drives_the_pipeline()
    {
        // 1:1 steering is the phone telling the PC its lock-to-lock range.
        using var phone = new FakePhone { Frame = _ => SpinZ(0, range: 360) };
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.TryGetLatest(out _, out var n) && n > 5));
        link.TryGetLatest(out var sample, out _);
        Assert.Equal(360.0, sample.RangeDegrees, 3);

        // Pinned to the legacy axis: this test is about range plumbing, and
        // SpinZ's identity-based rotation is gravityRoll's singularity (device Z
        // parallel to gravity), not a meaningful input for the default axis.
        var config = new SteeringConfig
        {
            Smoothing = 1.0, Invert = false, RangeDegrees = 40, SteeringAxis = "twistZ"
        };
        var pipeline = new SteeringPipeline(config) { RangeOverride = sample.RangeDegrees };

        pipeline.Update(sample);
        pipeline.Update(new Sample(
            new Quat(0, 0, Math.Sin(90 * Math.PI / 360.0), Math.Cos(90 * Math.PI / 360.0)), 0, 0, 0, 0, 360));

        // 360 lock-to-lock is 180 each way, so 90 degrees is half lock - and the
        // phone's range wins over the config's own 40.
        Assert.Equal(0.5, pipeline.Output, 3);
    }

    [Fact]
    public void The_link_can_send_back_to_the_phone()
    {
        using var phone = new FakePhone();
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.TryGetLatest(out _, out var n) && n > 3));

        link.Send("{\"r\":[200,80]}");
        Assert.True(WaitFor(() => phone.Received.Any(l => l.Contains("\"r\":")), 3000),
            "the phone saw nothing come back");
        Assert.Contains(phone.Received, l => l.Contains("\"r\":[200,80]"));
    }

    /// <summary>
    /// The hello is what makes the phone switch from JSON to binary frames, so it
    /// has to go out on its own without waiting for a rumble update to carry it.
    /// </summary>
    [Fact]
    public void The_link_announces_its_protocol_on_connect()
    {
        using var phone = new FakePhone();
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => phone.Received.Count > 0, 3000), "no hello was sent");
        Assert.Contains($"\"hello\":{Frame.Version}", phone.Received[0]);
    }

    [Fact]
    public void Reports_a_sensible_sample_rate()
    {
        using var phone = new FakePhone();
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.Hz > 0, 4000), "no rate was ever computed");
        Assert.InRange(link.Hz, 20.0, 400.0);
    }

    [Fact]
    public void Pedal_values_arrive_intact()
    {
        using var phone = new FakePhone { Frame = _ => SpinZ(0, throttle: 0.6, brake: 0.4) };
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.TryGetLatest(out _, out var n) && n > 5));
        link.TryGetLatest(out var sample, out _);

        Assert.Equal(0.6, sample.Throttle, 3);
        Assert.Equal(0.4, sample.Brake, 3);
    }

    [Fact]
    public void End_to_end_a_turned_phone_produces_a_steering_value()
    {
        // Lock-to-lock, so 150 gives 75 degrees of full lock each way. Pinned to the
        // legacy axis: SpinZ's identity-based rotation is gravityRoll's singularity
        // (device Z parallel to gravity), and this test is about the wiring from
        // phone bytes to pad output, not axis selection.
        var config = new SteeringConfig
        {
            Smoothing = 1.0,
            PedalSmoothing = 1.0,
            Invert = false,
            RangeDegrees = 150,
            DeadzoneDegrees = 1,
            SteeringAxis = "twistZ"
        };
        var pipeline = new SteeringPipeline(config);

        // Straight ahead first, so the reference is captured at zero.
        using var phone = new FakePhone { Frame = _ => SpinZ(0) };
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.TryGetLatest(out _, out var n) && n > 5));
        link.TryGetLatest(out var straight, out _);
        pipeline.Update(straight);
        Assert.Equal(0.0, pipeline.Output, 3);

        // Now turn to half of the default 75 degree range.
        phone.Frame = _ => SpinZ(38, throttle: 1.0);
        Assert.True(WaitFor(() =>
        {
            link.TryGetLatest(out var s, out _);
            return Math.Abs(s.Rotation.Z) > 0.01;
        }));

        link.TryGetLatest(out var turned, out _);
        pipeline.Update(turned);

        Assert.InRange(pipeline.Output, 0.45, 0.55);
        Assert.InRange(pipeline.Throttle, 0.95, 1.0);
    }

    [Fact]
    public void A_button_held_on_the_phone_reaches_the_pad_state()
    {
        using var phone = new FakePhone
        {
            Frame = _ => SpinZ(0, buttons: PadButtons.GearUp | PadButtons.A)
        };
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.TryGetLatest(out _, out var n) && n > 5));
        link.TryGetLatest(out var sample, out _);

        var latch = new ButtonLatch();
        var held = latch.Apply(sample.Buttons, Environment.TickCount64, 60);

        Assert.True((held & PadButtons.GearUp) != 0);
        Assert.True((held & PadButtons.A) != 0);
        Assert.True((held & PadButtons.B) == 0);
    }

    [Fact]
    public void A_brief_tap_survives_the_minimum_hold()
    {
        // Pressed for only a handful of frames, then released.
        using var phone = new FakePhone
        {
            Frame = i => SpinZ(0, buttons: (i > 30 && i < 34) ? PadButtons.Y : 0)
        };
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        var latch = new ButtonLatch();
        var sawY = false;
        var clock = Stopwatch.StartNew();
        long processed = 0;

        while (clock.ElapsedMilliseconds < 4000)
        {
            link.SampleReady.WaitOne(20);
            if (!link.TryGetLatest(out var sample, out var count) || count == processed) continue;
            processed = count;

            if ((latch.Apply(sample.Buttons, Environment.TickCount64, 60) & PadButtons.Y) != 0) sawY = true;
            if (processed > 120) break;
        }

        Assert.True(sawY, "a short press should still have reached the pad");
    }

    [Fact]
    public void The_receiver_notices_when_the_phone_goes_away()
    {
        var phone = new FakePhone();
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.TryGetLatest(out _, out var n) && n > 5));
        Assert.True(link.Alive);

        phone.Dispose();

        Assert.True(WaitFor(() => !link.Alive, 8000), "link should have gone dead after the phone hung up");
    }

    [Fact]
    public void Stale_data_is_detectable_so_the_stick_can_be_centred()
    {
        var phone = new FakePhone();
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.TryGetLatest(out _, out var n) && n > 5));
        Assert.True(link.MillisSinceLastSample < 400);

        phone.Dispose();

        Assert.True(WaitFor(() => link.MillisSinceLastSample > 400, 5000),
            "the watchdog should see the stream go stale");
    }

    [Fact]
    public void Garbage_on_the_wire_is_skipped_without_killing_the_stream()
    {
        using var phone = new FakePhone { Frame = i => i % 5 == 0 ? "<<not json>>" : SpinZ(0) };
        using var link = SensorLink.Connect("127.0.0.1", phone.Port, 3000);

        Assert.True(WaitFor(() => link.TryGetLatest(out _, out var n) && n > 20));

        Assert.True(link.Alive);
        Assert.True(link.MalformedLines > 0, "the bad lines should have been counted");
    }

    [Fact]
    public void Connecting_to_a_closed_port_fails_promptly()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var deadPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var clock = Stopwatch.StartNew();
        Assert.ThrowsAny<Exception>(() => SensorLink.Connect("127.0.0.1", deadPort, 3000));
        Assert.True(clock.ElapsedMilliseconds < 4000, "should not hang past the timeout");
    }
}
