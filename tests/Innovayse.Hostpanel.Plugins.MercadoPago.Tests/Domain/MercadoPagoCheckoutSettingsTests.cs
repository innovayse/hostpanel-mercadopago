using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>The limits of the checkout settings a merchant may choose.</summary>
public sealed class MercadoPagoCheckoutSettingsTests
{
    /// <summary>The limits are the ones Mercado Pago documents or the plugin states, and the defaults sit inside them.</summary>
    [Fact]
    public void Limits_ContainTheDefaults()
    {
        Assert.InRange(
            MercadoPagoCheckoutSettings.DefaultLifetimeHours,
            MercadoPagoCheckoutSettings.MinLifetimeHours,
            MercadoPagoCheckoutSettings.MaxLifetimeHours);
        Assert.InRange(
            MercadoPagoCheckoutSettings.DefaultExpiryGraceMinutes, 0, MercadoPagoCheckoutSettings.MaxExpiryGraceMinutes);
        Assert.Equal(1, MercadoPagoCheckoutSettings.MinInstallments);
        Assert.Equal(36, MercadoPagoCheckoutSettings.MaxInstallmentsLimit);
        Assert.Equal(16, MercadoPagoCheckoutSettings.MaxStatementDescriptorLength);
    }

    /// <summary>Without the switch, or without a due date, a page lives for its lifetime.</summary>
    [Fact]
    public void ExpiryOf_WithoutTheSwitchOrADueDate_IsTheLifetime()
    {
        var created = MercadoPagoSamples.Instant;
        var settings = MercadoPagoSamples.DefaultCheckout;

        Assert.Equal(created + settings.Lifetime, settings.ExpiryOf(created, created.AddDays(2)));
        Assert.Equal(created + settings.Lifetime, (settings with { ExpireAtDueDate = true }).ExpiryOf(created, null));
    }

    /// <summary>With the switch on, a due date after now ends the page, even when it is before the lifetime.</summary>
    [Fact]
    public void ExpiryOf_WithTheSwitchAndAFutureDueDate_IsTheDueDate()
    {
        var created = MercadoPagoSamples.Instant;
        var settings = MercadoPagoSamples.DefaultCheckout with { ExpireAtDueDate = true };

        Assert.Equal(created.AddDays(2), settings.ExpiryOf(created, created.AddDays(2)));
    }

    /// <summary>A due date that is not after the creation moment gives the lifetime instead of an expired page.</summary>
    [Fact]
    public void ExpiryOf_WithAPastDueDate_IsTheLifetime()
    {
        var created = MercadoPagoSamples.Instant;
        var settings = MercadoPagoSamples.DefaultCheckout with { ExpireAtDueDate = true };

        Assert.Equal(created + settings.Lifetime, settings.ExpiryOf(created, created));
        Assert.Equal(created + settings.Lifetime, settings.ExpiryOf(created, created.AddDays(-1)));
    }

    /// <summary>A due date further away than the longest lifetime is held back to that limit.</summary>
    [Fact]
    public void ExpiryOf_WithADueDateBeyondTheLongestLifetime_IsHeldBackToIt()
    {
        var created = MercadoPagoSamples.Instant;
        var settings = MercadoPagoSamples.DefaultCheckout with { ExpireAtDueDate = true };

        Assert.Equal(
            created.AddHours(MercadoPagoCheckoutSettings.MaxLifetimeHours),
            settings.ExpiryOf(created, created.AddDays(400)));
    }
}
