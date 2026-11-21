using System.Security.Cryptography;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// Checks the <c>x-signature</c> header of a Mercado Pago notification. The header reads
/// <c>ts=&lt;timestamp&gt;,v1=&lt;hex&gt;</c>;
/// the hex is the HMAC SHA256, keyed with the secret of the application, of the text
/// <c>id:&lt;data.id&gt;;request-id:&lt;x-request-id&gt;;ts:&lt;timestamp&gt;;</c>, where the id is the <c>data.id</c> query
/// parameter (lower cased when it is only letters and digits) and a part whose value is absent is left out. It is pure:
/// no clock and no input or output.
/// </summary>
internal static class MercadoPagoWebhookSignature
{
    /// <summary>The key of the timestamp in the header.</summary>
    private const string TimestampKey = "ts";

    /// <summary>The key of the signature in the header.</summary>
    private const string SignatureKey = "v1";

    /// <summary>The separator of the parts of the header.</summary>
    private const char PartSeparator = ',';

    /// <summary>The separator of a key and its value in a part of the header.</summary>
    private const char KeyValueSeparator = '=';

    /// <summary>Tells whether a notification carries a signature made with the secret.</summary>
    /// <param name="secret">The secret of the application; blank never matches.</param>
    /// <param name="signatureHeader">The <c>x-signature</c> header, or <see langword="null"/> when there is none.</param>
    /// <param name="requestId">The <c>x-request-id</c> header, or <see langword="null"/> when there is none.</param>
    /// <param name="dataId">The <c>data.id</c> query parameter, or <see langword="null"/> when there is none.</param>
    /// <returns><see langword="true"/> only when the header is well formed and its signature is the expected one.</returns>
    public static bool IsValid(string? secret, string? signatureHeader, string? requestId, string? dataId)
    {
        if (string.IsNullOrWhiteSpace(secret) || !TryRead(signatureHeader, out var timestamp, out var signature))
        {
            return false;
        }

        byte[] given;
        try
        {
            given = Convert.FromHexString(signature);
        }
        catch (FormatException)
        {
            return false;
        }

        var expected = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(Manifest(dataId, requestId, timestamp)));
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }

    /// <summary>Builds the signed text, leaving out the parts whose value is absent.</summary>
    /// <param name="dataId">The <c>data.id</c> query parameter, or <see langword="null"/>.</param>
    /// <param name="requestId">The <c>x-request-id</c> header, or <see langword="null"/>.</param>
    /// <param name="timestamp">The timestamp of the header.</param>
    /// <returns>The text.</returns>
    private static string Manifest(string? dataId, string? requestId, string timestamp)
    {
        var text = new StringBuilder();
        if (!string.IsNullOrEmpty(dataId))
        {
            var id = dataId.All(char.IsAsciiLetterOrDigit) ? dataId.ToLowerInvariant() : dataId;
            text.Append("id:").Append(id).Append(';');
        }

        if (!string.IsNullOrEmpty(requestId))
        {
            text.Append("request-id:").Append(requestId).Append(';');
        }

        return text.Append("ts:").Append(timestamp).Append(';').ToString();
    }

    /// <summary>Reads the timestamp and the signature of the header; a key given twice makes it unreadable.</summary>
    /// <param name="header">The header text.</param>
    /// <param name="timestamp">The timestamp when the header is readable.</param>
    /// <param name="signature">The signature hex when the header is readable.</param>
    /// <returns><see langword="true"/> when the header holds exactly one non empty timestamp and signature.</returns>
    private static bool TryRead(string? header, out string timestamp, out string signature)
    {
        timestamp = string.Empty;
        signature = string.Empty;
        if (string.IsNullOrWhiteSpace(header))
        {
            return false;
        }

        string? foundTimestamp = null;
        string? foundSignature = null;
        foreach (var part in header.Split(PartSeparator))
        {
            var split = part.IndexOf(KeyValueSeparator);
            if (split <= 0)
            {
                continue;
            }

            var key = part[..split].Trim();
            var value = part[(split + 1)..].Trim();
            if (key == TimestampKey)
            {
                if (foundTimestamp is not null)
                {
                    return false;
                }

                foundTimestamp = value;
            }
            else if (key == SignatureKey)
            {
                if (foundSignature is not null)
                {
                    return false;
                }

                foundSignature = value;
            }
        }

        if (string.IsNullOrEmpty(foundTimestamp) || string.IsNullOrEmpty(foundSignature))
        {
            return false;
        }

        timestamp = foundTimestamp;
        signature = foundSignature;
        return true;
    }
}
