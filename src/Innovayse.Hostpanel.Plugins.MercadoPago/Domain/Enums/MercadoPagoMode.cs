namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

/// <summary>
/// Which credentials the plugin calls Mercado Pago with, the <c>mode</c> setting. Mercado Pago has one API address for
/// both: the access token alone decides whether real money moves. Values start at 1; 0 is not a mode.
/// </summary>
internal enum MercadoPagoMode
{
    /// <summary>The access token of a test user: purchases are made with test cards and move no real money.</summary>
    Test = 1,

    /// <summary>The production access token of the merchant account: real payers and real money.</summary>
    Live = 2,
}
