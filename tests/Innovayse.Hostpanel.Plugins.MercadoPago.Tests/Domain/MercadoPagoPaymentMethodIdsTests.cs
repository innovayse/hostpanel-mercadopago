using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>The check of the lists of payment type and payment method ids.</summary>
public sealed class MercadoPagoPaymentMethodIdsTests
{
    /// <summary>An empty or blank setting is valid and holds no id.</summary>
    /// <param name="raw">The setting value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParse_WithAnEmptySetting_IsValidAndHoldsNothing(string? raw)
    {
        var valid = MercadoPagoPaymentMethodIds.TryParse(raw, out var ids);

        Assert.True(valid);
        Assert.Empty(ids);
    }

    /// <summary>Plain ids are valid, in the order written, with the spaces around them dropped.</summary>
    /// <param name="raw">The setting value.</param>
    /// <param name="expected">The ids that are read.</param>
    [Theory]
    [InlineData("visa", "visa")]
    [InlineData("ticket,atm", "ticket,atm")]
    [InlineData(" ticket , bank_transfer ", "ticket,bank_transfer")]
    [InlineData("debvisa,master2", "debvisa,master2")]
    public void TryParse_WithPlainIds_ReturnsThemInOrder(string raw, string expected)
    {
        var valid = MercadoPagoPaymentMethodIds.TryParse(raw, out var ids);

        Assert.True(valid);
        Assert.Equal(expected.Split(','), ids);
    }

    /// <summary>An empty entry, an id that is not lower case ASCII, a repeated id and another separator are refused.</summary>
    /// <param name="raw">The setting value.</param>
    [Theory]
    [InlineData("visa,")]
    [InlineData(",visa")]
    [InlineData("visa,,master")]
    [InlineData("Visa")]
    [InlineData("vísa")]
    [InlineData("master card")]
    [InlineData("visa;master")]
    [InlineData("visa,visa")]
    [InlineData("a-b")]
    public void TryParse_WithAnythingElse_IsRefused(string raw)
    {
        var valid = MercadoPagoPaymentMethodIds.TryParse(raw, out var ids);

        Assert.False(valid);
        Assert.Empty(ids);
    }

    /// <summary>An id over the limit and a list over the limit are refused, and the limits themselves are accepted.</summary>
    [Fact]
    public void TryParse_AtAndOverTheLimits_AcceptsTheLimitAndRefusesBeyond()
    {
        var longest = new string('a', MercadoPagoPaymentMethodIds.MaxIdLength);
        var tooLong = longest + "a";
        var full = string.Join(',', Enumerable.Range(0, MercadoPagoPaymentMethodIds.MaxIds).Select(Id));
        var over = full + ",zz";

        Assert.True(MercadoPagoPaymentMethodIds.TryParse(longest, out _));
        Assert.False(MercadoPagoPaymentMethodIds.TryParse(tooLong, out _));
        Assert.True(MercadoPagoPaymentMethodIds.TryParse(full, out _));
        Assert.False(MercadoPagoPaymentMethodIds.TryParse(over, out _));
    }

    /// <summary>Builds a distinct id from a number.</summary>
    /// <param name="number">The number.</param>
    /// <returns>An id that no other number gives.</returns>
    private static string Id(int number)
    {
        return "m" + number;
    }
}
