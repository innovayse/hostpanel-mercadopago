namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

/// <summary>A clock that stands still at one moment, so a test decides what has expired.</summary>
internal sealed class FixedTimeProvider : TimeProvider
{
    /// <summary>The moment every test starts at: 2026-11-12 at ten o'clock UTC.</summary>
    public static readonly DateTimeOffset Instant = new(2026, 11, 12, 10, 0, 0, TimeSpan.Zero);

    /// <summary>Gets the current moment, which never moves.</summary>
    /// <returns><see cref="Instant"/>.</returns>
    public override DateTimeOffset GetUtcNow()
    {
        return Instant;
    }
}
