namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>The names of the webhook this plugin receives, written once so the manifest, the code and the tests agree.</summary>
internal static class MercadoPagoWebhook
{
    /// <summary>The callback route the manifest declares, below the callback base address of the host.</summary>
    public const string Route = "/webhook";

    /// <summary>The <c>type</c> of a notification about a payment.</summary>
    public const string PaymentType = "payment";

    /// <summary>The query parameter that carries the type of the notification.</summary>
    public const string TypeQuery = "type";

    /// <summary>The query parameter that carries the id of the resource the notification is about.</summary>
    public const string DataIdQuery = "data.id";

    /// <summary>The header that carries the signature.</summary>
    public const string SignatureHeader = "x-signature";

    /// <summary>The header that carries the id of the request, which is part of the signed text.</summary>
    public const string RequestIdHeader = "x-request-id";

    /// <summary>Builds the address Mercado Pago sends notifications to.</summary>
    /// <param name="callbackBaseUrl">The public base address of the callback routes, or <see langword="null"/>.</param>
    /// <returns>
    /// The address, or <see langword="null"/> when the base address is missing or not an absolute https address, which
    /// Mercado Pago requires.
    /// </returns>
    public static string? NotificationUrl(string? callbackBaseUrl)
    {
        if (!Uri.TryCreate(callbackBaseUrl?.Trim(), UriKind.Absolute, out var baseUri)
            || baseUri.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        return baseUri.AbsoluteUri.TrimEnd('/') + Route;
    }
}
