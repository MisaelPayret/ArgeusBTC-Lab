namespace ArgeusBTC.Core.Economics;

public enum UteTariffKind
{
    ResidencialSimple,
    ResidencialDobleHorario,
    ResidencialTripleHorario,
    GeneralSimple,
    GeneralHoraEstacional,
}

public enum MiningSchedule
{
    /// <summary>Mine 24/7.</summary>
    AllDay,
    /// <summary>Pause during the weekday "punta" window.</summary>
    AvoidPeak,
    /// <summary>Mine only in "valle" (00:00–07:00).</summary>
    ValleOnly,
}

public sealed record UteTariff(
    UteTariffKind Kind,
    string Code,
    string Name,
    string Detail,
    bool IsTimeOfUse,
    bool HasValle);

public sealed record TariffQuote(
    UteTariffKind Kind,
    MiningSchedule Schedule,
    double UyuPerKwh,
    double ActiveFraction,
    double MonthlyKwh,
    double MonthlyCostUyu);

/// <summary>
/// UTE (Uruguay) "Pliego Tarifario" effective 2026-01-01. Prices in UYU without IVA.
/// Only the marginal energy price added by the miner is modelled: fixed and contracted-power
/// charges are assumed already paid by the household.
/// </summary>
public static class UteTariffs
{
    public const string Source = "UTE · Pliego Tarifario vigente desde 01/01/2026";
    public const double VatRate = 0.22;
    public const double DaysPerMonth = 30.4375;

    private const double HoursPerWeek = 168;
    // Weekly hours: valle 00–07 every day; punta 4 h on weekdays; the rest is llano.
    private const double ValleHours = 7 * 7;
    private const double PuntaHours = 4 * 5;
    private const double LlanoHours = HoursPerWeek - ValleHours - PuntaHours;
    // THE charges punta only outside September–November.
    private const double TheePuntaShare = 9d / 12d;

    public static IReadOnlyList<UteTariff> All { get; } =
    [
        new(UteTariffKind.ResidencialSimple, "TRS", "Residencial Simple",
            "Escalones 6,744 / 8,452 / 10,539 $/kWh (1–100 / 101–600 / 601+)", false, false),
        new(UteTariffKind.ResidencialDobleHorario, "TRD", "Residencial Doble Horario",
            "Fuera de punta 4,771 · punta 12,034 $/kWh (4 h, lun–vie)", true, false),
        new(UteTariffKind.ResidencialTripleHorario, "TRT", "Residencial Triple Horario",
            "Valle 2,443 · llano 5,172 · punta 12,034 $/kWh", true, true),
        new(UteTariffKind.GeneralSimple, "TGS", "General Simple",
            "Escalones 5,640 / 6,473 $/kWh (1–1000 / 1001+)", false, false),
        new(UteTariffKind.GeneralHoraEstacional, "THE", "General Hora-Estacional",
            "Valle 2,096 · llano 4,610 · punta 10,479 $/kWh (sin punta set–nov)", true, true),
    ];

    public static UteTariff Get(UteTariffKind kind) => All.First(t => t.Kind == kind);

    /// <summary>Returns the schedule actually applicable to a tariff (simple tariffs have no bands).</summary>
    public static MiningSchedule Normalize(UteTariffKind kind, MiningSchedule schedule)
    {
        var tariff = Get(kind);
        if (!tariff.IsTimeOfUse)
        {
            return MiningSchedule.AllDay;
        }

        return schedule == MiningSchedule.ValleOnly && !tariff.HasValle ? MiningSchedule.AvoidPeak : schedule;
    }

    /// <param name="baseMonthlyKwh">Household consumption without the miner; sets the starting tier on tiered tariffs.</param>
    public static TariffQuote Quote(UteTariffKind kind, MiningSchedule schedule, double watts, double baseMonthlyKwh, bool includeVat)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(watts);
        ArgumentOutOfRangeException.ThrowIfNegative(baseMonthlyKwh);

        schedule = Normalize(kind, schedule);
        var (price, fraction) = kind switch
        {
            UteTariffKind.ResidencialDobleHorario => schedule == MiningSchedule.AllDay
                ? ((PuntaHours * 12.034 + (HoursPerWeek - PuntaHours) * 4.771) / HoursPerWeek, 1d)
                : (4.771, (HoursPerWeek - PuntaHours) / HoursPerWeek),
            UteTariffKind.ResidencialTripleHorario => Bands(schedule, 2.443, 5.172, 12.034, 1d),
            UteTariffKind.GeneralHoraEstacional => Bands(schedule, 2.096, 4.610, 10.479, TheePuntaShare),
            _ => (double.NaN, 1d),
        };

        var monthlyKwh = watts / 1000d * 24 * DaysPerMonth * fraction;
        if (double.IsNaN(price))
        {
            double[] limits = kind == UteTariffKind.ResidencialSimple ? [100, 600] : [1000];
            double[] prices = kind == UteTariffKind.ResidencialSimple ? [6.744, 8.452, 10.539] : [5.640, 6.473];
            var marginal = Tiered(baseMonthlyKwh + monthlyKwh, limits, prices) - Tiered(baseMonthlyKwh, limits, prices);
            price = monthlyKwh > 0 ? marginal / monthlyKwh : Tiered(baseMonthlyKwh + 1, limits, prices) - Tiered(baseMonthlyKwh, limits, prices);
        }

        if (includeVat)
        {
            price *= 1 + VatRate;
        }

        return new TariffQuote(kind, schedule, price, fraction, monthlyKwh, monthlyKwh * price);
    }

    /// <summary>Every tariff × applicable schedule, cheapest monthly cost first.</summary>
    public static IReadOnlyList<TariffQuote> Compare(double watts, double baseMonthlyKwh, bool includeVat) =>
        All.SelectMany(t => Enum.GetValues<MiningSchedule>().Select(s => Normalize(t.Kind, s)).Distinct()
                .Select(s => Quote(t.Kind, s, watts, baseMonthlyKwh, includeVat)))
            .OrderBy(q => q.UyuPerKwh)
            .ToList();

    private static (double Price, double Fraction) Bands(MiningSchedule schedule, double valle, double llano, double punta, double puntaShare)
    {
        // Punta hours not charged as punta (weekends are already excluded; THE also skips Sep–Nov) bill as llano.
        var puntaAsPunta = PuntaHours * puntaShare;
        var puntaAsLlano = PuntaHours - puntaAsPunta;
        return schedule switch
        {
            MiningSchedule.ValleOnly => (valle, ValleHours / HoursPerWeek),
            MiningSchedule.AvoidPeak => (
                (ValleHours * valle + (LlanoHours + puntaAsLlano) * llano) / (ValleHours + LlanoHours + puntaAsLlano),
                (ValleHours + LlanoHours + puntaAsLlano) / HoursPerWeek),
            _ => ((ValleHours * valle + (LlanoHours + puntaAsLlano) * llano + puntaAsPunta * punta) / HoursPerWeek, 1d),
        };
    }

    private static double Tiered(double kwh, double[] limits, double[] prices)
    {
        double cost = 0, lower = 0;
        for (var i = 0; i < prices.Length; i++)
        {
            var upper = i < limits.Length ? limits[i] : double.PositiveInfinity;
            if (kwh <= lower)
            {
                break;
            }

            cost += (Math.Min(kwh, upper) - lower) * prices[i];
            lower = upper;
        }

        return cost;
    }
}
