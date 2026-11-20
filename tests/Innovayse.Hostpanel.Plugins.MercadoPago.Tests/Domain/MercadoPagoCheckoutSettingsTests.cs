using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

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
}
