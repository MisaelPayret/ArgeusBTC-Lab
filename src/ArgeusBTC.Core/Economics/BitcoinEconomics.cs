namespace ArgeusBTC.Core.Economics;

public sealed record EconomicsInput(
    double HashesPerSecond,
    double NetworkDifficulty,
    double BlockSubsidyBtc,
    double BtcPriceUsd,
    double PowerWatts,
    double ElectricityUsdPerKwh,
    double Days);

public sealed record EconomicsResult(
    double ExpectedBtc,
    double ExpectedSatoshis,
    double GrossUsd,
    double EnergyKwh,
    double EnergyCostUsd,
    double NetUsd,
    double ExpectedYearsPerBlock,
    double BreakEvenHashesPerSecond);

/// <summary>Statistical expectation for solo-equivalent revenue; excludes fees, stales and variance.</summary>
public static class BitcoinEconomics
{
    private const double TwoPow32 = 4294967296d;
    private const double SecondsPerYear = 365.25 * 86400;

    public static EconomicsResult Estimate(EconomicsInput i)
    {
        if (i.NetworkDifficulty <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(i), "Network difficulty must be positive.");
        }

        var seconds = i.Days * 86400;
        var hashesPerBlock = i.NetworkDifficulty * TwoPow32;
        var btc = i.HashesPerSecond * seconds / hashesPerBlock * i.BlockSubsidyBtc;
        var gross = btc * i.BtcPriceUsd;
        var kwh = i.PowerWatts * seconds / 3_600_000d;
        var cost = kwh * i.ElectricityUsdPerKwh;

        var yearsPerBlock = i.HashesPerSecond > 0
            ? hashesPerBlock / i.HashesPerSecond / SecondsPerYear
            : double.PositiveInfinity;

        var revenuePerHash = i.BlockSubsidyBtc * i.BtcPriceUsd / hashesPerBlock;
        var costPerSecond = i.PowerWatts / 3_600_000d * i.ElectricityUsdPerKwh;
        var breakEven = revenuePerHash > 0 ? costPerSecond / revenuePerHash : double.PositiveInfinity;

        return new EconomicsResult(btc, btc * 1e8, gross, kwh, cost, gross - cost, yearsPerBlock, breakEven);
    }
}
