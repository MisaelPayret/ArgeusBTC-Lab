using System.Globalization;

namespace ArgeusBTC.Desktop.ViewModels;

/// <summary>Number formatting for very small and very large values (es-AR).</summary>
public static class Fmt
{
    public static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-AR");

    /// <summary>Fixed notation with roughly <paramref name="significant"/> significant digits.</summary>
    public static string Sig(double v, int significant = 4)
    {
        if (v == 0 || !double.IsFinite(v))
        {
            return v == 0 ? "0" : "—";
        }

        var digits = Math.Clamp(significant - 1 - (int)Math.Floor(Math.Log10(Math.Abs(v))), 0, 14);
        return v.ToString("N" + digits, Es);
    }

    public static string Usd(double v) => (v < 0 ? "−US$ " : "US$ ") + Sig(Math.Abs(v));

    public static string Sats(double v) => $"{Sig(v)} sat";

    public static string Count(double v) => v switch
    {
        >= 1e12 => $"{(v / 1e12).ToString("N2", Es)} T",
        >= 1e9 => $"{(v / 1e9).ToString("N2", Es)} G",
        >= 1e6 => $"{(v / 1e6).ToString("N2", Es)} M",
        _ => v.ToString("N0", Es),
    };
}
