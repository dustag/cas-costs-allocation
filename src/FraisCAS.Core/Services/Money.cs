using System.Globalization;

namespace FraisCAS.Core.Services;

/// <summary>Helpers to round, format and parse CHF amounts.</summary>
public static class Money
{
    /// <summary>Swiss number format: "." as decimal separator and "’" (typographic apostrophe) as thousands separator.</summary>
    private static readonly NumberFormatInfo Swiss = new()
    {
        NumberDecimalSeparator = ".",
        NumberGroupSeparator = "’",
        NumberGroupSizes = [3],
        NegativeSign = "-",
    };

    /// <summary>Rounds to the given step (0.05 = Swiss rounding to 5 centimes). A step ≤ 0 rounds to the centime.</summary>
    /// <param name="value">The amount to round.</param>
    /// <param name="step">The rounding step in CHF.</param>
    /// <returns>The rounded amount (midpoints are rounded away from zero).</returns>
    public static decimal Round(decimal value, decimal step)
    {
        if (step <= 0) return Math.Round(value, 2, MidpointRounding.AwayFromZero);
        return Math.Round(value / step, 0, MidpointRounding.AwayFromZero) * step;
    }

    /// <summary>Formats an amount as "1’234.50" (Swiss format, without currency).</summary>
    /// <param name="value">The amount to format.</param>
    /// <returns>The formatted number with two decimals.</returns>
    public static string FormatNumber(decimal value) => value.ToString("#,##0.00", Swiss);

    /// <summary>Formats an amount as "CHF 1’234.50".</summary>
    /// <param name="value">The amount to format.</param>
    /// <returns>The formatted amount prefixed with the currency.</returns>
    public static string Format(decimal value) => "CHF " + FormatNumber(value);

    /// <summary>Parses an amount entered with "." or "," as decimal separator.</summary>
    /// <param name="text">The text entered by the user; may contain "CHF", apostrophes or spaces.</param>
    /// <param name="value">The parsed amount, or 0 when the text is empty or invalid.</param>
    /// <returns>true if the text is empty (treated as 0) or a valid number; otherwise false.</returns>
    public static bool TryParse(string? text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return true;
        // Strip the currency and thousands separators (both apostrophe variants), then normalise the decimal comma.
        var cleaned = text.Trim()
            .Replace("CHF", "", StringComparison.OrdinalIgnoreCase)
            .Replace("’", "").Replace("'", "").Replace(" ", "")
            .Replace(',', '.');
        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }
}
