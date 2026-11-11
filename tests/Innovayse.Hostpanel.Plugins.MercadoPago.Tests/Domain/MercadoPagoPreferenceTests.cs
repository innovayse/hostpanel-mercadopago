using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>When a checkout page can no longer be paid.</summary>
public sealed class MercadoPagoPreferenceTests
{
    /// <summary>Builds a preference with an expiry.</summary>
    /// <param name="expires">Whether Mercado Pago says it expires.</param>
    /// <param name="expiresAt">The moment it stops being payable.</param>
    /// <returns>The preference.</returns>
    private static MercadoPagoPreference Preference(bool? expires, DateTimeOffset? expiresAt)
    {
        return new MercadoPagoPreference("100-abc", "https://www.mercadopago.com.ar/x", expires, expiresAt);
    }

    /// <summary>A preference whose expiry is now or past has expired.</summary>
    /// <param name="minutesFromNow">How far the expiry is from the clock, in minutes.</param>
    [Theory]
    [InlineData(-60)]
    [InlineData(0)]
    public void HasExpired_IsTrue_WhenTheExpiryIsNotAfterNow(int minutesFromNow)
    {
        var preference = Preference(true, FixedTimeProvider.Instant.AddMinutes(minutesFromNow));

        Assert.True(preference.HasExpired(FixedTimeProvider.Instant));
    }

    /// <summary>A preference whose expiry is still ahead has not expired.</summary>
    [Fact]
    public void HasExpired_IsFalse_WhenTheExpiryIsAhead()
    {
        var preference = Preference(true, FixedTimeProvider.Instant.AddMinutes(1));

        Assert.False(preference.HasExpired(FixedTimeProvider.Instant));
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
        var moment = hasMoment ? FixedTimeProvider.Instant.AddDays(-1) : (DateTimeOffset?)null;

        Assert.False(Preference(expires, moment).HasExpired(FixedTimeProvider.Instant));
    }
}
