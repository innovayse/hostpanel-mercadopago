using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>How the documented details of a rejected payment become the host's fixed list of reasons.</summary>
public sealed class MercadoPagoFailureReasonsTests
{
    /// <summary>Each documented card refusal maps to its reason.</summary>
    /// <param name="detail">The status detail.</param>
    /// <param name="expected">The expected reason name.</param>
    [Theory]
    [InlineData("cc_rejected_insufficient_amount", "InsufficientFunds")]
    [InlineData("cc_rejected_bad_filled_card_number", "InvalidPaymentDetails")]
    [InlineData("cc_rejected_bad_filled_date", "InvalidPaymentDetails")]
    [InlineData("cc_rejected_bad_filled_security_code", "InvalidPaymentDetails")]
    [InlineData("cc_rejected_bad_filled_other", "InvalidPaymentDetails")]
    [InlineData("cc_rejected_3ds_mandatory", "AuthenticationFailed")]
    [InlineData("cc_rejected_card_disabled", "PaymentMethodBlocked")]
    [InlineData("cc_rejected_invalid_installments", "PaymentMethodNotSupported")]
    [InlineData("cc_rejected_high_risk", "FraudSuspected")]
    [InlineData("cc_rejected_blacklist", "FraudSuspected")]
    [InlineData("cc_rejected_max_attempts", "LimitExceeded")]
    [InlineData("cc_rejected_card_error", "ProcessingError")]
    [InlineData("cc_rejected_call_for_authorize", "Declined")]
    [InlineData("cc_rejected_duplicated_payment", "Declined")]
    [InlineData("cc_rejected_other_reason", "Declined")]
    [InlineData("cc_rejected_a_new_one", "Declined")]
    public void Of_MapsADocumentedCardRefusal(string detail, string expected)
    {
        Assert.Equal(expected, MercadoPagoFailureReasons.Of(detail)?.ToString());
    }

    /// <summary>No detail, or one that is not a card refusal, gives no reason: nothing is guessed.</summary>
    /// <param name="detail">The status detail.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("accredited")]
    [InlineData("CC_REJECTED_HIGH_RISK")]
    public void Of_GivesNoReasonWithoutACardRefusal(string? detail)
    {
        Assert.Null(MercadoPagoFailureReasons.Of(detail));
    }
}
