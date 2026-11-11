using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// Reads the status words Mercado Pago documents into this plugin's enums. A word is matched exactly and with its case,
/// character for character, so no spelling Mercado Pago does not use (another case, no underscore, a space around it, a
/// list) is taken for a status. These words decide whether money was taken and whether a refund happened.
/// </summary>
internal static class MercadoPagoStatusWords
{
    /// <summary>The documented word of a payment the payer has not completed yet.</summary>
    private const string Pending = "pending";

    /// <summary>The documented word of an approved payment or refund.</summary>
    private const string Approved = "approved";

    /// <summary>The documented word of a payment that is authorised but not captured.</summary>
    private const string Authorized = "authorized";

    /// <summary>The documented word of a payment or refund that is being processed.</summary>
    private const string InProcess = "in_process";

    /// <summary>The documented word of a payment the payer disputed.</summary>
    private const string InMediation = "in_mediation";

    /// <summary>The documented word of a rejected payment or refund.</summary>
    private const string Rejected = "rejected";

    /// <summary>The documented word of a cancelled payment or refund.</summary>
    private const string Cancelled = "cancelled";

    /// <summary>The documented word of a payment that was refunded in full.</summary>
    private const string Refunded = "refunded";

    /// <summary>The documented word of a payment the card issuer took back.</summary>
    private const string ChargedBack = "charged_back";

    /// <summary>Reads the status word of a payment.</summary>
    /// <param name="word">The word as Mercado Pago sent it; may be <see langword="null"/>.</param>
    /// <returns>The member of the word, or <see cref="MercadoPagoPaymentStatus.Unknown"/> for any other text.</returns>
    public static MercadoPagoPaymentStatus ReadPayment(string? word)
    {
        return word switch
        {
            Pending => MercadoPagoPaymentStatus.Pending,
            Approved => MercadoPagoPaymentStatus.Approved,
            Authorized => MercadoPagoPaymentStatus.Authorized,
            InProcess => MercadoPagoPaymentStatus.InProcess,
            InMediation => MercadoPagoPaymentStatus.InMediation,
            Rejected => MercadoPagoPaymentStatus.Rejected,
            Cancelled => MercadoPagoPaymentStatus.Cancelled,
            Refunded => MercadoPagoPaymentStatus.Refunded,
            ChargedBack => MercadoPagoPaymentStatus.ChargedBack,
            _ => MercadoPagoPaymentStatus.Unknown,
        };
    }

    /// <summary>Reads the status word of a refund.</summary>
    /// <param name="word">The word as Mercado Pago sent it; may be <see langword="null"/>.</param>
    /// <returns>The member of the word, or <see cref="MercadoPagoRefundStatus.Unknown"/> for any other text.</returns>
    public static MercadoPagoRefundStatus ReadRefund(string? word)
    {
        return word switch
        {
            Approved => MercadoPagoRefundStatus.Approved,
            InProcess => MercadoPagoRefundStatus.InProcess,
            Rejected => MercadoPagoRefundStatus.Rejected,
            Cancelled => MercadoPagoRefundStatus.Cancelled,
            _ => MercadoPagoRefundStatus.Unknown,
        };
    }
}
