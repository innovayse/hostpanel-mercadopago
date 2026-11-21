using Innovayse.Hostpanel.Plugins.MercadoPago.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>The identification document of a payer, as the plugin sends it.</summary>
/// <param name="Type">The kind of document.</param>
/// <param name="Number">The digits of the document, without punctuation.</param>
internal sealed record MercadoPagoIdentification(MercadoPagoIdentificationType Type, string Number);
