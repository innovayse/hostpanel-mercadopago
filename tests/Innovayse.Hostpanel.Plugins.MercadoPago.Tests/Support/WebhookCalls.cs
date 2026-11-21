using System.Security.Cryptography;
using System.Text;
using Hostpanel.Sdk.Plugins.Endpoints;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Host;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Support;

/// <summary>
/// Builds Mercado Pago notifications the way the vendor documents them, signed with a synthetic secret. The signed text
/// is written out here from the documentation and not taken from the code under test, so the two can disagree.
/// </summary>
internal static class WebhookCalls
{
    /// <summary>The synthetic webhook secret every signed call uses.</summary>
    public const string Secret = "whsec-TEST-VALUE";

    /// <summary>The <c>x-request-id</c> of a call.</summary>
    public const string RequestId = "bb56a2f1-6aae-46ac-982e-9dcd3581d08e";

    /// <summary>The timestamp of the signature.</summary>
    public const string Timestamp = "1742505638683";

    /// <summary>Signs a text the way Mercado Pago documents it: HMAC SHA256 in lower case hex.</summary>
    /// <param name="secret">The secret.</param>
    /// <param name="manifest">The text to sign.</param>
    /// <returns>The hex digest.</returns>
    public static string Sign(string secret, string manifest)
    {
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(manifest));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>Builds a correct <c>x-signature</c> header for the parts of a notification.</summary>
    /// <param name="secret">The secret.</param>
    /// <param name="dataId">The <c>data.id</c>, or <see langword="null"/> when the notification has none.</param>
    /// <param name="requestId">The request id, or <see langword="null"/> when the notification has none.</param>
    /// <returns>The header value.</returns>
    public static string SignatureHeader(string secret, string? dataId, string? requestId)
    {
        var manifest = (dataId is null ? string.Empty : $"id:{dataId.ToLowerInvariant()};")
            + (requestId is null ? string.Empty : $"request-id:{requestId};")
            + $"ts:{Timestamp};";
        return $"ts={Timestamp},v1={Sign(secret, manifest)}";
    }

    /// <summary>Builds a notification call with a correct signature.</summary>
    /// <param name="host">The host API bound to the call.</param>
    /// <param name="dataId">The payment id of the notification.</param>
    /// <param name="type">The <c>type</c> of the notification.</param>
    /// <returns>The call.</returns>
    public static PluginCall Signed(
        IPluginHostApi host,
        string dataId = MercadoPagoSamples.PaymentId,
        string type = "payment")
    {
        return Call(host, dataId, type, SignatureHeader(Secret, dataId, RequestId), RequestId);
    }

    /// <summary>Builds a notification call with any parts, a signature included.</summary>
    /// <param name="host">The host API bound to the call.</param>
    /// <param name="dataId">The <c>data.id</c> query parameter, or <see langword="null"/> for none.</param>
    /// <param name="type">The <c>type</c> query parameter, or <see langword="null"/> for none.</param>
    /// <param name="signature">The <c>x-signature</c> header, or <see langword="null"/> for none.</param>
    /// <param name="requestId">The <c>x-request-id</c> header, or <see langword="null"/> for none.</param>
    /// <returns>The call.</returns>
    public static PluginCall Call(
        IPluginHostApi host,
        string? dataId,
        string? type,
        string? signature,
        string? requestId)
    {
        var query = new Dictionary<string, IReadOnlyList<string>>();
        if (dataId is not null)
        {
            query["data.id"] = [dataId];
        }

        if (type is not null)
        {
            query["type"] = [type];
        }

        var headers = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        if (signature is not null)
        {
            headers["x-signature"] = [signature];
        }

        if (requestId is not null)
        {
            headers["x-request-id"] = [requestId];
        }

        return new PluginCall
        {
            Area = PluginArea.Callback,
            Method = PluginRouteMethod.Post,
            Route = "/webhook",
            Language = "en",
            Caller = new PluginCaller { UserRef = "callback" },
            Host = host,
            Store = new FakePluginStore(),
            Query = query,
            Headers = headers,
        };
    }
}
