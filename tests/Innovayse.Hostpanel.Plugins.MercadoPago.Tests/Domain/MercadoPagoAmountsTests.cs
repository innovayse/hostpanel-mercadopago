using System.Globalization;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>
/// The conversion between minor units and Mercado Pago's decimal amounts: exact, never rounded, never overflowing.
/// </summary>
public sealed class MercadoPagoAmountsTests
{
    /// <summary>A currency with two decimals.</summary>
    private static readonly MercadoPagoCurrency Pesos = new("ARS", "032");

    /// <summary>A currency with no decimals.</summary>
    private static readonly MercadoPagoCurrency WholePesos = new("CLP", "152");

    /// <summary>Parses a decimal the way the tests write it.</summary>
    /// <param name="text">The decimal text.</param>
    /// <returns>The decimal.</returns>
    private static decimal Decimal(string text)
    {
        return decimal.Parse(text, CultureInfo.InvariantCulture);
    }

    /// <summary>Minor units become a decimal of the main unit by moving the point two places.</summary>
    /// <param name="minor">The amount in minor units.</param>
    /// <param name="expected">The expected decimal text.</param>
    [Theory]
    [InlineData(1050L, "10.50")]
    [InlineData(1L, "0.01")]
    [InlineData(100L, "1")]
    [InlineData(123456789L, "1234567.89")]
    public void ToDecimal_MovesThePointByTheExponent(long minor, string expected)
    {
        Assert.Equal(Decimal(expected), MercadoPagoAmounts.ToDecimal(minor, Pesos));
    }

    /// <summary>
    /// Every currency the plugin offers moves the point by the decimals of its ISO 4217 minor unit, which the SDK
    /// knows, so one minor unit is a hundredth of the main unit, or the whole unit for a currency with no decimals.
    /// </summary>
    /// <param name="alpha">The currency code.</param>
    /// <param name="expected">The expected decimal text of one minor unit.</param>
    [Theory]
    [InlineData("ARS", "0.01")]
    [InlineData("BRL", "0.01")]
    [InlineData("CLP", "1")]
    [InlineData("COP", "0.01")]
    [InlineData("MXN", "0.01")]
    [InlineData("PEN", "0.01")]
    [InlineData("UYU", "0.01")]
    public void ToDecimal_WithEveryOfferedCurrency_UsesItsMinorUnit(string alpha, string expected)
    {
        var currency = MercadoPagoCurrencies.FromSetting(alpha) ?? throw new InvalidOperationException(alpha);

        Assert.Equal(Decimal(expected), MercadoPagoAmounts.ToDecimal(1, currency));
        Assert.Equal(1L, MercadoPagoAmounts.ToMinor(Decimal(expected), currency));
    }

    /// <summary>A currency with no decimals keeps the amount as it is.</summary>
    [Fact]
    public void ToDecimal_WithoutDecimals_KeepsTheAmount()
    {
        Assert.Equal(1050m, MercadoPagoAmounts.ToDecimal(1050, WholePesos));
    }

    /// <summary>An amount that is zero or negative is refused.</summary>
    /// <param name="minor">The amount.</param>
    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    public void ToDecimal_RefusesANonPositiveAmount(long minor)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MercadoPagoAmounts.ToDecimal(minor, Pesos));
    }

    /// <summary>
    /// Decimal amounts read back into the exact number of minor units, however Mercado Pago writes the zeros.
    /// </summary>
    /// <param name="amount">The decimal text.</param>
    /// <param name="expected">The expected minor units.</param>
    [Theory]
    [InlineData("10.5", 1050L)]
    [InlineData("10.50", 1050L)]
    [InlineData("0.01", 1L)]
    [InlineData("0", 0L)]
    [InlineData("1000000", 100000000L)]
    public void ToMinor_ReadsExactAmounts(string amount, long expected)
    {
        Assert.Equal(expected, MercadoPagoAmounts.ToMinor(Decimal(amount), Pesos));
    }

    /// <summary>An amount that is not exactly a whole number of minor units is unknown, never rounded.</summary>
    /// <param name="amount">The decimal text.</param>
    [Theory]
    [InlineData("10.005")]
    [InlineData("0.001")]
    [InlineData("10.501")]
    [InlineData("0.0000000000000000000000000001")]
    public void ToMinor_DoesNotRound(string amount)
    {
        Assert.Null(MercadoPagoAmounts.ToMinor(Decimal(amount), Pesos));
    }

    /// <summary>A currency with no decimals refuses an amount with a fraction.</summary>
    [Fact]
    public void ToMinor_WithoutDecimals_RefusesAFraction()
    {
        Assert.Null(MercadoPagoAmounts.ToMinor(Decimal("10.5"), WholePesos));
        Assert.Equal(10L, MercadoPagoAmounts.ToMinor(Decimal("10"), WholePesos));
    }

    /// <summary>A missing or negative amount is unknown.</summary>
    [Fact]
    public void ToMinor_ReturnsNull_ForAMissingOrNegativeAmount()
    {
        Assert.Null(MercadoPagoAmounts.ToMinor(null, Pesos));
        Assert.Null(MercadoPagoAmounts.ToMinor(Decimal("-0.01"), Pesos));
    }

    /// <summary>
    /// The largest amount that fits a long reads exactly; one minor unit above it, and the largest decimal, are unknown
    /// and never overflow.
    /// </summary>
    [Fact]
    public void ToMinor_DoesNotOverflow()
    {
        Assert.Equal(long.MaxValue, MercadoPagoAmounts.ToMinor(Decimal("92233720368547758.07"), Pesos));
        Assert.Null(MercadoPagoAmounts.ToMinor(Decimal("92233720368547758.08"), Pesos));
        Assert.Null(MercadoPagoAmounts.ToMinor(decimal.MaxValue, Pesos));
        Assert.Null(MercadoPagoAmounts.ToMinor(decimal.MaxValue, WholePesos));
    }

    /// <summary>
    /// Writing an amount and reading it back gives the same minor units, also for the largest amount.
    /// </summary>
    /// <param name="minor">The amount in minor units.</param>
    [Theory]
    [InlineData(1L)]
    [InlineData(1050L)]
    [InlineData(long.MaxValue)]
    public void ToDecimal_ThenToMinor_RoundTrips(long minor)
    {
        Assert.Equal(minor, MercadoPagoAmounts.ToMinor(MercadoPagoAmounts.ToDecimal(minor, Pesos), Pesos));
        Assert.Equal(minor, MercadoPagoAmounts.ToMinor(MercadoPagoAmounts.ToDecimal(minor, WholePesos), WholePesos));
    }
}
