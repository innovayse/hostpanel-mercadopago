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
        Assert.False(defaults.ExpireAtDueDate);
        Assert.Null(new MercadoPagoSettingsReader(_ => null).WebhookSecret());
    }

    /// <summary>The due date switch reads true and false in any case, and refuses anything else with the setting named.</summary>
    [Fact]
    public void Checkout_ReadsTheDueDateSwitch()
    {
        MercadoPagoSettingsReader Reader(string? value)
        {
            return new MercadoPagoSettingsReader(key => key == MercadoPagoConfigKeys.ExpireAtDueDate ? value : null);
        }

        Assert.True(Reader("TRUE").Checkout().ExpireAtDueDate);
        Assert.False(Reader("false").Checkout().ExpireAtDueDate);
        Assert.False(Reader(" ").Checkout().ExpireAtDueDate);
        var ex = Assert.Throws<InvalidOperationException>(() => Reader("yes").Checkout());
        Assert.Contains(MercadoPagoConfigKeys.ExpireAtDueDate, ex.Message, StringComparison.Ordinal);
    }

    /// <summary>The webhook secret is read trimmed, and an empty one is none.</summary>
    [Fact]
    public void WebhookSecret_IsTrimmedAndEmptyIsNone()
    {
        MercadoPagoSettingsReader Reader(string? value)
        {
            return new MercadoPagoSettingsReader(key => key == MercadoPagoConfigKeys.WebhookSecret ? value : null);
        }

        Assert.Equal("secret", Reader("  secret ").WebhookSecret());
        Assert.Null(Reader("  ").WebhookSecret());
        Assert.Null(Reader(null).WebhookSecret());
    }
}
