using System.Globalization;

namespace FraisCAS.Core.Services;

public static class Money
{
    private static readonly NumberFormatInfo Swiss = new()
    {
        NumberDecimalSeparator = ".",
        NumberGroupSeparator = "’",
        NumberGroupSizes = [3],
        NegativeSign = "-",
    };

    /// <summary>Arrondit au pas donné (0.05 = arrondi suisse aux 5 centimes). Pas ≤ 0 : arrondi au centime.</summary>
    public static decimal Round(decimal value, decimal step)
    {
        if (step <= 0) return Math.Round(value, 2, MidpointRounding.AwayFromZero);
        return Math.Round(value / step, 0, MidpointRounding.AwayFromZero) * step;
    }

    /// <summary>« 1’234.50 » (format suisse, sans devise).</summary>
    public static string FormatNumber(decimal value) => value.ToString("#,##0.00", Swiss);

    /// <summary>« CHF 1’234.50 ».</summary>
    public static string Format(decimal value) => "CHF " + FormatNumber(value);

    /// <summary>Lit un montant saisi avec « . » ou « , » comme séparateur décimal.</summary>
    public static bool TryParse(string? text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return true;
        var cleaned = text.Trim()
            .Replace("CHF", "", StringComparison.OrdinalIgnoreCase)
            .Replace("’", "").Replace("'", "").Replace(" ", "")
            .Replace(',', '.');
        return decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }
}
