using System.Buffers.Binary;
using System.Text;
using Steerium;
using Xunit;

namespace Steerium.Tests;

/// <summary>
/// The v6 binary framing, and the reader that has to cope with both formats.
///
/// <para>
/// The encoder these decode lives in Kotlin, so it cannot be exercised here
/// directly. <see cref="Encode"/> is a deliberate transcription of Frame.kt: if
/// the two ever drift, these tests are what notices.
/// </para>
/// </summary>
public class FrameTests
{
    /// <summary>Mirror of Frame.kt's encode, byte for byte.</summary>
    private static byte[] Encode(
        long timestampMs = 0,
        double qx = 0, double qy = 0, double qz = 0, double qw = 1,
        double throttle = 0, double brake = 0,
        int buttons = 0, int recenter = 0, int cruise = 0, int range = 900,
        bool corruptChecksum = false)
    {
        var b = new byte[Frame.Size];
        b[0] = Frame.Sync0;
        b[1] = Frame.Sync1;
        b[2] = Frame.Version;
        b[3] = 0;

        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), (uint)timestampMs);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(8), Quantise(qx));
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(10), Quantise(qy));
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(12), Quantise(qz));
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(14), Quantise(qw));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(16), Unit(throttle));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(18), Unit(brake));
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(20), (uint)buttons);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(24), (ushort)recenter);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(26), (ushort)cruise);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(28), (ushort)range);

        var sum = Frame.Checksum(b);
        if (corruptChecksum) sum ^= 0xFFFF;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(30), (ushort)sum);

        return b;
    }

    private static short Quantise(double v) => (short)Math.Clamp((int)(v * 32767f), -32767, 32767);
    private static ushort Unit(double v) => (ushort)Math.Clamp((int)(Math.Clamp(v, 0, 1) * 65535f), 0, 65535);

    private static string Json(
        double x = 0, double y = 0, double z = 0, double w = 1,
        double th = 0, double br = 0, int btn = 0, int rc = 0, int rng = 900, int cz = 0) =>
        $"{{\"v\":5,\"t\":1,\"x\":{x},\"y\":{y},\"z\":{z},\"w\":{w}," +
        $"\"th\":{th},\"br\":{br},\"btn\":{btn},\"rc\":{rc},\"rng\":{rng},\"cz\":{cz}}}";

    private static FrameReader ReaderOver(params byte[][] chunks)
    {
        var all = chunks.SelectMany(c => c).ToArray();
        return new FrameReader(new MemoryStream(all));
    }

    private static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);

    /// <summary>
    /// The same constant as GOLDEN in the phone suite's FrameTest.kt, produced by
    /// the real Kotlin encoder. This is the actual cross-check between the two
    /// hand-written implementations: everything else in this file tests the C#
    /// side against itself and would happily pass while the phone sent something
    /// entirely different.
    ///
    /// Sample: t=42, q=(0.1, -0.2, 0.3, 0.9), throttle 0.75, brake 0.25,
    /// buttons 0xA5, recenter 7, cruise 3, range 1080.
    /// </summary>
    private const string Golden = "535406002a000000cc0c67e666263273ffbfff3fa50000000700030038041408";

    private static byte[] FromHex(string hex) =>
        Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();

    [Fact]
    public void DecodesWhatThePhoneActuallyEncodes()
    {
        Assert.True(Frame.TryDecode(FromHex(Golden), out var s, out var version));

        Assert.Equal(Frame.Version, version);
        Assert.Equal(0.1, s.Rotation.X, 4);
        Assert.Equal(-0.2, s.Rotation.Y, 4);
        Assert.Equal(0.3, s.Rotation.Z, 4);
        Assert.Equal(0.9, s.Rotation.W, 4);
        Assert.Equal(0.75, s.Throttle, 4);
        Assert.Equal(0.25, s.Brake, 4);
        Assert.Equal(0xA5, s.Buttons);
        Assert.Equal(7, s.Recenter);
        Assert.Equal(3, s.CruiseToggle);
        Assert.Equal(1080, s.RangeDegrees);
    }

    /// <summary>Our own encoder must agree with the phone's, byte for byte.</summary>
    [Fact]
    public void LocalEncoderMatchesThePhone()
    {
        var mine = Encode(
            timestampMs: 42,
            qx: 0.1f, qy: -0.2f, qz: 0.3f, qw: 0.9f,
            throttle: 0.75f, brake: 0.25f,
            buttons: 0xA5, recenter: 7, cruise: 3, range: 1080);

        Assert.Equal(Golden, Convert.ToHexString(mine).ToLowerInvariant());
    }

    // ------------------------------------------------------------- decoding ----

    [Fact]
    public void DecodesEveryField()
    {
        var frame = Encode(
            qx: 0.1, qy: -0.2, qz: 0.3, qw: 0.9,
            throttle: 0.75, brake: 0.25,
            buttons: 0b1010_0101, recenter: 7, cruise: 3, range: 1080);

        Assert.True(Frame.TryDecode(frame, out var s, out var version));

        Assert.Equal(Frame.Version, version);
        Assert.Equal(0.1, s.Rotation.X, 4);
        Assert.Equal(-0.2, s.Rotation.Y, 4);
        Assert.Equal(0.3, s.Rotation.Z, 4);
        Assert.Equal(0.9, s.Rotation.W, 4);
        Assert.Equal(0.75, s.Throttle, 4);
        Assert.Equal(0.25, s.Brake, 4);
        Assert.Equal(0b1010_0101, s.Buttons);
        Assert.Equal(7, s.Recenter);
        Assert.Equal(3, s.CruiseToggle);
        Assert.Equal(1080, s.RangeDegrees);
    }

    /// <summary>
    /// Range and cruise sit adjacent on the wire but arrive in the opposite order
    /// in the record's constructor, which is exactly the kind of thing that gets
    /// silently transposed.
    /// </summary>
    [Fact]
    public void DoesNotTransposeRangeAndCruise()
    {
        Assert.True(Frame.TryDecode(Encode(cruise: 5, range: 540), out var s, out _));
        Assert.Equal(5, s.CruiseToggle);
        Assert.Equal(540, s.RangeDegrees);
    }

    [Fact]
    public void RejectsBadSync()
    {
        var frame = Encode();
        frame[0] = (byte)'X';
        Assert.False(Frame.TryDecode(frame, out _, out _));
    }

    [Fact]
    public void RejectsBadChecksum()
    {
        Assert.False(Frame.TryDecode(Encode(corruptChecksum: true), out _, out _));
    }

    [Fact]
    public void RejectsShortBuffer()
    {
        Assert.False(Frame.TryDecode(Encode().AsSpan(0, Frame.Size - 1), out _, out _));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(-1.0)]
    [InlineData(0.0)]
    public void QuaternionExtremesSurviveTheRoundTrip(double v)
    {
        Assert.True(Frame.TryDecode(Encode(qx: v), out var s, out _));
        Assert.Equal(v, s.Rotation.X, 4);
    }

    /// <summary>
    /// Full lock must reach the same magnitude both ways. An asymmetric clamp here
    /// would show up as a wheel that turns very slightly further one way.
    /// </summary>
    [Fact]
    public void QuantisationIsSymmetric()
    {
        Frame.TryDecode(Encode(qx: 1.0), out var pos, out _);
        Frame.TryDecode(Encode(qx: -1.0), out var neg, out _);
        Assert.Equal(pos.Rotation.X, -neg.Rotation.X, 10);
    }

    [Fact]
    public void PedalsCoverTheFullRange()
    {
        Assert.True(Frame.TryDecode(Encode(throttle: 1.0, brake: 1.0), out var full, out _));
        Assert.Equal(1.0, full.Throttle, 4);
        Assert.Equal(1.0, full.Brake, 4);

        Assert.True(Frame.TryDecode(Encode(throttle: 0.0, brake: 0.0), out var none, out _));
        Assert.Equal(0.0, none.Throttle);
        Assert.Equal(0.0, none.Brake);
    }

    /// <summary>Every button bit has to survive, including the top one.</summary>
    [Fact]
    public void CarriesTheWholeButtonMask()
    {
        Assert.True(Frame.TryDecode(Encode(buttons: unchecked((int)0xFFFF_FFFF)), out var s, out _));
        Assert.Equal(-1, s.Buttons);
    }

    // --------------------------------------------------------------- reader ----

    [Fact]
    public void ReadsBackToBackFrames()
    {
        var reader = ReaderOver(Encode(recenter: 1), Encode(recenter: 2), Encode(recenter: 3));

        for (var expected = 1; expected <= 3; expected++)
        {
            Assert.True(reader.TryReadSample(out var s, out _));
            Assert.Equal(expected, s.Recenter);
        }

        Assert.False(reader.TryReadSample(out _, out _));
    }

    [Fact]
    public void ReadsLegacyJsonLines()
    {
        var reader = ReaderOver(Ascii(Json(x: 0.5, th: 0.25, rc: 4) + "\n"));

        Assert.True(reader.TryReadSample(out var s, out var version));
        Assert.Equal(5, version);
        Assert.Equal(0.5, s.Rotation.X, 4);
        Assert.Equal(0.25, s.Throttle, 4);
        Assert.Equal(4, s.Recenter);
    }

    /// <summary>
    /// A phone that upgrades mid-stream - which is what our hello causes - emits
    /// JSON and then binary on the same connection with no marker between them.
    /// </summary>
    [Fact]
    public void HandlesJsonThenBinaryOnOneStream()
    {
        var reader = ReaderOver(
            Ascii(Json(rc: 1) + "\n"),
            Ascii(Json(rc: 2) + "\n"),
            Encode(recenter: 3),
            Encode(recenter: 4));

        foreach (var expected in new[] { 1, 2, 3, 4 })
        {
            Assert.True(reader.TryReadSample(out var s, out _));
            Assert.Equal(expected, s.Recenter);
        }
    }

    [Fact]
    public void ResynchronisesAfterGarbage()
    {
        var reader = ReaderOver(Ascii("!!! not a frame !!!"), Encode(recenter: 9));

        Assert.True(reader.TryReadSample(out var s, out _));
        Assert.Equal(9, s.Recenter);
        Assert.True(reader.Malformed > 0);
    }

    /// <summary>
    /// A byte that merely looks like a sync must not swallow the real frame that
    /// starts a byte later - the skip has to be one byte, not a whole frame.
    /// </summary>
    [Fact]
    public void FalseSyncDoesNotEatTheNextFrame()
    {
        var reader = ReaderOver([Frame.Sync0], Encode(recenter: 11));

        Assert.True(reader.TryReadSample(out var s, out _));
        Assert.Equal(11, s.Recenter);
    }

    [Fact]
    public void SkipsACorruptFrameAndKeepsGoing()
    {
        var reader = ReaderOver(Encode(recenter: 1, corruptChecksum: true), Encode(recenter: 2));

        Assert.True(reader.TryReadSample(out var s, out _));
        Assert.Equal(2, s.Recenter);
    }

    /// <summary>Frames split across reads are the normal case on a real socket.</summary>
    [Fact]
    public void ReassemblesAFrameSplitAcrossReads()
    {
        var frame = Encode(recenter: 6);
        var reader = new FrameReader(new ChunkedStream(frame.Take(7).ToArray(), frame.Skip(7).ToArray()));

        Assert.True(reader.TryReadSample(out var s, out _));
        Assert.Equal(6, s.Recenter);
    }

    [Fact]
    public void ReassemblesAJsonLineSplitAcrossReads()
    {
        var line = Ascii(Json(rc: 8) + "\n");
        var reader = new FrameReader(new ChunkedStream(line.Take(20).ToArray(), line.Skip(20).ToArray()));

        Assert.True(reader.TryReadSample(out var s, out _));
        Assert.Equal(8, s.Recenter);
    }

    [Fact]
    public void ReportsEndOfStream()
    {
        var reader = ReaderOver([]);
        Assert.False(reader.TryReadSample(out _, out _));
    }

    /// <summary>Hands out one chunk per Read, the way a socket delivers packets.</summary>
    private sealed class ChunkedStream(params byte[][] chunks) : Stream
    {
        private int _index;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_index >= chunks.Length) return 0;

            var chunk = chunks[_index++];
            var n = Math.Min(count, chunk.Length);
            Array.Copy(chunk, 0, buffer, offset, n);
            return n;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
