using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>Reading Mercado Pago's status words into enums: exact words only, nothing lenient.</summary>
public sealed class MercadoPagoStatusWordsTests
{
    /// <summary>Each documented payment word reads as its own member.</summary>
    /// <param name="word">The word.</param>
    /// <param name="expected">The name of the expected member.</param>
    [Theory]
    [InlineData("pending", "Pending")]
    [InlineData("approved", "Approved")]
    [InlineData("authorized", "Authorized")]
    [InlineData("in_process", "InProcess")]
    [InlineData("in_mediation", "InMediation")]
    [InlineData("rejected", "Rejected")]
    [InlineData("cancelled", "Cancelled")]
    [InlineData("refunded", "Refunded")]
    [InlineData("charged_back", "ChargedBack")]
    public void ReadPayment_ReadsEachDocumentedWord(string word, string expected)
    {
        Assert.Equal(expected, MercadoPagoStatusWords.ReadPayment(word).ToString());
    }

    /// <summary>
    /// A spelling Mercado Pago does not use is unknown, never a status: another case, a missing or extra underscore, a
    /// space, a list, a number, an empty text.
    /// </summary>
    /// <param name="word">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("APPROVED")]
    [InlineData("Approved")]
    [InlineData("a_p_p_r_o_v_e_d")]
    [InlineData("approv_ed")]
    [InlineData("inprocess")]
    [InlineData("in-process")]
    [InlineData(" approved ")]
    [InlineData("approved\n")]
    [InlineData("approved,approved")]
    [InlineData("3")]
    [InlineData("_")]
    [InlineData("something_new")]
    public void ReadPayment_AnswersUnknown_ForAnyOtherText(string? word)
    {
        Assert.Equal(MercadoPagoPaymentStatus.Unknown, MercadoPagoStatusWords.ReadPayment(word));
    }

    /// <summary>Each documented refund word reads as its own member.</summary>
    /// <param name="word">The word.</param>
    /// <param name="expected">The name of the expected member.</param>
    [Theory]
    [InlineData("approved", "Approved")]
    [InlineData("in_process", "InProcess")]
    [InlineData("rejected", "Rejected")]
    [InlineData("cancelled", "Cancelled")]
    public void ReadRefund_ReadsEachDocumentedWord(string word, string expected)
    {
        Assert.Equal(expected, MercadoPagoStatusWords.ReadRefund(word).ToString());
    }

    /// <summary>
    /// A spelling Mercado Pago does not use, and a payment word that a refund never has, is unknown for a refund.
    /// </summary>
    /// <param name="word">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("APPROVED")]
    [InlineData("InProcess")]
    [InlineData("approved,approved")]
    [InlineData("refunded")]
    [InlineData("anything")]
    public void ReadRefund_AnswersUnknown_ForAnyOtherText(string? word)
    {
        Assert.Equal(MercadoPagoRefundStatus.Unknown, MercadoPagoStatusWords.ReadRefund(word));
    }
}
