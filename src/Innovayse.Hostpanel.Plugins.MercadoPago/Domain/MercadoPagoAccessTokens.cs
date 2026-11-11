using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// Checks an access token before it is put in a header, so a token of the wrong kind for the mode is refused before any
/// call. Mercado Pago has one API address for both modes, so the token is the only thing that separates a test purchase
/// from real money.
/// </summary>
internal static class MercadoPagoAccessTokens
{
    /// <summary>The prefix of a production access token; the access token of a test user starts with it too.</summary>
    public const string ProductionPrefix = "APP_USR-";

    /// <summary>The prefix of the test credentials a Mercado Pago application offers.</summary>
    public const string TestPrefix = "TEST-";

    /// <summary>
    /// The punctuation a bearer token may contain besides letters and digits (RFC 6750, <c>b64token</c>).
    /// </summary>
    private const string AllowedPunctuation = "-._~+/=";

    /// <summary>
    /// Tells whether a token is something a bearer header can carry. A token with a space, a line break or another
    /// control character would be refused by the HTTP stack with a message that repeats it, so it is refused here,
    /// before any call, and never written anywhere.
    /// </summary>
    /// <param name="token">The access token; never written to a log or a message.</param>
    /// <returns>
    /// <see langword="true"/> when the token is not empty and holds only ASCII letters, digits and <c>-._~+/=</c>.
    /// </returns>
    public static bool IsWellFormed(string token)
    {
        return token.Length > 0 && token.All(c => char.IsAsciiLetterOrDigit(c) || AllowedPunctuation.Contains(c));
    }

    /// <summary>
    /// Tells whether a token may be used in a mode. Production needs a token that starts with
    /// <see cref="ProductionPrefix"/>, so test credentials are never sent as production ones. The test mode takes the
    /// test credentials or the access token of a test user, which looks like a production token.
    /// </summary>
    /// <param name="mode">The configured mode.</param>
    /// <param name="token">The access token; never written to a log or a message.</param>
    /// <returns><see langword="true"/> when the token is well formed and of a kind the mode accepts.</returns>
    public static bool Suits(MercadoPagoMode mode, string token)
    {
        if (!IsWellFormed(token))
        {
            return false;
        }

        return mode switch
        {
            MercadoPagoMode.Test => token.StartsWith(TestPrefix, StringComparison.Ordinal)
                || token.StartsWith(ProductionPrefix, StringComparison.Ordinal),
            MercadoPagoMode.Live => token.StartsWith(ProductionPrefix, StringComparison.Ordinal),
            _ => false,
        };
    }
}
