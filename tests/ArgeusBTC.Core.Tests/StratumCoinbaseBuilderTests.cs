using ArgeusBTC.Core.Bitcoin;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumCoinbaseBuilderTests
{
    private const string Prefix =
        "01000000010000000000000000000000000000000000000000000000000000000000000000ffffffff04";
    private const string Suffix = "ffffffff01" + "00f2052a01000000" + "00" + "00000000";

    [Fact]
    public void Inserts_negotiated_extranonces_in_order_and_validates_coinbase()
    {
        var result = StratumCoinbaseBuilder.Build(
            Notify(Prefix, Suffix),
            new StratumExtranonceUpdate("aAbB", 2),
            "cCdD");

        Assert.True(result.HasValue);
        Assert.Equal(StratumCoinbaseBuildError.None, result.Error);
        Assert.Equal(BitcoinTransactionSerializationError.None, result.TransactionError);
        Assert.Equal(Convert.FromHexString(Prefix + "aAbBcCdD" + Suffix), result.Coinbase.ToArray());
    }

    [Fact]
    public void Build_with_BIP34_height_checks_the_assembled_coinbase()
    {
        var prefix = "0100000001" + new string('0', 64) + "ffffffff09" + "035b7a03";
        var suffix = "00" + Suffix;

        var result = StratumCoinbaseBuilder.BuildWithBip34Height(
            Notify(prefix, suffix),
            new StratumExtranonceUpdate("aabb", 2),
            "ccdd",
            227_931);
        var mismatchedHeight = StratumCoinbaseBuilder.BuildWithBip34Height(
            Notify(prefix, suffix),
            new StratumExtranonceUpdate("aabb", 2),
            "ccdd",
            227_932);

        Assert.True(result.HasValue);
        Assert.Equal(BitcoinTransactionSerializationError.None, result.TransactionError);
        Assert.Equal(StratumCoinbaseBuildError.InvalidCoinbase, mismatchedHeight.Error);
        Assert.Equal(BitcoinTransactionSerializationError.CoinbaseHeightMismatch, mismatchedHeight.TransactionError);
        Assert.True(mismatchedHeight.Coinbase.IsEmpty);
    }

    [Fact]
    public void Rejects_extranonce2_unless_it_matches_negotiated_size()
    {
        var result = StratumCoinbaseBuilder.Build(
            Notify(Prefix, Suffix),
            new StratumExtranonceUpdate("aabb", 2),
            "cc");

        Assert.Equal(StratumCoinbaseBuildError.Extranonce2SizeMismatch, result.Error);
        Assert.True(result.Coinbase.IsEmpty);
    }

    [Theory]
    [InlineData("abc", StratumCoinbaseBuildError.InvalidExtranonce)]
    [InlineData("zz", StratumCoinbaseBuildError.InvalidExtranonce)]
    public void Rejects_invalid_extranonce2_hex(string extranonce2, StratumCoinbaseBuildError expected)
    {
        var result = StratumCoinbaseBuilder.Build(
            Notify(Prefix, Suffix),
            new StratumExtranonceUpdate("aabb", 2),
            extranonce2);

        Assert.Equal(expected, result.Error);
    }

    [Theory]
    [InlineData("abc", 0, StratumCoinbaseBuildError.InvalidExtranonce)]
    [InlineData("zz", 0, StratumCoinbaseBuildError.InvalidExtranonce)]
    [InlineData("aabb", -1, StratumCoinbaseBuildError.InvalidExtranonce)]
    [InlineData("aabb", 4097, StratumCoinbaseBuildError.InvalidExtranonce)]
    public void Rejects_invalid_negotiated_extranonce(string extranonce1, int size, StratumCoinbaseBuildError expected)
    {
        var result = StratumCoinbaseBuilder.Build(
            Notify(Prefix, Suffix),
            new StratumExtranonceUpdate(extranonce1, size),
            "ccdd");

        Assert.Equal(expected, result.Error);
    }

    [Fact]
    public void Rejects_partial_coinbase_with_invalid_structure()
    {
        var malformedPrefix = Prefix[..^2] + "64";

        var result = StratumCoinbaseBuilder.Build(
            Notify(malformedPrefix, Suffix),
            new StratumExtranonceUpdate("aabb", 2),
            "ccdd");

        Assert.Equal(StratumCoinbaseBuildError.InvalidCoinbase, result.Error);
        Assert.Equal(BitcoinTransactionSerializationError.Truncated, result.TransactionError);
        Assert.True(result.Coinbase.IsEmpty);
    }

    [Fact]
    public void Rejects_empty_or_invalid_notify_snapshot()
    {
        var emptyJob = Notify(Prefix, Suffix) with { JobId = "" };
        var invalidHex = Notify(Prefix, Suffix) with { CoinbaseSuffixHex = "not-hex" };

        Assert.Equal(StratumCoinbaseBuildError.InvalidJob, StratumCoinbaseBuilder.Build(
            emptyJob, new("aabb", 2), "ccdd").Error);
        Assert.Equal(StratumCoinbaseBuildError.InvalidJob, StratumCoinbaseBuilder.Build(
            invalidHex, new("aabb", 2), "ccdd").Error);
    }

    [Fact]
    public void Enforces_combined_coinbase_limit_before_assembly()
    {
        var result = StratumCoinbaseBuilder.Build(
            Notify(Prefix, Suffix),
            new StratumExtranonceUpdate("aabb", 2),
            "ccdd",
            new(MaxCoinbaseBytes: 60));

        Assert.Equal(StratumCoinbaseBuildError.CoinbaseTooLarge, result.Error);
        Assert.True(result.Coinbase.IsEmpty);
    }

    [Fact]
    public void Rejects_oversized_hex_fields_before_scanning_or_decoding_them()
    {
        var oversizedPrefix = Notify(new string('z', 128), Suffix);
        var oversizedExtranonce = new StratumExtranonceUpdate(new string('z', 66), 2);

        Assert.Equal(StratumCoinbaseBuildError.CoinbaseTooLarge,
            StratumCoinbaseBuilder.Build(oversizedPrefix, new("aabb", 2), "ccdd", new(MaxCoinbaseBytes: 32)).Error);
        Assert.Equal(StratumCoinbaseBuildError.ExtranonceTooLarge,
            StratumCoinbaseBuilder.Build(Notify(Prefix, Suffix), oversizedExtranonce, "ccdd").Error);
        Assert.Equal(StratumCoinbaseBuildError.ExtranonceTooLarge,
            StratumCoinbaseBuilder.Build(Notify(Prefix, Suffix), new("aabb", 2), new string('z', 66)).Error);
    }

    [Fact]
    public void Rejects_invalid_limits()
    {
        var result = StratumCoinbaseBuilder.Build(
            Notify(Prefix, Suffix),
            new StratumExtranonceUpdate("aabb", 2),
            "ccdd",
            new(MaxCoinbaseBytes: 0));

        Assert.Equal(StratumCoinbaseBuildError.InvalidLimits, result.Error);
    }

    private static StratumNotify Notify(string prefix, string suffix) =>
        new("job-1", new string('0', 64), prefix, suffix, Array.Empty<string>(), 1, 0x1d00ffff, 1, true);
}
