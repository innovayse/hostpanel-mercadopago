namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

/// <summary>
/// A readable stream that throws the exception it was given as soon as it is read, standing for a connection that
/// breaks while the body of an answer is received, or for a body the client must not read at all. It cannot seek, so
/// it announces no length of its own.
/// </summary>
internal sealed class UnreadableStream : Stream
{
    /// <summary>The exception every read throws.</summary>
    private readonly Exception _failure;

    /// <summary>Initializes the stream.</summary>
    /// <param name="failure">The exception every read throws.</param>
    public UnreadableStream(Exception failure)
    {
        _failure = failure;
    }

    /// <summary>Gets a value that says the stream can be read, so an HTTP content accepts it.</summary>
    public override bool CanRead => true;

    /// <summary>Gets a value that says the stream cannot seek, which keeps its length unknown.</summary>
    public override bool CanSeek => false;

    /// <summary>Gets a value that says the stream cannot be written.</summary>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">The stream has no known length.</exception>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">The stream has no position.</exception>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    /// <exception cref="Exception">The failure the stream was made with.</exception>
    public override int Read(byte[] buffer, int offset, int count)
    {
        throw _failure;
    }

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromException<int>(_failure);
    }

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">The stream cannot seek.</exception>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">The stream has no length to set.</exception>
    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    /// <exception cref="NotSupportedException">The stream cannot be written.</exception>
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }
}
