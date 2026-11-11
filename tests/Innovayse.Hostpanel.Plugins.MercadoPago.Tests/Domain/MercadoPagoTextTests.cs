using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>Fitting text into field limits.</summary>
public sealed class MercadoPagoTextTests
{
    /// <summary>A text that fits is returned as it is.</summary>
    [Fact]
    public void Limit_KeepsATextThatFits()
    {
        Assert.Equal("Invoice", MercadoPagoText.Limit("Invoice", 7));
    }

    /// <summary>A longer text is cut to its beginning.</summary>
    [Fact]
    public void Limit_CutsALongerText()
    {
        Assert.Equal("Inv", MercadoPagoText.Limit("Invoice", 3));
    }

    /// <summary>A cut never leaves half of a surrogate pair.</summary>
    [Fact]
    public void Limit_DoesNotSplitASurrogatePair()
    {
        Assert.Equal("a", MercadoPagoText.Limit("a\U0001F600b", 2));
    }

    /// <summary>A limit of zero or less is refused.</summary>
    /// <param name="maxLength">The limit.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Limit_RefusesANonPositiveLimit(int maxLength)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MercadoPagoText.Limit("text", maxLength));
    }
}
