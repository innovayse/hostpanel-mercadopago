using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>Builds the idempotency keys Mercado Pago deduplicates a refund call by.</summary>
internal static class MercadoPagoRequestIds
{
    /// <summary>
    /// The separator between the fields that are hashed; none of them can contain a line break, so two different sets
    /// never hash alike.
    /// </summary>
    private const char FieldSeparator = '\n';

    /// <summary>
    /// Builds a key for one refund that cannot be retried. It is new on every call: two refunds of the same amount are
    /// both legitimate.
    /// </summary>
    /// <returns>The key, 43 characters of URL-safe base64.</returns>
    public static string ForRefund()
    {
        return Digest(Guid.NewGuid().ToString("N"));
    }

    /// <summary>
    /// Builds the key for a refund from the host's stable refund id. The host reuses the id on every retry of one
    /// refund and gives another refund another id, so a retry returns the first refund instead of making a second one.
    /// The payment and the amount are part of the digest, so a key is never reused for other content. The digest is
    /// whole, never cut, so two ids that share a beginning stay two operations.
    /// </summary>
    /// <param name="paymentId">The Mercado Pago payment the refund is made against.</param>
    /// <param name="refundId">The host's refund id, opaque ASCII of at most 64 characters.</param>
    /// <param name="amountMinor">The amount in minor units.</param>
    /// <returns>The key, 43 characters of URL-safe base64.</returns>
    /// <exception cref="ArgumentException"><paramref name="refundId"/> is null, empty or white space.</exception>
    public static string ForRefund(string paymentId, string refundId, long amountMinor)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refundId);
        var amount = amountMinor.ToString(CultureInfo.InvariantCulture);
        return Digest(string.Join(FieldSeparator, paymentId, refundId, amount));
    }

    /// <summary>Hashes a text to URL-safe base64 without padding.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The SHA-256 digest as 43 characters.</returns>
    private static string Digest(string text)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
