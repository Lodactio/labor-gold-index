// Data/LaborGoldFormat.cs
using System;
using System.Globalization;

namespace Jellyfin.Plugin.LaborGoldIndex.Data;

/// <summary>
/// How LG values are written in tags and in the overview line. Always in the invariant
/// culture, so they read the same whatever the server's locale.
/// </summary>
public static class LaborGoldFormat
{
    /// <summary>
    /// Currency symbol for compact amounts.
    /// </summary>
    public const string CurrencySymbol = "$";

    /// <summary>
    /// Format for percentages such as the ROI (<c>686%</c>).
    /// </summary>
    public const string PercentFormat = "F0";

    /// <summary>
    /// Format for the G(t) / G(base) ratio (<c>0.728</c>).
    /// Keep in sync with <c>ratioDecimals</c> in Configuration/configPage.html.
    /// </summary>
    public const string RatioFormat = "F3";

    /// <summary>
    /// Format for ounces of gold (<c>49.3</c>).
    /// Keep in sync with <c>goldOzDecimals</c> in Configuration/configPage.html.
    /// </summary>
    public const string GoldOzFormat = "F1";

    /// <summary>
    /// Units for compact amounts, largest first. An amount is written in the largest unit it
    /// reaches: divided by <c>Size</c>, rounded to <c>Decimals</c> places and followed by
    /// <c>Suffix</c>: <c>$1.09B</c>, <c>$93.6M</c>, <c>$753K</c>, <c>$950</c>. The last unit,
    /// plain dollars, also takes amounts under $1.
    /// </summary>
    private static readonly (decimal Size, string Suffix, int Decimals)[] CurrencyUnits =
    {
        (1_000_000_000m, "B", 2),
        (1_000_000m, "M", 1),
        (1_000m, "K", 0),
        (1m, "", 0),
    };

    /// <summary>
    /// Formats an amount compactly, such as <c>$1.09B</c>.
    /// </summary>
    /// <param name="value">The amount.</param>
    /// <returns>The formatted amount.</returns>
    public static string Currency(decimal value)
    {
        var unit = Array.FindIndex(CurrencyUnits, u => value >= u.Size);
        if (unit < 0) unit = CurrencyUnits.Length - 1;

        // Rounding can reach the next unit up: $999,999,999.99 is $1.00B, not $1000.0M.
        var scaled = Scale(value, unit);
        if (unit > 0 && scaled * CurrencyUnits[unit].Size >= CurrencyUnits[unit - 1].Size)
        {
            unit--;
            scaled = Scale(value, unit);
        }

        var (_, suffix, decimals) = CurrencyUnits[unit];
        return CurrencySymbol + scaled.ToString("F" + decimals, CultureInfo.InvariantCulture) + suffix;
    }

    /// <summary>
    /// Reads back an amount written by <see cref="Currency"/>, such as <c>$1.09B</c>. The result
    /// is only as precise as the text: <c>$1.09B</c> reads as 1,090,000,000.
    /// </summary>
    /// <param name="text">The formatted amount.</param>
    /// <param name="value">The amount, or 0 if the text can't be read.</param>
    /// <returns><c>true</c> if the text could be read.</returns>
    public static bool TryParseCurrency(string text, out decimal value)
    {
        value = 0;
        if (!text.StartsWith(CurrencySymbol, StringComparison.Ordinal)) return false;

        var number = text.Substring(CurrencySymbol.Length);
        var multiplier = 1m;
        foreach (var (size, suffix, _) in CurrencyUnits)
        {
            if (suffix.Length > 0 && number.EndsWith(suffix, StringComparison.Ordinal))
            {
                number = number.Substring(0, number.Length - suffix.Length);
                multiplier = size;
                break;
            }
        }

        if (!decimal.TryParse(
                number,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var amount))
        {
            return false;
        }

        value = amount * multiplier;
        return true;
    }

    /// <summary>
    /// Formats a percentage, such as <c>686%</c>.
    /// </summary>
    /// <param name="value">The percentage.</param>
    /// <returns>The formatted percentage.</returns>
    public static string Percent(decimal value) => value.ToString(PercentFormat, CultureInfo.InvariantCulture) + "%";

    /// <summary>
    /// Formats a G(t) / G(base) ratio, such as <c>0.728</c>.
    /// </summary>
    /// <param name="value">The ratio.</param>
    /// <returns>The formatted ratio.</returns>
    public static string Ratio(decimal value) => value.ToString(RatioFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Formats an amount of gold in troy ounces, such as <c>49.3</c>.
    /// </summary>
    /// <param name="value">The ounces.</param>
    /// <returns>The formatted ounces.</returns>
    public static string GoldOz(decimal value) => value.ToString(GoldOzFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Divides an amount by a unit's size and rounds it to the unit's decimals, as formatting does.
    /// </summary>
    private static decimal Scale(decimal value, int unit)
    {
        var (size, _, decimals) = CurrencyUnits[unit];
        return Math.Round(value / size, decimals, MidpointRounding.AwayFromZero);
    }
}
