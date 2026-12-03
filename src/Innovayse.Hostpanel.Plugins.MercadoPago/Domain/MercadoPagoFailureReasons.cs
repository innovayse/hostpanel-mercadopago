using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// Maps the documented <c>status_detail</c> of a rejected Mercado Pago payment to the gateway-neutral reason the host
/// shows the payer in their own language. The words are matched exactly, with their case, like every other status word
/// of this plugin; Mercado Pago text never reaches the payer.
/// </summary>
internal static class MercadoPagoFailureReasons
{
    /// <summary>The prefix every documented detail of a card refusal starts with.</summary>
    private const string CardRefusalPrefix = "cc_rejected_";

    /// <summary>Reads the reason a payment was rejected.</summary>
    /// <param name="statusDetail">The <c>status_detail</c> of a rejected payment; may be <see langword="null"/>.</param>
    /// <returns>
    /// The reason; <see cref="PaymentFailureReason.Declined"/> for a refusal Mercado Pago gives no closer reason for,
    /// and <see langword="null"/> when Mercado Pago stated no detail or one that is not a card refusal, so nothing is
    /// guessed.
    /// </returns>
    public static PaymentFailureReason? Of(string? statusDetail)
    {
        if (statusDetail is null || !statusDetail.StartsWith(CardRefusalPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        return statusDetail switch
        {
            "cc_rejected_insufficient_amount" => PaymentFailureReason.InsufficientFunds,
            "cc_rejected_bad_filled_card_number"
                or "cc_rejected_bad_filled_date"
                or "cc_rejected_bad_filled_security_code"
                or "cc_rejected_bad_filled_other" => PaymentFailureReason.InvalidPaymentDetails,
            "cc_rejected_3ds_mandatory" => PaymentFailureReason.AuthenticationFailed,
            "cc_rejected_card_disabled" => PaymentFailureReason.PaymentMethodBlocked,
            "cc_rejected_invalid_installments" => PaymentFailureReason.PaymentMethodNotSupported,
            "cc_rejected_high_risk" or "cc_rejected_blacklist" => PaymentFailureReason.FraudSuspected,
            "cc_rejected_max_attempts" => PaymentFailureReason.LimitExceeded,
            "cc_rejected_card_error" => PaymentFailureReason.ProcessingError,
            _ => PaymentFailureReason.Declined,
        };
    }
}
