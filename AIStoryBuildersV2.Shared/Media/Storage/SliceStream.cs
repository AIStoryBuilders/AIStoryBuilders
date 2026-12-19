namespace AIStoryBuildersV2.Shared.Media;

/// <summary>Part of a file, for a player that asks for a range. Closes the file with itself.</summary>
public sealed class SliceStream : Stream
{
    readonly Stream _inner;
    readonly long _start, _length;
    long _position;

    public SliceStream(Stream inner, long start, long length)
    {
        (_inner, _start, _length) = (inner, start, length);
        _inner.Position = start;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = _inner.Read(buffer, offset, (int)Math.Min(count, _length - _position));
        _position += read;
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        _position = Math.Clamp(origin switch { SeekOrigin.Begin => offset, SeekOrigin.Current => _position + offset, _ => _length + offset }, 0, _length);
        _inner.Position = _start + _position;
        return _position;
    }

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => _length;
    public override long Position { get => _position; set => Seek(value, SeekOrigin.Begin); }
    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing) _inner.Dispose();
        base.Dispose(disposing);
    }
}
