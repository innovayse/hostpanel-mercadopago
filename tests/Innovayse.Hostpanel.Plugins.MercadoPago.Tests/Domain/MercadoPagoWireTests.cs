using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>Reading Mercado Pago's status words into enums.</summary>
public sealed class MercadoPagoWireTests
{
    /// <summary>Known words, with underscores and in any case, name their members.</summary>
    /// <param name="raw">The word.</param>
    /// <param name="expected">The name of the expected member.</param>
    [Theory]
    [InlineData("approved", "Approved")]
    [InlineData("in_process", "InProcess")]
    [InlineData("in_mediation", "InMediation")]
    [InlineData("charged_back", "ChargedBack")]
    [InlineData("APPROVED", "Approved")]
    [InlineData("refunded", "Refunded")]
    public void Parse_ReadsKnownPaymentStatuses(string raw, string expected)
    {
        Assert.Equal(expected, MercadoPagoWire.Parse(raw, MercadoPagoPaymentStatus.Unknown).ToString());
    }

    /// <summary>
    /// A word that is missing, numeric, only underscores or not a member answers the unknown member, never an
    /// exception.
    /// </summary>
    /// <param name="raw">The word.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("3")]
    [InlineData("_")]
    [InlineData("something_new")]
    public void Parse_AnswersUnknown_ForAWordItDoesNotUnderstand(string? raw)
    {
        Assert.Equal(MercadoPagoPaymentStatus.Unknown, MercadoPagoWire.Parse(raw, MercadoPagoPaymentStatus.Unknown));
    }

    /// <summary>Refund statuses read the same way.</summary>
    /// <param name="raw">The word.</param>
    /// <param name="expected">The name of the expected member.</param>
    [Theory]
    [InlineData("approved", "Approved")]
    [InlineData("in_process", "InProcess")]
    [InlineData("rejected", "Rejected")]
    [InlineData("cancelled", "Cancelled")]
    [InlineData("anything", "Unknown")]
    public void Parse_ReadsRefundStatuses(string raw, string expected)
    {
        Assert.Equal(expected, MercadoPagoWire.Parse(raw, MercadoPagoRefundStatus.Unknown).ToString());
    }
}
