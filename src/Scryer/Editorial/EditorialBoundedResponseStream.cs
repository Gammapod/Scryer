namespace Scryer.Editorial;

internal sealed class EditorialResponseLimitException : Exception { }

internal sealed class EditorialBoundedResponseStream(Stream inner, int limit) : Stream
{
    private int read;
    public override bool CanRead => inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => throw new NotSupportedException();
    public override int Read(byte[] buffer, int offset, int count) =>
        Read(buffer.AsSpan(offset, count));
    public override int Read(Span<byte> buffer)
    {
        var allowed = Math.Min(buffer.Length, limit - read + 1);
        var count = inner.Read(buffer[..allowed]);
        if (read + count > limit) throw new EditorialResponseLimitException();
        read += count;
        return count;
    }
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var allowed = Math.Min(buffer.Length, limit - read + 1);
        var count = await inner.ReadAsync(buffer[..allowed], cancellationToken).ConfigureAwait(false);
        if (read + count > limit) throw new EditorialResponseLimitException();
        read += count;
        return count;
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
    public override ValueTask DisposeAsync() => inner.DisposeAsync();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
