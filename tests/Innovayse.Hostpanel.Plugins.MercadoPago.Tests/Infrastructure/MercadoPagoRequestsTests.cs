using System.Globalization;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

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

        using var body = JsonDocument.Parse(
            MercadoPagoRequests.CreatePreference(instruction, Pesos, MercadoPagoSamples.Instant));

        var price = body.RootElement.GetProperty("items")[0].GetProperty("unit_price");
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), price.GetDecimal());
        Assert.DoesNotContain("E", price.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The preference expires after its lifetime, counted from the moment it is made. Its dates are written with an
    /// offset and milliseconds, as the Preferences API documents.
    /// </summary>
    [Fact]
    public void CreatePreference_WritesTheExpiry()
    {
        var instruction = new PaymentInstruction("INV-1", 100, "https://panel.example/i/1", "Hosting", null);

        using var body = JsonDocument.Parse(
            MercadoPagoRequests.CreatePreference(instruction, Pesos, MercadoPagoSamples.Instant));

        var root = body.RootElement;
        Assert.True(root.GetProperty("expires").GetBoolean());
        Assert.Equal("2026-11-12T10:00:00.000+00:00", root.GetProperty("expiration_date_from").GetString());
        Assert.Equal("2026-11-19T10:00:00.000+00:00", root.GetProperty("expiration_date_to").GetString());
        Assert.Equal(TimeSpan.FromDays(7), MercadoPagoRequests.PreferenceLifetime);
    }

    /// <summary>
    /// The preference body carries exactly the members of the Preferences API, under the names the typed wire records
    /// pin, and nothing else.
    /// </summary>
    [Fact]
    public void CreatePreference_WritesTheDocumentedMembers_AndNothingElse()
    {
        var instruction = new PaymentInstruction("INV-1", 1050, "https://panel.example/i/1", "Hosting", null);

        using var body = JsonDocument.Parse(
            MercadoPagoRequests.CreatePreference(instruction, Pesos, MercadoPagoSamples.Instant));

        var root = body.RootElement;
        Assert.Equal(
            new[]
            {
                "items",
                "external_reference",
                "back_urls",
                "auto_return",
                "expires",
                "expiration_date_from",
                "expiration_date_to",
            },
            root.EnumerateObject().Select(p => p.Name).ToArray());
        var item = Assert.Single(root.GetProperty("items").EnumerateArray());
        Assert.Equal(
            new[] { "title", "quantity", "currency_id", "unit_price" },
            item.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("Hosting", item.GetProperty("title").GetString());
        Assert.Equal(1, item.GetProperty("quantity").GetInt32());
        Assert.Equal("ARS", item.GetProperty("currency_id").GetString());
        Assert.Equal("INV-1", root.GetProperty("external_reference").GetString());
        Assert.Equal("approved", root.GetProperty("auto_return").GetString());
        var backUrls = root.GetProperty("back_urls");
        Assert.Equal(
            new[] { "success", "pending", "failure" },
            backUrls.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.All(
            backUrls.EnumerateObject(),
            url => Assert.Equal("https://panel.example/i/1", url.Value.GetString()));
    }

    /// <summary>The refund body holds the amount and nothing else.</summary>
    [Fact]
    public void Refund_WritesTheAmountAndNothingElse()
    {
        using var body = JsonDocument.Parse(MercadoPagoRequests.Refund(Pesos, 405));

        Assert.Equal(new[] { "amount" }, body.RootElement.EnumerateObject().Select(p => p.Name).ToArray());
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
