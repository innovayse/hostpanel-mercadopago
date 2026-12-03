using Innovayse.Hostpanel.Plugins.MercadoPago.Domain;
using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Tests.Domain;

/// <summary>The proof that an order took money: every condition must hold, or there is no proof.</summary>
public sealed class MercadoPagoSettlementTests
{
    /// <summary>The order reference the host asks about.</summary>
    private const string Reference = "INV-1001";

    /// <summary>Builds a payment that passes every check, with the given parts replaced.</summary>
    /// <param name="status">The status word.</param>
    /// <param name="reference">The external reference.</param>
    /// <param name="currency">The currency code.</param>
    /// <param name="amount">The amount in the main unit.</param>
    /// <param name="refunded">The refunded total in the main unit.</param>
    /// <param name="liveMode">The live mode flag.</param>
    /// <param name="id">The payment id.</param>
    /// <returns>The payment.</returns>
    private static MercadoPagoPayment Payment(
        string? status = "approved",
        string? reference = Reference,
        string? currency = "ARS",
        decimal? amount = 10.50m,
        decimal? refunded = 0m,
        bool? liveMode = false,
        string? id = "1234567890")
    {
        return new MercadoPagoPayment(
            id,
            status,
            MercadoPagoStatusWords.ReadPayment(status),
            reference,
            currency,
            amount,
            refunded,
            liveMode);
    }

    /// <summary>
    /// An approved payment of the order, made with the credentials of the mode, is proof, with its amount in minor
    /// units and its currency.
    /// </summary>
    [Fact]
    public void TryCreate_ForAnApprovedPaymentOfTheOrder_BuildsTheProof()
    {
        var settlement = MercadoPagoSettlement.TryCreate(Payment(), Reference, MercadoPagoMode.Test);

        Assert.NotNull(settlement);
        Assert.Equal("1234567890", settlement.PaymentId);
        Assert.Equal("approved", settlement.RawStatus);
        Assert.Equal("032", settlement.Currency.Numeric);
        Assert.Equal(1050L, settlement.AmountMinor);
        Assert.Equal(0L, settlement.RefundedMinor);
    }

    /// <summary>In live mode the payment must be a production payment.</summary>
    [Fact]
    public void TryCreate_InLiveMode_NeedsAProductionPayment()
    {
        Assert.NotNull(MercadoPagoSettlement.TryCreate(Payment(liveMode: true), Reference, MercadoPagoMode.Live));
        Assert.Null(MercadoPagoSettlement.TryCreate(Payment(liveMode: false), Reference, MercadoPagoMode.Live));
    }

    /// <summary>A payment made in the other mode, or one that does not say, is no proof.</summary>
    [Fact]
    public void TryCreate_RefusesAPaymentOfTheOtherModeOrOfNoMode()
    {
        Assert.Null(MercadoPagoSettlement.TryCreate(Payment(liveMode: true), Reference, MercadoPagoMode.Test));
        Assert.Null(MercadoPagoSettlement.TryCreate(Payment(liveMode: null), Reference, MercadoPagoMode.Test));
        Assert.Null(MercadoPagoSettlement.TryCreate(Payment(liveMode: null), Reference, MercadoPagoMode.Live));
    }

    /// <summary>A payment fully refunded is still proof of a payment, with its refunded total.</summary>
    [Fact]
    public void TryCreate_ForARefundedPayment_BuildsTheProofWithTheRefundedTotal()
    {
        var settlement = MercadoPagoSettlement.TryCreate(
            Payment(status: "refunded", refunded: 10.50m),
            Reference,
            MercadoPagoMode.Test);

        Assert.NotNull(settlement);
        Assert.Equal(1050L, settlement.RefundedMinor);
    }

    /// <summary>A refunded total that cannot be read exactly leaves the proof standing but the total unknown.</summary>
    [Fact]
    public void TryCreate_WithAnUnreadableRefundedTotal_KeepsTheTotalUnknown()
    {
        var unreadable = MercadoPagoSettlement.TryCreate(Payment(refunded: null), Reference, MercadoPagoMode.Test);
        var fraction = MercadoPagoSettlement.TryCreate(Payment(refunded: 0.005m), Reference, MercadoPagoMode.Test);

        Assert.NotNull(unreadable);
        Assert.Null(unreadable.RefundedMinor);
        Assert.NotNull(fraction);
        Assert.Null(fraction.RefundedMinor);
    }

    /// <summary>A payment that took no money is no proof.</summary>
    /// <param name="status">The status word.</param>
    [Theory]
    [InlineData("pending")]
    [InlineData("in_process")]
    [InlineData("authorized")]
    [InlineData("rejected")]
    [InlineData("cancelled")]
    [InlineData("charged_back")]
    [InlineData("something_new")]
    [InlineData(null)]
    public void TryCreate_RefusesAPaymentThatTookNoMoney(string? status)
    {
        Assert.Null(MercadoPagoSettlement.TryCreate(Payment(status: status), Reference, MercadoPagoMode.Test));
    }

    /// <summary>A payment of another order, of no order, or without an id is no proof.</summary>
    /// <param name="reference">The external reference of the payment.</param>
    /// <param name="id">The payment id.</param>
    [Theory]
    [InlineData("INV-9999", "1234567890")]
    [InlineData("inv-1001", "1234567890")]
    [InlineData(null, "1234567890")]
    [InlineData(Reference, null)]
    [InlineData(Reference, "")]
    public void TryCreate_RefusesAPaymentThatIsNotTheOrdersOwn(string? reference, string? id)
    {
        Assert.Null(
            MercadoPagoSettlement.TryCreate(Payment(reference: reference, id: id), Reference, MercadoPagoMode.Test));
    }

    /// <summary>A currency the plugin does not know, one spelled in another case, or no currency is no proof.</summary>
    /// <param name="currency">The currency code.</param>
    [Theory]
    [InlineData("USD")]
    [InlineData("ars")]
    [InlineData(" ARS")]
    [InlineData("")]
    [InlineData(null)]
    public void TryCreate_RefusesAnUnknownCurrency(string? currency)
    {
        Assert.Null(MercadoPagoSettlement.TryCreate(Payment(currency: currency), Reference, MercadoPagoMode.Test));
    }

    /// <summary>An amount that is missing, zero, negative or not exactly in minor units is no proof.</summary>
    [Fact]
    public void TryCreate_RefusesAnAmountThatIsNotAKnownPositiveWholeNumberOfMinorUnits()
    {
        Assert.Null(MercadoPagoSettlement.TryCreate(Payment(amount: null), Reference, MercadoPagoMode.Test));
        Assert.Null(MercadoPagoSettlement.TryCreate(Payment(amount: 0m), Reference, MercadoPagoMode.Test));
        Assert.Null(MercadoPagoSettlement.TryCreate(Payment(amount: -10.50m), Reference, MercadoPagoMode.Test));
        Assert.Null(MercadoPagoSettlement.TryCreate(Payment(amount: 10.005m), Reference, MercadoPagoMode.Test));
        Assert.Null(
            MercadoPagoSettlement.TryCreate(Payment(amount: decimal.MaxValue), Reference, MercadoPagoMode.Test));
    }

    /// <summary>Only an approved or fully refunded payment took money, and only in the exact words.</summary>
    [Fact]
    public void TookMoney_IsTrueOnlyForApprovedAndRefundedPayments()
    {
        Assert.True(MercadoPagoSettlement.TookMoney(Payment(status: "approved")));
        Assert.True(MercadoPagoSettlement.TookMoney(Payment(status: "refunded")));
        Assert.False(MercadoPagoSettlement.TookMoney(Payment(status: "pending")));
        Assert.False(MercadoPagoSettlement.TookMoney(Payment(status: "APPROVED")));
        Assert.False(MercadoPagoSettlement.TookMoney(Payment(status: null)));
    }

    /// <summary>A charged back payment of the order is a reversal proof, and an approved one is not.</summary>
    [Fact]
    public void TryCreateReversed_ForAChargedBackPaymentOfTheOrder_BuildsTheProof()
    {
        var proof = MercadoPagoSettlement.TryCreateReversed(Payment("charged_back"), Reference, MercadoPagoMode.Test);

        Assert.NotNull(proof);
        Assert.Equal("charged_back", proof.RawStatus);
        Assert.Null(MercadoPagoSettlement.TryCreateReversed(Payment(), Reference, MercadoPagoMode.Test));
    }

    /// <summary>A charge-back of another order or of the other mode is no proof.</summary>
    [Fact]
    public void TryCreateReversed_ForAnotherOrderOrMode_IsNull()
    {
        Assert.Null(MercadoPagoSettlement.TryCreateReversed(Payment("charged_back", reference: "X"), Reference, MercadoPagoMode.Test));
        Assert.Null(MercadoPagoSettlement.TryCreateReversed(Payment("charged_back"), Reference, MercadoPagoMode.Live));
    }
}
