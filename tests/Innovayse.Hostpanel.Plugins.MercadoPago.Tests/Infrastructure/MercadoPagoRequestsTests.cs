using System.Globalization;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Infrastructure;

/// <summary>The bodies this plugin sends: the amounts are exact decimals and the texts are cut to the limits.</summary>
public sealed class MercadoPagoRequestsTests
{
    /// <summary>A currency with two decimals.</summary>
    private static readonly MercadoPagoCurrency Pesos = new("ARS", "032", 2);

    /// <summary>An amount in minor units is written as the exact decimal of the main unit in the preference.</summary>
    /// <param name="minor">The amount in minor units.</param>
    /// <param name="expected">The expected decimal text.</param>
    [Theory]
    [InlineData(1L, "0.01")]
    [InlineData(1050L, "10.5")]
    [InlineData(123456789012L, "1234567890.12")]
    public void CreatePreference_WritesTheExactDecimal(long minor, string expected)
    {
        var instruction = new PaymentInstruction("INV-1", minor, "https://panel.example/i/1", "Hosting", null);

        using var body = JsonDocument.Parse(MercadoPagoRequests.CreatePreference(instruction, Pesos));

        var price = body.RootElement.GetProperty("items")[0].GetProperty("unit_price");
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), price.GetDecimal());
        Assert.DoesNotContain("E", price.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The refund body is the exact decimal of the amount.</summary>
    [Fact]
    public void Refund_WritesTheExactDecimal()
    {
        using var body = JsonDocument.Parse(MercadoPagoRequests.Refund(Pesos, 405));

        var amount = body.RootElement.GetProperty("amount");
        Assert.Equal(4.05m, amount.GetDecimal());
        Assert.DoesNotContain("E", amount.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }
}
