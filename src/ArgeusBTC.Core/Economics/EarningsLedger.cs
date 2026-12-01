namespace ArgeusBTC.Core.Economics;

/// <summary>Market and energy assumptions in force when a sample is recorded.</summary>
public sealed record EconomicsAssumptions(
    double NetworkDifficulty,
    double BlockSubsidyBtc,
    double BtcPriceUsd,
    double UsdPerKwh,
    double PowerWatts,
    string EnergyLabel,
    bool CountEnergyCost = true)
{
    public static EconomicsAssumptions Default { get; } = new(134823837323273, 3.125, 60179.24, 0.10, 15, "manual US$ 0,10/kWh");
}

/// <summary>Contribution of one recorded interval.</summary>
public sealed record EarningsTick(double Seconds, double Hashes, double ExpectedSats, double GrossUsd, double EnergyKwh, double EnergyCostUsd)
{
    public double NetUsd => GrossUsd - EnergyCostUsd;
}

/// <summary>
/// Running totals for one session. "Expected" values are statistical (hashes ÷ network work);
/// share-based values follow accepted shares as a PPS-equivalent. Neither is money received:
/// pool credit and on-chain payment are tracked separately.
/// </summary>
public sealed class EarningsLedger
{
    private const double TwoPow32 = 4294967296d;

    public double Seconds { get; private set; }

    public double Hashes { get; private set; }

    public double ExpectedSats { get; private set; }

    public double GrossUsd { get; private set; }

    public double EnergyKwh { get; private set; }

    public double EnergyCostUsd { get; private set; }

    public double NetUsd => GrossUsd - EnergyCostUsd;

    /// <summary>Energy consumed while the electricity price was excluded from the net.</summary>
    public double UncountedKwh { get; private set; }

    public long AcceptedShares { get; private set; }

    public long RejectedShares { get; private set; }

    public double ShareSats { get; private set; }

    public EarningsTick Record(double seconds, double hashes, EconomicsAssumptions a)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        ArgumentOutOfRangeException.ThrowIfNegative(hashes);
        if (a.NetworkDifficulty <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(a), "Network difficulty must be positive.");
        }

        var sats = hashes / (a.NetworkDifficulty * TwoPow32) * a.BlockSubsidyBtc * 1e8;
        var gross = sats / 1e8 * a.BtcPriceUsd;
        var kwh = a.PowerWatts * seconds / 3_600_000d;
        // kWh are always measured; only their price is optionally left out of the net.
        var tick = new EarningsTick(seconds, hashes, sats, gross, kwh, a.CountEnergyCost ? kwh * a.UsdPerKwh : 0);

        if (!a.CountEnergyCost)
        {
            UncountedKwh += kwh;
        }

        Seconds += seconds;
        Hashes += hashes;
        ExpectedSats += sats;
        GrossUsd += gross;
        EnergyKwh += kwh;
        EnergyCostUsd += tick.EnergyCostUsd;
        return tick;
    }

    /// <returns>Satoshis credited by this share under a PPS-equivalent model (0 if rejected).</returns>
    public double RecordShare(bool accepted, double shareDifficulty, EconomicsAssumptions a)
    {
        if (!accepted)
        {
            RejectedShares++;
            return 0;
        }

        AcceptedShares++;
        var sats = shareDifficulty / a.NetworkDifficulty * a.BlockSubsidyBtc * 1e8;
        ShareSats += sats;
        return sats;
    }
}
