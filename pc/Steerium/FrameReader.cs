using System.Text;

namespace Steerium;

/// <summary>
/// Pulls samples off the wire, in either the v6 binary framing or the older v5
/// JSON lines.
///
/// <para>
/// Both are accepted because the phone app and the PC app are separate downloads
/// and nothing stops someone updating one and not the other. The two formats are
/// trivially distinguishable - a binary frame opens with <c>'S' 'T'</c> and a JSON
/// line with <c>'{'</c> - so this sniffs per frame rather than negotiating a mode
/// and then being wrong about it. A phone that upgrades mid-stream, which is what
/// happens when our hello reaches it, needs no special handling at all.
/// </para>
///
/// <para>
/// Reads go into a buffer this owns and decoding happens in place, so a sample
/// costs no allocation on the binary path.
/// </para>
/// </summary>
public sealed class FrameReader(Stream stream)
{
    /// <summary>Room for many frames per syscall without ever needing to grow.</summary>
    private readonly byte[] _buf = new byte[8192];

    private int _start;
    private int _end;

    public long Malformed { get; private set; }

    public string? LastJsonLine { get; private set; }

    /// <summary>
    /// Blocks until the next sample arrives. Returns false when the peer hangs up.
    /// </summary>
    public bool TryReadSample(out Sample sample, out int version)
    {
        while (true)
        {
            if (TryDecodeBuffered(out sample, out version)) return true;
            if (!Fill()) { sample = default; version = 0; return false; }
        }
    }

    /// <summary>Decodes from what is already buffered, without touching the stream.</summary>
    private bool TryDecodeBuffered(out Sample sample, out int version)
    {
        sample = default;
        version = 0;

        while (_start < _end)
        {
            var b = _buf[_start];

            if (b == Frame.Sync0)
            {
                if (_end - _start < Frame.Size) return false;

                if (Frame.TryDecode(_buf.AsSpan(_start, Frame.Size), out sample, out version))
                {
                    _start += Frame.Size;
                    return true;
                }

                // Sync byte but the frame did not hold up. Skip exactly one byte so
                // a real frame starting inside this one is still found.
                _start++;
                Malformed++;
                continue;
            }

            if (b == (byte)'{')
            {
                var nl = Array.IndexOf(_buf, (byte)'\n', _start, _end - _start);
                if (nl < 0)
                {
                    // A JSON line longer than the buffer is not a line we wrote;
                    // drop it rather than wedging on it forever.
                    if (_end - _start >= _buf.Length - 1) { _start = _end; Malformed++; }
                    return false;
                }

                var len = nl - _start;
                if (len > 0 && _buf[_start + len - 1] == (byte)'\r') len--;

                var line = Encoding.ASCII.GetString(_buf, _start, len);
                _start = nl + 1;

                if (SensorLink.TryParseJson(line, out sample, out version))
                {
                    LastJsonLine = line;
                    return true;
                }

                Malformed++;
                continue;
            }

            // Neither format starts here. Resynchronise a byte at a time.
            _start++;
            Malformed++;
        }

        return false;
    }

    /// <summary>Compacts what is left and reads more. False means end of stream.</summary>
    private bool Fill()
    {
        if (_start > 0)
        {
            var keep = _end - _start;
            if (keep > 0) Buffer.BlockCopy(_buf, _start, _buf, 0, keep);
            _start = 0;
            _end = keep;
        }

        if (_end == _buf.Length)
        {
            // Full of something that never decoded. Cannot happen with either
            // format, but dropping beats spinning forever if it ever does.
            _end = 0;
            Malformed++;
        }

        var read = stream.Read(_buf, _end, _buf.Length - _end);
        if (read <= 0) return false;

        _end += read;
        return true;
    }
}
