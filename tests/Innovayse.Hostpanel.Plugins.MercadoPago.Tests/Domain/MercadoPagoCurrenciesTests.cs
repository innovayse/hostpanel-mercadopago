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
    public void FromAlpha_FindsEachSupportedCurrency(string alpha, string numeric, int exponent)
    {
        var currency = MercadoPagoCurrencies.FromAlpha(alpha);

        Assert.NotNull(currency);
        Assert.Equal(alpha, currency.Alpha);
        Assert.Equal(numeric, currency.Numeric);
        Assert.Equal(exponent, currency.Exponent);
    }

    /// <summary>The code is read in any case.</summary>
    [Fact]
    public void FromAlpha_IgnoresCase()
    {
        Assert.Equal("032", MercadoPagoCurrencies.FromAlpha("ars")?.Numeric);
    }

    /// <summary>A currency the plugin does not charge in, and a missing code, are unknown.</summary>
    /// <param name="alpha">The code.</param>
    [Theory]
    [InlineData("USD")]
    [InlineData("EUR")]
    [InlineData("")]
    [InlineData(null)]
    public void FromAlpha_ReturnsNull_ForAnUnsupportedCurrency(string? alpha)
    {
        Assert.Null(MercadoPagoCurrencies.FromAlpha(alpha));
    }
}
