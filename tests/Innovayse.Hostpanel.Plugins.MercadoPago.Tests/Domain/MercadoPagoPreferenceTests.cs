using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>When a checkout page can no longer be paid.</summary>
public sealed class MercadoPagoPreferenceTests
{
    /// <summary>The grace period of the tests, the default one hour.</summary>
    private static readonly TimeSpan Grace = TimeSpan.FromHours(1);

    /// <summary>Builds a preference with an expiry.</summary>
    /// <param name="expires">Whether Mercado Pago says it expires.</param>
    /// <param name="expiresAt">The moment it stops being payable.</param>
    /// <returns>The preference.</returns>
    private static MercadoPagoPreference Preference(bool? expires, DateTimeOffset? expiresAt)
    {
        return new MercadoPagoPreference("100-abc", "https://www.mercadopago.com.ar/x", expires, expiresAt);
    }

    /// <summary>A preference whose expiry and grace period have both passed has expired.</summary>
    /// <param name="minutesAfterExpiry">How long ago the expiry was, in minutes.</param>
    [Theory]
    [InlineData(60)]
    [InlineData(61)]
    [InlineData(60 * 24 * 7)]
    public void HasExpired_IsTrue_WhenTheGracePeriodAfterTheExpiryHasPassed(int minutesAfterExpiry)
    {
        var preference = Preference(true, MercadoPagoSamples.Instant.AddMinutes(-minutesAfterExpiry));

        Assert.True(preference.HasExpired(MercadoPagoSamples.Instant, Grace));
    }

    /// <summary>
    /// A preference that expired less than the grace period ago can still be finished by a payer who opened it in
    /// time, so it has not expired yet, and neither has one that expires later.
    /// </summary>
    /// <param name="minutesAfterExpiry">How long ago the expiry was, in minutes; negative for one still ahead.</param>
    [Theory]
    [InlineData(59)]
    [InlineData(1)]
    [InlineData(0)]
    [InlineData(-1)]
    public void HasExpired_IsFalse_WhileTheGracePeriodRuns_OrTheExpiryIsAhead(int minutesAfterExpiry)
    {
        var preference = Preference(true, MercadoPagoSamples.Instant.AddMinutes(-minutesAfterExpiry));

        Assert.False(preference.HasExpired(MercadoPagoSamples.Instant, Grace));
    }

    /// <summary>
    /// The grace period is the one the caller passes: a page that expired half an hour ago is gone for a grace of ten
    /// minutes and with no grace at all, and is not yet gone for a grace of an hour.
    /// </summary>
    [Fact]
    public void HasExpired_UsesTheGraceThatIsPassed()
    {
        var preference = Preference(true, MercadoPagoSamples.Instant.AddMinutes(-30));

        Assert.True(preference.HasExpired(MercadoPagoSamples.Instant, TimeSpan.FromMinutes(10)));
        Assert.True(preference.HasExpired(MercadoPagoSamples.Instant, TimeSpan.Zero));
        Assert.False(preference.HasExpired(MercadoPagoSamples.Instant, Grace));
    }

    /// <summary>With no grace a page expires at the very moment it names, and not before.</summary>
    [Fact]
    public void HasExpired_WithNoGrace_IsTrueFromTheExpiryOn()
    {
        Assert.True(Preference(true, MercadoPagoSamples.Instant).HasExpired(MercadoPagoSamples.Instant, TimeSpan.Zero));
        Assert.False(
            Preference(true, MercadoPagoSamples.Instant.AddSeconds(1))
                .HasExpired(MercadoPagoSamples.Instant, TimeSpan.Zero));
    }

    /// <summary>
    /// A preference that does not say it expires, or names no moment, never counts as expired, because nothing proves
    /// that the payer cannot pay it.
    /// </summary>
    /// <param name="expires">Whether Mercado Pago says it expires.</param>
    /// <param name="hasMoment">Whether Mercado Pago names a moment in the past.</param>
    [Theory]
    [InlineData(false, true)]
    [InlineData(null, true)]
    [InlineData(true, false)]
    [InlineData(null, false)]
    public void HasExpired_IsFalse_WhenTheAnswerIsIncomplete(bool? expires, bool hasMoment)
    {
        var moment = hasMoment ? MercadoPagoSamples.Instant.AddDays(-1) : (DateTimeOffset?)null;

        Assert.False(Preference(expires, moment).HasExpired(MercadoPagoSamples.Instant, Grace));
    }
}
