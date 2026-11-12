namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

/// <summary>
/// A readable stream that cannot seek, so an HTTP content built on it has no known length and carries no
/// <c>Content-Length</c>, like a chunked answer.
/// </summary>
internal sealed class ForwardOnlyStream : MemoryStream
{
    /// <summary>Initializes the stream with the bytes it will give out.</summary>
    /// <param name="bytes">The bytes of the body.</param>
    public ForwardOnlyStream(byte[] bytes)
        : base(bytes)
    {
    }

    /// <summary>Gets a value that says the stream cannot seek, which keeps its length unknown.</summary>
    public override bool CanSeek => false;
}
