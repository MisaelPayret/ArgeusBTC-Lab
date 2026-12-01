using System.Text;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumShareTargetCalculatorTests
{
    private const string BitcoinReference =
        "00000000ffff0000000000000000000000000000000000000000000000000000";
    private const string PoolReference =
        "00000000ffffffffffffffffffffffffffffffffffffffffffffffffffffffff";

    [Theory]
    [InlineData("1", "00000000ffff0000000000000000000000000000000000000000000000000000")]
    [InlineData("2", "000000007fff8000000000000000000000000000000000000000000000000000")]
    [InlineData("0.5", "00000001fffe0000000000000000000000000000000000000000000000000000")]
    [InlineData("0.00000001", "05f5db0a1f000000000000000000000000000000000000000000000000000000")]
    [InlineData("1e-8", "05f5db0a1f000000000000000000000000000000000000000000000000000000")]
    [InlineData("1.25E+12", "000000000000000000e12d32143871c25f1a527d8c60be6909193b3a9d7866c4")]
    [InlineData("2.50e+1", "000000000a3d6666666666666666666666666666666666666666666666666666")]
    [InlineData("1e00000000000000000000000000000000000000000000000000000000000000001", "0000000019998000000000000000000000000000000000000000000000000000")]
    [InlineData("0.12345678901234567890123456789", "0000000819918139192ce2c4d2b2cbdeaa0f9ce84d1cc60ebd397917cedbbd89")]
    [InlineData("1e67", "0000000000000000000000000000000000000000000000000000000000000002")]
    public void Converts_decimal_difficulty_to_exact_big_endian_256_bit_target(
        string difficulty,
        string expectedTarget)
    {
        var result = StratumShareTargetCalculator.Calculate(
            new StratumDifficultyUpdate(difficulty),
            Convert.FromHexString(BitcoinReference));

        Assert.True(result.HasValue);
        Assert.Equal(ShareTargetCalculationError.None, result.Error);
        Assert.Equal(Convert.FromHexString(expectedTarget), result.Target.ToArray());
    }

    [Fact]
    public void Uses_the_supplied_pool_reference_and_floors_fractional_targets()
    {
        var result = StratumShareTargetCalculator.Calculate(
            new StratumDifficultyUpdate("2"),
            Convert.FromHexString(PoolReference));

        Assert.True(result.HasValue);
        Assert.Equal(
            Convert.FromHexString("000000007fffffffffffffffffffffffffffffffffffffffffffffffffffffff"),
            result.Target.ToArray());
    }

    [Fact]
    public void Parsed_notification_can_be_converted_without_losing_decimal_digits()
    {
        var message = Encoding.UTF8.GetBytes(
            """{"id":null,"method":"mining.set_difficulty","params":[0.12345678901234567890123456789]}""");
        var parsed = StratumSetDifficultyParser.Parse(message);
        Assert.True(parsed.HasValue);

        var result = StratumShareTargetCalculator.Calculate(
            parsed.Value,
            Convert.FromHexString(BitcoinReference));

        Assert.True(result.HasValue);
        Assert.Equal(
            Convert.FromHexString("0000000819918139192ce2c4d2b2cbdeaa0f9ce84d1cc60ebd397917cedbbd89"),
            result.Target.ToArray());
    }

    [Theory]
    [InlineData("")]
    [InlineData("0e100")]
    [InlineData("-1")]
    [InlineData("01")]
    [InlineData("1.")]
    [InlineData("1e")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("\"1\"")]
    public void Rejects_invalid_nonpositive_or_non_json_difficulty(string difficulty)
    {
        var result = StratumShareTargetCalculator.Calculate(
            new StratumDifficultyUpdate(difficulty),
            Convert.FromHexString(BitcoinReference));

        Assert.Equal(ShareTargetCalculationError.InvalidDifficulty, result.Error);
        Assert.False(result.HasValue);
        Assert.True(result.Target.IsEmpty);
    }

    [Fact]
    public void Rejects_missing_update_and_invalid_reference_targets()
    {
        var validReference = Convert.FromHexString(BitcoinReference);
        Assert.Equal(
            ShareTargetCalculationError.InvalidDifficulty,
            StratumShareTargetCalculator.Calculate(null, validReference).Error);
        Assert.Equal(
            ShareTargetCalculationError.InvalidReferenceTarget,
            StratumShareTargetCalculator.Calculate(new StratumDifficultyUpdate("1"), new byte[31]).Error);
        Assert.Equal(
            ShareTargetCalculationError.InvalidReferenceTarget,
            StratumShareTargetCalculator.Calculate(new StratumDifficultyUpdate("1"), new byte[33]).Error);
        Assert.Equal(
            ShareTargetCalculationError.InvalidReferenceTarget,
            StratumShareTargetCalculator.Calculate(new StratumDifficultyUpdate("1"), new byte[32]).Error);
    }

    [Fact]
    public void Rejects_targets_that_cannot_fit_a_nonzero_256_bit_integer()
    {
        var smallestReference = new byte[32];
        smallestReference[^1] = 1;
        var largestReference = Enumerable.Repeat((byte)0xff, 32).ToArray();

        Assert.Equal(
            ShareTargetCalculationError.TargetTooSmall,
            StratumShareTargetCalculator.Calculate(new StratumDifficultyUpdate("2"), smallestReference).Error);
        Assert.Equal(
            ShareTargetCalculationError.TargetTooLarge,
            StratumShareTargetCalculator.Calculate(new StratumDifficultyUpdate("0.5"), largestReference).Error);

        var maximum = StratumShareTargetCalculator.Calculate(new StratumDifficultyUpdate("1"), largestReference);
        Assert.True(maximum.HasValue);
        Assert.Equal(largestReference, maximum.Target.ToArray());
    }

    [Fact]
    public void Decimal_differences_beyond_double_precision_change_target_boundaries()
    {
        var maximum = Enumerable.Repeat((byte)0xff, 32).ToArray();
        var minimum = new byte[32];
        minimum[^1] = 1;
        var aboveOne = new StratumDifficultyUpdate("1.00000000000000000000000000001");
        var belowOne = new StratumDifficultyUpdate("0.99999999999999999999999999999");

        var result = StratumShareTargetCalculator.Calculate(aboveOne, maximum);

        Assert.True(result.HasValue);
        Assert.Equal(
            Convert.FromHexString("ffffffffffffffffffffffff352d080aca65c4c1f6911ba88d1159fa57f776d4"),
            result.Target.ToArray());
        Assert.Equal(ShareTargetCalculationError.TargetTooLarge, StratumShareTargetCalculator.Calculate(belowOne, maximum).Error);
        Assert.Equal(ShareTargetCalculationError.TargetTooSmall, StratumShareTargetCalculator.Calculate(aboveOne, minimum).Error);
    }

    [Fact]
    public void Checks_maximum_after_flooring_the_exact_fraction()
    {
        var maximum = Enumerable.Repeat((byte)0xff, 32).ToArray();
        var justBelowOne = new StratumDifficultyUpdate("0." + new string('9', 78));
        var slightlySmaller = new StratumDifficultyUpdate("0." + new string('9', 77));

        var valid = StratumShareTargetCalculator.Calculate(justBelowOne, maximum);

        Assert.True(valid.HasValue);
        Assert.Equal(maximum, valid.Target.ToArray());
        Assert.Equal(
            ShareTargetCalculationError.TargetTooLarge,
            StratumShareTargetCalculator.Calculate(slightlySmaller, maximum).Error);
    }

    [Fact]
    public void Rejects_invalid_unicode_and_a_null_number_in_a_manually_constructed_update()
    {
        var reference = Convert.FromHexString(BitcoinReference);

        Assert.Equal(
            ShareTargetCalculationError.InvalidDifficulty,
            StratumShareTargetCalculator.Calculate(new StratumDifficultyUpdate("1\uD800"), reference).Error);
        Assert.Equal(
            ShareTargetCalculationError.InvalidDifficulty,
            StratumShareTargetCalculator.Calculate(new StratumDifficultyUpdate(null!), reference).Error);
    }

    [Theory]
    [InlineData("1e513")]
    [InlineData("1e-513")]
    [InlineData("1e999999999999999999999999999999999999999999")]
    public void Rejects_unbounded_exponents_before_large_power_allocations(string difficulty)
    {
        var result = StratumShareTargetCalculator.Calculate(
            new StratumDifficultyUpdate(difficulty),
            Convert.FromHexString(BitcoinReference));

        Assert.Equal(ShareTargetCalculationError.ExponentOutOfRange, result.Error);
    }

    [Theory]
    [InlineData("1e512", ShareTargetCalculationError.TargetTooSmall)]
    [InlineData("1e-512", ShareTargetCalculationError.TargetTooLarge)]
    public void Exponent_boundary_is_processed_without_floating_point(
        string difficulty,
        ShareTargetCalculationError expected)
    {
        var result = StratumShareTargetCalculator.Calculate(
            new StratumDifficultyUpdate(difficulty),
            Convert.FromHexString(BitcoinReference));

        Assert.Equal(expected, result.Error);
    }

    [Fact]
    public void Enforces_difficulty_token_length_without_rejecting_its_exact_boundary()
    {
        var reference = Convert.FromHexString(BitcoinReference);
        var exactLength = "1." + new string('0', 126);
        var oversized = "1." + new string('0', 127);

        var accepted = StratumShareTargetCalculator.Calculate(new StratumDifficultyUpdate(exactLength), reference);
        Assert.True(accepted.HasValue);
        Assert.Equal(reference, accepted.Target.ToArray());
        Assert.Equal(
            ShareTargetCalculationError.DifficultyTooLong,
            StratumShareTargetCalculator.Calculate(new StratumDifficultyUpdate(oversized), reference).Error);
    }
}
