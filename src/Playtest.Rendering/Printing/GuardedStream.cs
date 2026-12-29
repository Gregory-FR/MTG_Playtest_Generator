namespace Playtest.Rendering.Printing;

/// <summary>
/// The drawing library writes from outside .NET, where an error such as a full disk would close the
/// whole app. This remembers the first error so it can be raised once it is safe to.
/// </summary>
internal sealed class GuardedStream(Stream inner) : Stream
{
    private Exception? _failure;
    private long _written;

    public void ThrowIfFailed()
    {
        if (_failure is not null)
            throw new IOException("The file couldn't be written.", _failure);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        _written += count; // even after a failure, because the library checks how far it has got
        Guard(() => inner.Write(buffer, offset, count));
    }

    public override void Flush() => Guard(inner.Flush);

    private void Guard(Action work)
    {
        if (_failure is not null) return;
        try { work(); }
        catch (Exception e) { _failure = e; }
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => _written;
    public override long Position { get => _written; set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
