using System.Globalization;

namespace ArgeusBTC.Core.Formatting;

public static class HashrateFormatter
{
    public const double TargetHashesPerSecond = 1e12;

    private static readonly string[] Units = ["H/s", "kH/s", "MH/s", "GH/s", "TH/s", "PH/s", "EH/s"];

    public static (string Value, string Unit) Split(double hashesPerSecond, IFormatProvider? culture = null)
    {
        if (double.IsNaN(hashesPerSecond) || double.IsInfinity(hashesPerSecond) || hashesPerSecond < 0)
        {
            return ("—", "H/s");
        }

        var index = 0;
        var value = hashesPerSecond;
        while (value >= 1000 && index < Units.Length - 1)
        {
            value /= 1000;
            index++;
        }

        // Avoid displaying "1000.00 kH/s" when rounding crosses the unit boundary.
        var decimals = index == 0 ? 0 : 2;
        var rounded = Math.Round(value, decimals);
        if (rounded >= 1000 && index < Units.Length - 1)
        {
            rounded /= 1000;
            index++;
            decimals = 2;
        }

        return (rounded.ToString("F" + decimals, culture ?? CultureInfo.InvariantCulture), Units[index]);
    }

    public static string Format(double hashesPerSecond, IFormatProvider? culture = null)
    {
        var (value, unit) = Split(hashesPerSecond, culture);
        return $"{value} {unit}";
    }

    /// <summary>Position of a hashrate on a log10 scale from 1 H/s (0) to the 1 TH/s target (1).</summary>
    public static double LogProgressToTarget(double hashesPerSecond, double target = TargetHashesPerSecond)
    {
        if (double.IsNaN(hashesPerSecond) || hashesPerSecond <= 1)
        {
            return 0;
        }

        return Math.Clamp(Math.Log10(hashesPerSecond) / Math.Log10(target), 0, 1);
    }

    /// <summary>Multiplicative improvement still required to reach the target, or null without a measurement.</summary>
    public static double? GapFactor(double hashesPerSecond, double target = TargetHashesPerSecond)
    {
        if (double.IsNaN(hashesPerSecond) || hashesPerSecond <= 0)
        {
            return null;
        }

        return Math.Max(target / hashesPerSecond, 1);
    }
}
