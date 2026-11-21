using System.Globalization;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Infrastructure.Configuration;

/// <summary>
/// Reads and checks the plugin's settings: the mode, the currency, the access token of a mode and the checkout
/// choices. It is the one place that knows the setting keys and what each may hold, so the gateway asks it for typed,
/// checked values and a refused setting always raises the same error that names the setting and never a token.
/// </summary>
internal sealed class MercadoPagoSettingsReader
{
    /// <summary>The currency used until an administrator picks another.</summary>
    private const string DefaultCurrency = "ARS";

    /// <summary>The text a switched on <c>binary_mode</c> setting holds.</summary>
    private const string TrueText = "true";

    /// <summary>The text a switched off <c>binary_mode</c> setting holds.</summary>
    private const string FalseText = "false";

    /// <summary>Reads one setting of the plugin by its key.</summary>
    private readonly Func<string, string?> _read;

    /// <summary>Initializes the reader.</summary>
    /// <param name="read">Reads one setting of the plugin by its key, <see langword="null"/> when it is not saved.</param>
    public MercadoPagoSettingsReader(Func<string, string?> read)
    {
        _read = read;
    }

    /// <summary>Gets the setting key that holds the access token of a mode.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The setting key.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static string AccessTokenKey(MercadoPagoMode mode)
    {
        return mode switch
        {
            MercadoPagoMode.Test => MercadoPagoConfigKeys.TestAccessToken,
            MercadoPagoMode.Live => MercadoPagoConfigKeys.LiveAccessToken,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a Mercado Pago mode."),
        };
    }

    /// <summary>Reads the <c>mode</c> setting; an empty one means test, so a half-configured plugin moves no real money.</summary>
    /// <returns>The mode.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting holds something other than <c>test</c> or <c>live</c>.
    /// </exception>
    public MercadoPagoMode Mode()
    {
        return MercadoPagoModes.Parse(_read(MercadoPagoConfigKeys.Mode)?.Trim())
            ?? throw new InvalidOperationException(
                $"Mercado Pago: the '{MercadoPagoConfigKeys.Mode}' setting must be '{MercadoPagoModes.TestName}' "
                + $"or '{MercadoPagoModes.LiveName}'.");
    }

    /// <summary>Reads the <c>currency</c> setting, defaulting to Argentine pesos.</summary>
    /// <returns>The currency.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting names a currency this plugin does not charge in.
    /// </exception>
    public MercadoPagoCurrency Currency()
    {
        var raw = _read(MercadoPagoConfigKeys.Currency);
        var alpha = string.IsNullOrWhiteSpace(raw) ? DefaultCurrency : raw.Trim();
        return MercadoPagoCurrencies.FromSetting(alpha)
            ?? throw new InvalidOperationException(
                $"Mercado Pago: '{alpha}' is not a currency this plugin charges in.");
    }

    /// <summary>
    /// Reads the access token of a mode and refuses it before any call when the credentials of the two modes cannot be
    /// told apart, or when the token is missing or malformed.
    /// </summary>
    /// <param name="mode">The mode whose access token is read.</param>
    /// <returns>The trimmed access token.</returns>
    /// <exception cref="InvalidOperationException">
    /// The token of the mode is missing, is not of a kind the mode accepts, or is the same as the token saved for the
    /// other mode of the plugin.
    /// </exception>
    public string AccessToken(MercadoPagoMode mode)
    {
        var settingKey = AccessTokenKey(mode);
        var token = SavedAccessToken(mode)
            ?? throw new InvalidOperationException($"Mercado Pago: '{settingKey}' setting is required.");

        // Test credentials in live mode, a malformed token, or one token in both settings is refused before any call;
        // the message names the setting, never the token.
        if (!MercadoPagoAccessTokens.Suits(mode, token))
        {
            throw new InvalidOperationException(
                $"Mercado Pago: the '{settingKey}' setting does not suit the '{MercadoPagoConfigKeys.Mode}' setting "
                + $"({MercadoPagoModes.NameOf(mode)}): an access token starts with "
                + $"{MercadoPagoAccessTokens.ProductionPrefix} (production, or a test seller account in test mode) or "
                + $"{MercadoPagoAccessTokens.TestPrefix} (test credentials, test mode only).");
        }

        var other = SavedAccessToken(MercadoPagoModes.Other(mode));
        if (string.Equals(token, other, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Mercado Pago: the '{MercadoPagoConfigKeys.TestAccessToken}' "
                + $"and '{MercadoPagoConfigKeys.LiveAccessToken}' settings hold the same token, "
                + "so test and live cannot be told apart.");
        }

        return token;
    }

    /// <summary>
    /// Reads how long after its expiry a checkout page still counts as payable when an order is judged lost. It is read
    /// on its own because a status read needs only this one, and must not fail on a setting that only a new payment
    /// uses.
    /// </summary>
    /// <returns>The grace period; one hour when the setting is empty.</returns>
    /// <exception cref="InvalidOperationException">
    /// The setting is not a whole number of minutes within the limits.
    /// </exception>
    public TimeSpan ExpiryGrace()
    {
        var minutes = WholeNumber(
            MercadoPagoConfigKeys.ExpiryGraceMinutes, 0, MercadoPagoCheckoutSettings.MaxExpiryGraceMinutes)
            ?? MercadoPagoCheckoutSettings.DefaultExpiryGraceMinutes;
        return TimeSpan.FromMinutes(minutes);
    }

    /// <summary>
    /// Reads the settings that shape the checkout page and the end of an order. All of them are optional, and an empty
    /// one keeps the default: a seven day page, an hour of grace, no method left out, no installment choice, no
    /// descriptor and no binary mode.
    /// </summary>
    /// <returns>The checked settings.</returns>
    /// <exception cref="InvalidOperationException">A setting holds a value that is not allowed.</exception>
    public MercadoPagoCheckoutSettings Checkout()
    {
        var lifetimeHours = WholeNumber(
            MercadoPagoConfigKeys.CheckoutLifetimeHours,
            MercadoPagoCheckoutSettings.MinLifetimeHours,
            MercadoPagoCheckoutSettings.MaxLifetimeHours)
            ?? MercadoPagoCheckoutSettings.DefaultLifetimeHours;
        var maxInstallments = WholeNumber(
            MercadoPagoConfigKeys.MaxInstallments,
            MercadoPagoCheckoutSettings.MinInstallments,
            MercadoPagoCheckoutSettings.MaxInstallmentsLimit);
        var defaultInstallments = WholeNumber(
            MercadoPagoConfigKeys.DefaultInstallments,
            MercadoPagoCheckoutSettings.MinInstallments,
            MercadoPagoCheckoutSettings.MaxInstallmentsLimit);
        if (maxInstallments is { } most && defaultInstallments is { } preselected && preselected > most)
        {
            throw new InvalidOperationException(
                $"Mercado Pago: the '{MercadoPagoConfigKeys.DefaultInstallments}' setting must not be more than the "
                + $"'{MercadoPagoConfigKeys.MaxInstallments}' setting.");
        }

        return new MercadoPagoCheckoutSettings(
            TimeSpan.FromHours(lifetimeHours),
            ExpiryGrace(),
            IdList(MercadoPagoConfigKeys.ExcludedPaymentTypes),
            IdList(MercadoPagoConfigKeys.ExcludedPaymentMethods),
            maxInstallments,
            defaultInstallments,
            StatementDescriptor(),
            Switch(MercadoPagoConfigKeys.BinaryMode),
            Switch(MercadoPagoConfigKeys.ExpireAtDueDate));
    }

    /// <summary>Reads the secret that signs the notifications of the Mercado Pago application.</summary>
    /// <returns>The trimmed secret, or <see langword="null"/> when the setting is empty.</returns>
    public string? WebhookSecret()
    {
        var value = _read(MercadoPagoConfigKeys.WebhookSecret)?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>Reads the access token saved for a mode, without the spaces a pasted token often carries.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The trimmed token, or <see langword="null"/> when the setting is empty.</returns>
    private string? SavedAccessToken(MercadoPagoMode mode)
    {
        var value = _read(AccessTokenKey(mode))?.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>Reads an optional whole number setting.</summary>
    /// <param name="key">The setting key.</param>
    /// <param name="minimum">The smallest value allowed.</param>
    /// <param name="maximum">The largest value allowed.</param>
    /// <returns>The number, or <see langword="null"/> when the setting is empty.</returns>
    /// <exception cref="InvalidOperationException">The setting is not a whole number within the limits.</exception>
    private int? WholeNumber(string key, int minimum, int maximum)
    {
        var raw = _read(key)?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return null;
        }

        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || number < minimum
            || number > maximum)
        {
            throw new InvalidOperationException(
                $"Mercado Pago: the '{key}' setting must be a whole number from {minimum} to {maximum}.");
        }

        return number;
    }

    /// <summary>Reads an optional setting that lists payment type or payment method ids.</summary>
    /// <param name="key">The setting key.</param>
    /// <returns>The ids; empty when the setting is empty.</returns>
    /// <exception cref="InvalidOperationException">The setting is not a list of plain ids.</exception>
    private IReadOnlyList<string> IdList(string key)
    {
        return MercadoPagoPaymentMethodIds.TryParse(_read(key), out var ids)
            ? ids
            : throw new InvalidOperationException(
                $"Mercado Pago: the '{key}' setting must be a comma separated list of lower case ids, at most "
                + $"{MercadoPagoPaymentMethodIds.MaxIds}, each without repeats.");
    }

    /// <summary>Reads the optional statement descriptor.</summary>
    /// <returns>The trimmed text, or <see langword="null"/> when the setting is empty.</returns>
    /// <exception cref="InvalidOperationException">The text is longer than Mercado Pago accepts.</exception>
    private string? StatementDescriptor()
    {
        var value = _read(MercadoPagoConfigKeys.StatementDescriptor)?.Trim();
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return value.Length <= MercadoPagoCheckoutSettings.MaxStatementDescriptorLength
            ? value
            : throw new InvalidOperationException(
                $"Mercado Pago: the '{MercadoPagoConfigKeys.StatementDescriptor}' setting must be at most "
                + $"{MercadoPagoCheckoutSettings.MaxStatementDescriptorLength} characters.");
    }

    /// <summary>Reads an optional switch setting; empty means off.</summary>
    /// <param name="key">The setting key.</param>
    /// <returns><see langword="true"/> when the switch is on.</returns>
    /// <exception cref="InvalidOperationException">The setting is neither <c>true</c> nor <c>false</c>.</exception>
    private bool Switch(string key)
    {
        var raw = _read(key)?.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return false;
        }

        return raw.ToLowerInvariant() switch
        {
            TrueText => true,
            FalseText => false,
            _ => throw new InvalidOperationException(
                $"Mercado Pago: the '{key}' setting must be '{TrueText}' or '{FalseText}'."),
        };
    }
}
