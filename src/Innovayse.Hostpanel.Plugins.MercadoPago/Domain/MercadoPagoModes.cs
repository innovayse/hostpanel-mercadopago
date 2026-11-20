using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>The words of the <c>mode</c> setting and the relation between the two modes.</summary>
internal static class MercadoPagoModes
{
    /// <summary>The <c>mode</c> setting value that selects the access token of a test user.</summary>
    public const string TestName = "test";

    /// <summary>The <c>mode</c> setting value that selects the production access token.</summary>
    public const string LiveName = "live";

    /// <summary>
    /// Reads the <c>mode</c> setting; an empty one means test, so a half-configured plugin moves no real money.
    /// </summary>
    /// <param name="raw">The setting as typed, without the spaces around it; may be <see langword="null"/>.</param>
    /// <returns>The mode, or <see langword="null"/> when the setting holds a word that is not a mode.</returns>
    public static MercadoPagoMode? Parse(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return MercadoPagoMode.Test;
        }

        return raw.ToLowerInvariant() switch
        {
            TestName => MercadoPagoMode.Test,
            LiveName => MercadoPagoMode.Live,
            _ => null,
        };
    }

    /// <summary>Gets the name of a mode as the <c>mode</c> setting writes it.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static string NameOf(MercadoPagoMode mode)
    {
        return mode switch
        {
            MercadoPagoMode.Test => TestName,
            MercadoPagoMode.Live => LiveName,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a Mercado Pago mode."),
        };
    }

    /// <summary>Gets the mode that is not the given one.</summary>
    /// <param name="mode">The mode.</param>
    /// <returns>The other mode.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode"/> is not a defined mode.</exception>
    public static MercadoPagoMode Other(MercadoPagoMode mode)
    {
        return mode switch
        {
            MercadoPagoMode.Test => MercadoPagoMode.Live,
            MercadoPagoMode.Live => MercadoPagoMode.Test,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a Mercado Pago mode."),
        };
    }
}
