using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Infrastructure.Configuration;

/// <summary>The defaults the settings reader answers for a merchant who chose nothing for the checkout page.</summary>
public sealed class MercadoPagoSettingsReaderTests
{
    /// <summary>
    /// With every setting empty the checkout keeps what the plugin always did: a page that lives seven days, one hour of
    /// grace, and no choice of methods, installments, descriptor or binary mode.
    /// </summary>
    [Fact]
    public void Checkout_WithEmptySettings_KeepsWhatThePluginAlwaysDid()
    {
        var defaults = new MercadoPagoSettingsReader(_ => null).Checkout();

        Assert.Equal(TimeSpan.FromDays(7), defaults.Lifetime);
        Assert.Equal(TimeSpan.FromHours(1), defaults.ExpiryGrace);
        Assert.Empty(defaults.ExcludedPaymentTypes);
        Assert.Empty(defaults.ExcludedPaymentMethods);
        Assert.Null(defaults.MaxInstallments);
        Assert.Null(defaults.DefaultInstallments);
        Assert.Null(defaults.StatementDescriptor);
        Assert.False(defaults.BinaryMode);
    }
}
