using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Payment;
using Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Application;

/// <summary>
/// The settings that shape the checkout page and the end of an order: what reaches the preference, what is refused
/// before any call, and how the lifetime and the grace period change when an order ends.
/// </summary>
public sealed class MercadoPagoCheckoutConfigurationTests
{
    /// <summary>A payment of 10.50 pesos for the sample order.</summary>
    private static readonly PaymentInstruction Instruction =
        new(MercadoPagoSamples.OrderReference, 1050, "https://panel.example/i/1", "Hosting", null);

    /// <summary>Starts a payment on a harness with the given settings and reads the preference that was sent.</summary>
    /// <param name="settings">The settings to replace.</param>
    /// <returns>The body of the preference that was sent.</returns>
    private static async Task<JsonDocument> SentPreferenceAsync(params (string Key, string? Value)[] settings)
    {
        var harness = GatewayHarness.With(settings).PreferenceCreated();

        await harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None);

        return JsonDocument.Parse(harness.Handler.Requests.Single().Body);
    }

    /// <summary>With no checkout setting the preference carries none of the optional members.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithoutCheckoutSettings_LeavesTheOptionalMembersOut()
    {
        using var body = await SentPreferenceAsync();

        var root = body.RootElement;
        Assert.False(root.TryGetProperty("payment_methods", out _));
        Assert.False(root.TryGetProperty("statement_descriptor", out _));
        Assert.False(root.TryGetProperty("binary_mode", out _));
    }

    /// <summary>Every checkout setting reaches the preference under the name of the Preferences API.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithCheckoutSettings_WritesThemOnThePreference()
    {
        using var body = await SentPreferenceAsync(
            (MercadoPagoConfigKeys.ExcludedPaymentTypes, "ticket, atm"),
            (MercadoPagoConfigKeys.ExcludedPaymentMethods, "visa"),
            (MercadoPagoConfigKeys.MaxInstallments, "12"),
            (MercadoPagoConfigKeys.DefaultInstallments, "3"),
            (MercadoPagoConfigKeys.StatementDescriptor, " EXAMPLE HOSTING "),
            (MercadoPagoConfigKeys.BinaryMode, "TRUE"));

        var root = body.RootElement;
        var methods = root.GetProperty("payment_methods");
        Assert.Equal(
            new[] { "ticket", "atm" },
            methods.GetProperty("excluded_payment_types").EnumerateArray().Select(e => e.GetProperty("id").GetString()));
        Assert.Equal(
            new[] { "visa" },
            methods.GetProperty("excluded_payment_methods").EnumerateArray().Select(e => e.GetProperty("id").GetString()));
        Assert.Equal(12, methods.GetProperty("installments").GetInt32());
        Assert.Equal(3, methods.GetProperty("default_installments").GetInt32());
        Assert.Equal("EXAMPLE HOSTING", root.GetProperty("statement_descriptor").GetString());
        Assert.True(root.GetProperty("binary_mode").GetBoolean());
    }

    /// <summary>
    /// Only the settings that are set reach the <c>payment_methods</c> member: installments alone write no exclusion list.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithInstallmentsOnly_WritesNoExclusionList()
    {
        using var body = await SentPreferenceAsync((MercadoPagoConfigKeys.MaxInstallments, "6"));

        var methods = body.RootElement.GetProperty("payment_methods");
        Assert.Equal(new[] { "installments" }, methods.EnumerateObject().Select(p => p.Name).ToArray());
    }

    /// <summary>A binary mode switched off writes nothing.</summary>
    /// <param name="value">The setting value.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("false")]
    [InlineData("")]
    [InlineData(null)]
    public async Task CreatePaymentAsync_WithBinaryModeOff_WritesNothing(string? value)
    {
        using var body = await SentPreferenceAsync((MercadoPagoConfigKeys.BinaryMode, value));

        Assert.False(body.RootElement.TryGetProperty("binary_mode", out _));
    }

    /// <summary>The checkout lifetime in hours moves the expiry of the preference.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WithALifetime_ExpiresThePageThatManyHoursAhead()
    {
        using var body = await SentPreferenceAsync((MercadoPagoConfigKeys.CheckoutLifetimeHours, "24"));

        Assert.Equal(
            "2026-11-13T10:00:00.000+00:00",
            body.RootElement.GetProperty("expiration_date_to").GetString());
    }

    /// <summary>
    /// A setting that is not allowed is refused before any call, and the message names the setting and no token.
    /// </summary>
    /// <param name="key">The setting key.</param>
    /// <param name="value">The setting value.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("checkout_lifetime_hours", "0")]
    [InlineData("checkout_lifetime_hours", "721")]
    [InlineData("checkout_lifetime_hours", "seven")]
    [InlineData("checkout_lifetime_hours", "1.5")]
    [InlineData("expiry_grace_minutes", "-1")]
    [InlineData("expiry_grace_minutes", "1441")]
    [InlineData("max_installments", "0")]
    [InlineData("max_installments", "37")]
    [InlineData("default_installments", "x")]
    [InlineData("excluded_payment_types", "Ticket")]
    [InlineData("excluded_payment_types", "ticket,,atm")]
    [InlineData("excluded_payment_methods", "visa,visa")]
    [InlineData("excluded_payment_methods", "master card")]
    [InlineData("statement_descriptor", "ABCDEFGHIJKLMNOPQ")]
    [InlineData("binary_mode", "yes")]
    public async Task CreatePaymentAsync_WithAnInvalidCheckoutSetting_RefusesBeforeAnyCall(string key, string value)
    {
        var harness = GatewayHarness.With(key, value);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Contains(key, ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(GatewayHarness.TestToken, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>The installments the page preselects may not be more than the most it offers.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CreatePaymentAsync_WhenTheDefaultInstallmentsExceedTheMost_RefusesBeforeAnyCall()
    {
        var harness = GatewayHarness.With(
            (MercadoPagoConfigKeys.MaxInstallments, "3"),
            (MercadoPagoConfigKeys.DefaultInstallments, "6"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.CreatePaymentAsync(Instruction, CancellationToken.None));

        Assert.Contains(MercadoPagoConfigKeys.DefaultInstallments, ex.Message, StringComparison.Ordinal);
        Assert.Empty(harness.Handler.Requests);
    }

    /// <summary>
    /// A status read needs only the grace setting: a bad setting that only a new payment uses does not stop it.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_WithAnUnrelatedBadCheckoutSetting_StillReads()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.StatementDescriptor, new string('x', 40))
            .Payments(MercadoPagoSamples.Payment());

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(GatewayPaymentState.Paid, status.State);
    }

    /// <summary>
    /// The grace setting decides when an unpaid order whose page expired is declined: a page that expired half an hour
    /// ago keeps the order pending under the default hour of grace and ends it under a grace of ten minutes.
    /// </summary>
    /// <param name="graceMinutes">The grace setting; empty for the default.</param>
    /// <param name="expected">The state the order is in.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("", GatewayPaymentState.Pending)]
    [InlineData("60", GatewayPaymentState.Pending)]
    [InlineData("31", GatewayPaymentState.Pending)]
    [InlineData("30", GatewayPaymentState.Declined)]
    [InlineData("10", GatewayPaymentState.Declined)]
    [InlineData("0", GatewayPaymentState.Declined)]
    public async Task GetStatusAsync_UsesTheGraceSetting_ToEndAnOrderWhosePageExpired(
        string graceMinutes,
        GatewayPaymentState expected)
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.ExpiryGraceMinutes, graceMinutes)
            .Payments()
            .Preferences(MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.JustExpired));

        var status = await harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None);

        Assert.Equal(expected, status.State);
    }

    /// <summary>A bad grace setting is refused when the status needs it, with the setting named.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetStatusAsync_WithABadGraceSetting_RefusesAndNamesIt()
    {
        var harness = GatewayHarness.With(MercadoPagoConfigKeys.ExpiryGraceMinutes, "soon")
            .Payments()
            .Preferences(MercadoPagoSamples.PreferenceEntry(MercadoPagoSamples.JustExpired));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => harness.Gateway.GetStatusAsync(MercadoPagoSamples.OrderReference, CancellationToken.None));

        Assert.Contains(MercadoPagoConfigKeys.ExpiryGraceMinutes, ex.Message, StringComparison.Ordinal);
    }
}
