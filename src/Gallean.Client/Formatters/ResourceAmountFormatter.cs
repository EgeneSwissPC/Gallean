using System.Globalization;

namespace Gallean.Client;

// Gallean Upgrade, large-map economy (docs/large-map-economy.md, decision 1): resource amounts can reach int.MaxValue on
// large maps. Up to 999,999 the full number is shown; from 1,000,000 a short form "1.2M", from 1,000,000,000 "1.2B".
// One decimal, rounded down (towards zero) so the plate never shows more than the player has; 1,000,000 = "1.0M".
// The decimal separator follows the current culture; the M/B suffix is the same in every language (keeps the plate
// width). Screens that shorten a number show the exact amount in a tooltip.
internal static class ResourceAmountFormatter
{
    public const long ShortFormThreshold = 1_000_000;

    private const long Billion = 1_000_000_000;

    public static bool IsShortened(long value)
    {
        return Math.Abs(value) >= ShortFormThreshold;
    }

    public static string Format(long value)
    {
        if (value < 0)
        {
            return CultureInfo.CurrentCulture.NumberFormat.NegativeSign + Format(-value);
        }

        if (value < ShortFormThreshold)
        {
            return value.ToString(CultureInfo.CurrentCulture);
        }

        (long unit, string suffix) = value >= Billion ? (Billion, "B") : (ShortFormThreshold, "M");
        long tenths = value / (unit / 10);
        string separator = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;

        return string.Concat(
            (tenths / 10).ToString(CultureInfo.CurrentCulture),
            separator,
            (tenths % 10).ToString(CultureInfo.CurrentCulture),
            suffix);
    }
}
