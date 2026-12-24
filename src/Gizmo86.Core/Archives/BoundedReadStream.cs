namespace Gizmo86.Core.Archives;

internal sealed class BoundedReadStream : Stream
{
    private readonly Stream _inner;
    private readonly long _start;
    private readonly long _length;
    private long _position;

    internal BoundedReadStream(Stream inner, long start, long length)
    {
        ArgumentNullException.ThrowIfNull(inner);
        if (start < 0)
            throw new ArgumentOutOfRangeException(nameof(start), start, "Start cannot be negative.");
        if (length < 0)
            throw new ArgumentOutOfRangeException(nameof(length), length, "Length cannot be negative.");
        // Compare by subtraction, never by adding the two caller-supplied longs: start + length
        // overflows for a forged extent near long.MaxValue and wraps negative, which would sail
        // through the sum and hand back a view claiming bytes the archive does not hold. length is
        // already known non-negative, so the right-hand side cannot underflow, and a length longer
        // than the archive makes it negative so every start >= 0 is rejected.
        if (start > inner.Length - length)
            throw new ArgumentOutOfRangeException(nameof(length), length, "The range extends past the end of the archive.");

        _inner = inner;
        _start = start;
        _length = length;
    }

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => _length;

    public override long Position
    {
        get => _position;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        long remaining = _length - _position;
        if (remaining <= 0)
            return 0;

        int wanted = (int)Math.Min(buffer.Length, remaining);
        _inner.Position = _start + _position;
        int read = _inner.Read(buffer[..wanted]);
        _position += read;
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        long target = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => SaturatingAdd(_position, offset),
            SeekOrigin.End => SaturatingAdd(_length, offset),
            _ => throw new ArgumentOutOfRangeException(nameof(origin), origin, "Unknown seek origin.")
        };

        if (target < 0)
            throw new IOException("Cannot seek to a negative position within an archive entry.");

        _position = target;
        return _position;
    }

    public override void Flush()
    {
    }

    public override void SetLength(long value) =>
        throw new NotSupportedException("An archive entry view has a fixed length.");

    public override void Write(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("An archive entry view is read-only.");

    // Seeking past the end of an entry is legal, so a target that overflows has to saturate at
    // long.MaxValue rather than wrap negative and be refused as a seek before the start. Only the
    // positive direction can overflow: value is never negative here, so a negative offset cannot
    // take the sum below long.MinValue.
    private static long SaturatingAdd(long value, long offset) =>
        offset > 0 && value > long.MaxValue - offset ? long.MaxValue : value + offset;
}
