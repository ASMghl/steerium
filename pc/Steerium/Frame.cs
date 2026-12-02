using System.Buffers.Binary;

namespace Steerium;

/// <summary>
/// The binary sample frame, protocol 6. Mirrors <c>Frame.kt</c> on the phone -
/// the two must be changed together.
///
/// <para>
/// Decoding is a handful of <see cref="BinaryPrimitives"/> reads over a buffer the
/// caller already owns. The v5 path handed every line to <c>JsonDocument.Parse</c>,
/// which allocated a document per sample; at 240 Hz that was 240 collectable
/// objects a second feeding gen-0 pressure, and GC pauses land as steering jitter.
/// This allocates nothing.
/// </para>
/// </summary>
public static class Frame
{
    public const int Size = 32;
    public const int Version = 6;

    public const byte Sync0 = (byte)'S';
    public const byte Sync1 = (byte)'T';

    /// <summary>
    /// Decodes one frame. Returns false if the sync bytes or checksum do not hold,
    /// which is the caller's cue to resynchronise rather than trust the contents.
    /// </summary>
    public static bool TryDecode(ReadOnlySpan<byte> buf, out Sample sample, out int version)
    {
        sample = default;
        version = 0;

        if (buf.Length < Size) return false;
        if (buf[0] != Sync0 || buf[1] != Sync1) return false;
        if (Checksum(buf) != BinaryPrimitives.ReadUInt16LittleEndian(buf[30..])) return false;

        version = buf[2];

        var rotation = new Quat(
            Dequantise(BinaryPrimitives.ReadInt16LittleEndian(buf[8..])),
            Dequantise(BinaryPrimitives.ReadInt16LittleEndian(buf[10..])),
            Dequantise(BinaryPrimitives.ReadInt16LittleEndian(buf[12..])),
            Dequantise(BinaryPrimitives.ReadInt16LittleEndian(buf[14..])));

        sample = new Sample(
            rotation,
            BinaryPrimitives.ReadUInt16LittleEndian(buf[16..]) / 65535.0,
            BinaryPrimitives.ReadUInt16LittleEndian(buf[18..]) / 65535.0,
            (int)BinaryPrimitives.ReadUInt32LittleEndian(buf[20..]),
            BinaryPrimitives.ReadUInt16LittleEndian(buf[24..]),
            // Not a transposition: Sample takes RangeDegrees before CruiseToggle,
            // while the wire puts cruise at 26 and range at 28.
            BinaryPrimitives.ReadUInt16LittleEndian(buf[28..]),
            BinaryPrimitives.ReadUInt16LittleEndian(buf[26..]));

        return true;
    }

    public static int Checksum(ReadOnlySpan<byte> buf)
    {
        var sum = 0;
        for (var i = 0; i < Size - 2; i++) sum += buf[i];
        return sum & 0xFFFF;
    }

    private static double Dequantise(short v) => v / 32767.0;
}
