using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>
/// The currencies the plugin charges in, with the numeric code the host compares and the decimals of each.
/// </summary>
public sealed class MercadoPagoCurrenciesTests
{
    /// <summary>Each supported currency carries its ISO numeric code and its number of decimals.</summary>
    /// <param name="alpha">The alphabetic code.</param>
    /// <param name="numeric">The expected numeric code.</param>
    /// <param name="exponent">The expected number of decimals.</param>
    [Theory]
    [InlineData("ARS", "032", 2)]
    [InlineData("BRL", "986", 2)]
    [InlineData("CLP", "152", 0)]
    [InlineData("COP", "170", 2)]
    [InlineData("MXN", "484", 2)]
    [InlineData("PEN", "604", 2)]
    [InlineData("UYU", "858", 2)]
    public void FromSetting_FindsEachSupportedCurrency(string alpha, string numeric, int exponent)
    {
        var currency = MercadoPagoCurrencies.FromSetting(alpha);

        Assert.NotNull(currency);
        Assert.Equal(alpha, currency.Alpha);
        Assert.Equal(numeric, currency.Numeric);
        Assert.Equal(exponent, currency.Exponent);
    }

    /// <summary>The operator's setting is read in any case.</summary>
    [Fact]
    public void FromSetting_IgnoresCase()
    {
        Assert.Equal("032", MercadoPagoCurrencies.FromSetting("ars")?.Numeric);
    }

    /// <summary>A currency the plugin does not charge in, and a missing code, are unknown.</summary>
    /// <param name="alpha">The code.</param>
    [Theory]
    [InlineData("USD")]
    [InlineData("EUR")]
    [InlineData("")]
    [InlineData(null)]
    public void FromSetting_ReturnsNull_ForAnUnsupportedCurrency(string? alpha)
    {
        Assert.Null(MercadoPagoCurrencies.FromSetting(alpha));
    }

    /// <summary>The vendor's currency code is matched exactly.</summary>
    [Fact]
    public void FromVendor_FindsTheExactCode()
    {
        Assert.Equal("032", MercadoPagoCurrencies.FromVendor("ARS")?.Numeric);
    }

    /// <summary>A code spelled in another case, with a space, or missing is not a currency the vendor stated.</summary>
    /// <param name="alpha">The code.</param>
    [Theory]
    [InlineData("ars")]
    [InlineData("Ars")]
    [InlineData(" ARS")]
    [InlineData("ARS ")]
    [InlineData("USD")]
    [InlineData("")]
    [InlineData(null)]
    public void FromVendor_ReturnsNull_ForAnythingButTheExactCode(string? alpha)
    {
        Assert.Null(MercadoPagoCurrencies.FromVendor(alpha));
    }
}
