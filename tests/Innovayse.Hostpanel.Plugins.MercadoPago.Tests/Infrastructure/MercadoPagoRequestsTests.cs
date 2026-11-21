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
    private static readonly MercadoPagoCurrency Pesos = new("ARS", "032");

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
            MercadoPagoRequests.CreatePreference(
                instruction, Pesos, MercadoPagoSamples.Instant, MercadoPagoSamples.DefaultCheckout));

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
            MercadoPagoRequests.CreatePreference(
                instruction, Pesos, MercadoPagoSamples.Instant, MercadoPagoSamples.DefaultCheckout));

        var root = body.RootElement;
        Assert.True(root.GetProperty("expires").GetBoolean());
        Assert.Equal("2026-11-12T10:00:00.000+00:00", root.GetProperty("expiration_date_from").GetString());
        Assert.Equal("2026-11-19T10:00:00.000+00:00", root.GetProperty("expiration_date_to").GetString());
    }

    /// <summary>The expiry follows the lifetime the merchant chose, counted from the moment the preference is made.</summary>
    [Fact]
    public void CreatePreference_WritesTheExpiryOfTheChosenLifetime()
    {
        var instruction = new PaymentInstruction("INV-1", 100, "https://panel.example/i/1", "Hosting", null);
        var checkout = MercadoPagoSamples.DefaultCheckout with { Lifetime = TimeSpan.FromHours(36) };

        using var body = JsonDocument.Parse(
            MercadoPagoRequests.CreatePreference(instruction, Pesos, MercadoPagoSamples.Instant, checkout));

        Assert.Equal("2026-11-13T22:00:00.000+00:00", body.RootElement.GetProperty("expiration_date_to").GetString());
    }

    /// <summary>
    /// The merchant's choices are written under the names of the Preferences API, after the members that are always
    /// there, and the lists of excluded ids are lists of objects with an <c>id</c>.
    /// </summary>
    [Fact]
    public void CreatePreference_WithChoices_WritesThemAfterTheDocumentedMembers()
    {
        var instruction = new PaymentInstruction("INV-1", 100, "https://panel.example/i/1", "Hosting", null);
        var checkout = MercadoPagoSamples.DefaultCheckout with
        {
            ExcludedPaymentTypes = ["ticket"],
            ExcludedPaymentMethods = ["visa", "master"],
            MaxInstallments = 12,
            DefaultInstallments = 3,
            StatementDescriptor = "EXAMPLE",
            BinaryMode = true,
        };

        using var body = JsonDocument.Parse(
            MercadoPagoRequests.CreatePreference(instruction, Pesos, MercadoPagoSamples.Instant, checkout));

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
                "payment_methods",
                "statement_descriptor",
                "binary_mode",
            },
            root.EnumerateObject().Select(p => p.Name).ToArray());
        var methods = root.GetProperty("payment_methods");
        Assert.Equal(
            new[] { "excluded_payment_methods", "excluded_payment_types", "installments", "default_installments" },
            methods.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(
            new[] { "visa", "master" },
            methods.GetProperty("excluded_payment_methods").EnumerateArray().Select(e => e.GetProperty("id").GetString()));
        Assert.Equal("ticket", methods.GetProperty("excluded_payment_types")[0].GetProperty("id").GetString());
        Assert.Equal("EXAMPLE", root.GetProperty("statement_descriptor").GetString());
        Assert.True(root.GetProperty("binary_mode").GetBoolean());
    }

    /// <summary>Ending a preference writes that it expires, and when, and nothing else.</summary>
    [Fact]
    public void EndPreference_WritesTheExpiryAndNothingElse()
    {
        using var body = JsonDocument.Parse(MercadoPagoRequests.EndPreference(MercadoPagoSamples.Instant));

        var root = body.RootElement;
        Assert.Equal(new[] { "expires", "expiration_date_to" }, root.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.True(root.GetProperty("expires").GetBoolean());
        Assert.Equal("2026-11-12T10:00:00.000+00:00", root.GetProperty("expiration_date_to").GetString());
    }

    /// <summary>The path of a preference escapes the id, so it can never change the path.</summary>
    [Fact]
    public void PreferenceOf_EscapesTheId()
    {
        Assert.Equal("/checkout/preferences/100-abc", MercadoPagoEndpoints.PreferenceOf("100-abc"));
        Assert.Equal("/checkout/preferences/a%2Fb%3Fc", MercadoPagoEndpoints.PreferenceOf("a/b?c"));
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
            MercadoPagoRequests.CreatePreference(
                instruction, Pesos, MercadoPagoSamples.Instant, MercadoPagoSamples.DefaultCheckout));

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
        Assert.All(backUrls.EnumerateObject(), url => Assert.Equal("https://panel.example/i/1", url.Value.GetString()));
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

    /// <summary>
    /// Several invoice lines that add up to the amount become several items, each with its quantity and its exact unit
    /// price.
    /// </summary>
    [Fact]
    public void CreatePreference_WithInvoiceLines_WritesOneItemPerLine()
    {
        var instruction = new PaymentInstruction("INV-1", 1550, "https://panel.example/i/1", "Hosting", null)
        {
            Lines = [new PaymentInvoiceLine("Plan", 2, 500), new PaymentInvoiceLine("Domain", 1, 550)],
        };

        using var body = JsonDocument.Parse(
            MercadoPagoRequests.CreatePreference(
                instruction, Pesos, MercadoPagoSamples.Instant, MercadoPagoSamples.DefaultCheckout));

        var items = body.RootElement.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal("Plan", items[0].GetProperty("title").GetString());
        Assert.Equal(2, items[0].GetProperty("quantity").GetInt32());
        Assert.Equal(5.00m, items[0].GetProperty("unit_price").GetDecimal());
        Assert.Equal("Domain", items[1].GetProperty("title").GetString());
        Assert.Equal(5.50m, items[1].GetProperty("unit_price").GetDecimal());
    }

    /// <summary>The payer is written with what is known, an identification included, and left out when nothing is.</summary>
    [Fact]
    public void CreatePreference_WritesThePayerOnlyWhenSomethingIsKnown()
    {
        var known = new PaymentInstruction(
            "INV-1", 100, "https://panel.example/i/1", "Hosting", null, PayerEmail: "a@b.example")
        {
            PayerName = "Ana Silva",
            BillingCountry = "BR",
            ClientTaxId = "191.191.191-00",
        };
        var unknown = new PaymentInstruction("INV-1", 100, "https://panel.example/i/1", "Hosting", null);

        using var withPayer = JsonDocument.Parse(
            MercadoPagoRequests.CreatePreference(
                known, Pesos, MercadoPagoSamples.Instant, MercadoPagoSamples.DefaultCheckout));
        using var withoutPayer = JsonDocument.Parse(
            MercadoPagoRequests.CreatePreference(
                unknown, Pesos, MercadoPagoSamples.Instant, MercadoPagoSamples.DefaultCheckout));

        var payer = withPayer.RootElement.GetProperty("payer");
        Assert.Equal(
            new[] { "email", "name", "identification" },
            payer.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("a@b.example", payer.GetProperty("email").GetString());
        Assert.Equal("Ana Silva", payer.GetProperty("name").GetString());
        Assert.Equal("CPF", payer.GetProperty("identification").GetProperty("type").GetString());
        Assert.Equal("19119119100", payer.GetProperty("identification").GetProperty("number").GetString());
        Assert.False(withoutPayer.RootElement.TryGetProperty("payer", out _));
    }

    /// <summary>The notification address is written when given and left out otherwise.</summary>
    [Fact]
    public void CreatePreference_WritesTheNotificationUrlOnlyWhenGiven()
    {
        var instruction = new PaymentInstruction("INV-1", 100, "https://panel.example/i/1", "Hosting", null);
        const string url = "https://panel.example/api/plugins/mercadopago/callback/webhook";

        using var with = JsonDocument.Parse(
            MercadoPagoRequests.CreatePreference(
                instruction, Pesos, MercadoPagoSamples.Instant, MercadoPagoSamples.DefaultCheckout, url));
        using var without = JsonDocument.Parse(
            MercadoPagoRequests.CreatePreference(
                instruction, Pesos, MercadoPagoSamples.Instant, MercadoPagoSamples.DefaultCheckout));

        Assert.Equal(url, with.RootElement.GetProperty("notification_url").GetString());
        Assert.False(without.RootElement.TryGetProperty("notification_url", out _));
    }

    /// <summary>With the due date switch on, the preference expires at the due date of the invoice.</summary>
    [Fact]
    public void CreatePreference_WithTheDueDateSwitch_ExpiresAtTheDueDate()
    {
        var instruction = new PaymentInstruction("INV-1", 100, "https://panel.example/i/1", "Hosting", null)
        {
            DueAt = MercadoPagoSamples.Instant.AddDays(2),
        };
        var checkout = MercadoPagoSamples.DefaultCheckout with { ExpireAtDueDate = true };

        using var body = JsonDocument.Parse(
            MercadoPagoRequests.CreatePreference(instruction, Pesos, MercadoPagoSamples.Instant, checkout));

        Assert.Equal("2026-11-14T10:00:00.000+00:00", body.RootElement.GetProperty("expiration_date_to").GetString());
    }
}
