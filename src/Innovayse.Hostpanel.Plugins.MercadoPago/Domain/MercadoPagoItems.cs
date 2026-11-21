using Hostpanel.Sdk.Plugins.Payment;

namespace Innovayse.Hostpanel.Plugins.MercadoPago.Domain;

/// <summary>
/// Decides the items of a checkout preference. The invoice lines of the host are used only when they add up exactly to
/// the invoice total, so the payer is never charged a different total than the invoice; in every other case the
/// preference carries one item for the whole invoice.
/// </summary>
internal static class MercadoPagoItems
{
    /// <summary>
    /// The most invoice lines sent as items. Mercado Pago documents no maximum, so this is a conservative choice; an
    /// invoice with more lines is sent as one item.
    /// </summary>
    public const int MaxLines = 20;

    /// <summary>
    /// The longest item title this plugin sends; a longer text is cut here. A safe guess, not a documented limit.
    /// </summary>
    public const int MaxTitleLength = 250;

    /// <summary>The prefix of the title given to the item of an invoice that has no description.</summary>
    private const string InvoiceTitlePrefix = "Invoice ";

    /// <summary>The only quantity of the single item: an invoice is one thing.</summary>
    private const int SingleQuantity = 1;

    /// <summary>Gets the items of a preference for a payment.</summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <returns>
    /// The invoice lines when they are valid and add up to the amount, otherwise one item for the invoice.
    /// </returns>
    public static IReadOnlyList<MercadoPagoItem> From(PaymentInstruction instruction)
    {
        return FromLines(instruction) ?? new List<MercadoPagoItem> { Single(instruction) };
    }

    /// <summary>Builds the one item that stands for the whole invoice.</summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <returns>The item.</returns>
    private static MercadoPagoItem Single(PaymentInstruction instruction)
    {
        var title = string.IsNullOrWhiteSpace(instruction.Description)
            ? InvoiceTitlePrefix + instruction.OrderNumber
            : instruction.Description.Trim();
        return new MercadoPagoItem(
            MercadoPagoText.Limit(title, MaxTitleLength),
            SingleQuantity,
            instruction.AmountMinor);
    }

    /// <summary>
    /// Builds one item per invoice line when every line is usable (a description, a whole quantity of at least one, a
    /// positive unit amount), there are at most <see cref="MaxLines"/> of them, and quantity times unit amount summed
    /// equals the amount exactly.
    /// </summary>
    /// <param name="instruction">The host's payment instruction.</param>
    /// <returns>The items, or <see langword="null"/> when the lines cannot be used as they are.</returns>
    private static List<MercadoPagoItem>? FromLines(PaymentInstruction instruction)
    {
        if (instruction.Lines is not { Count: > 0 and <= MaxLines } lines)
        {
            return null;
        }

        var items = new List<MercadoPagoItem>(lines.Count);

        // A decimal holds the product of an int and a long, and the sum is checked after every line, so it cannot
        // overflow.
        decimal total = 0;
        foreach (var line in lines)
        {
            if (line is null
                || string.IsNullOrWhiteSpace(line.Description)
                || line.UnitAmountMinor <= 0
                || line.Quantity < 1
                || line.Quantity > int.MaxValue
                || decimal.Truncate(line.Quantity) != line.Quantity)
            {
                return null;
            }

            var quantity = (int)line.Quantity;
            total += (decimal)quantity * line.UnitAmountMinor;
            if (total > instruction.AmountMinor)
            {
                return null;
            }

            items.Add(
                new MercadoPagoItem(
                    MercadoPagoText.Limit(line.Description.Trim(), MaxTitleLength),
                    quantity,
                    line.UnitAmountMinor));
        }

        return total == instruction.AmountMinor ? items : null;
    }
}
