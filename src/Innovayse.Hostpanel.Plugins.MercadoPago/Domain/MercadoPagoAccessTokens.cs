using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// Checks an access token before it is put in a header, so a token of the wrong kind for the mode is refused before any
/// call. Mercado Pago has one API address for both modes, so the token is the only thing that separates a test purchase
/// from real money. The prefix cannot do it alone: the test credentials of a Checkout Pro application are the
/// credentials of a test seller account and start with the same <c>APP_USR-</c> as a production token, so such a token
/// has to be shown to belong to the right kind of account, in either mode, by the account itself.
/// </summary>
internal static class MercadoPagoAccessTokens
{
    /// <summary>
    /// The prefix of a production access token; the access token of a test seller account starts with it too.
    /// </summary>
    public const string ProductionPrefix = "APP_USR-";

    /// <summary>The prefix of the test credentials some Mercado Pago products still issue.</summary>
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
    /// test credentials or a token that looks like a production one, which is the access token of a test seller account
    /// only when <see cref="NeedsAccountProof"/> has been answered.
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

    /// <summary>
    /// Tells whether a token must have its account read before a payment is started with it. A token that looks like a
    /// production one is either a production token or the access token of a test seller account, and the prefix cannot
    /// tell which. In the test mode a production token pasted into the wrong setting would take real money while the
    /// plugin believes it is testing; in the live mode a test seller token would start payments that move no money.
    /// Either way the account has to say which it is (see <see cref="MercadoPagoAccount.SuitsMode"/>).
    /// </summary>
    /// <param name="token">The access token; never written to a log or a message.</param>
    /// <returns><see langword="true"/> for a production-looking token.</returns>
    public static bool NeedsAccountProof(string token)
    {
        return token.StartsWith(ProductionPrefix, StringComparison.Ordinal);
    }
}
