using System.Numerics;
using System.Text.Json;

namespace ArgeusBTC.Core.Pool;

public enum ShareTargetCalculationError
{
    None,
    InvalidDifficulty,
    DifficultyTooLong,
    ExponentOutOfRange,
    InvalidReferenceTarget,
    TargetTooSmall,
    TargetTooLarge,
}

/// <summary>Successful targets are unsigned 32-byte big-endian integers.</summary>
public sealed record ShareTargetCalculationResult(
    ReadOnlyMemory<byte> Target,
    ShareTargetCalculationError Error)
{
    public bool HasValue => Target.Length == 32 && Error == ShareTargetCalculationError.None;
}

public static class StratumShareTargetCalculator
{
    private const int TargetBytes = 32;
    private const int MaxAbsoluteExponent = 512;
    private static readonly BigInteger MaxTarget = (BigInteger.One << 256) - BigInteger.One;

    /// <summary>
    /// Calculates floor(reference / difficulty) using the caller's difficulty-one convention.
    /// Both the reference and the resulting target are unsigned 32-byte big-endian integers.
    /// </summary>
    public static ShareTargetCalculationResult Calculate(
        StratumDifficultyUpdate? update,
        ReadOnlySpan<byte> difficultyOneTarget)
    {
        if (difficultyOneTarget.Length != TargetBytes)
        {
            return Failure(ShareTargetCalculationError.InvalidReferenceTarget);
        }

        var reference = new BigInteger(difficultyOneTarget, isUnsigned: true, isBigEndian: true);
        if (reference.IsZero)
        {
            return Failure(ShareTargetCalculationError.InvalidReferenceTarget);
        }

        var error = ParseDifficulty(update?.DifficultyJsonNumber, out var significand, out var power);
        if (error != ShareTargetCalculationError.None)
        {
            return Failure(error);
        }

        var numerator = reference;
        var denominator = significand;
        if (power < 0)
        {
            numerator *= BigInteger.Pow(10, -power);
        }
        else
        {
            denominator *= BigInteger.Pow(10, power);
        }

        var target = numerator / denominator;
        if (target.IsZero)
        {
            return Failure(ShareTargetCalculationError.TargetTooSmall);
        }
        if (target > MaxTarget)
        {
            return Failure(ShareTargetCalculationError.TargetTooLarge);
        }

        var encoded = target.ToByteArray(isUnsigned: true, isBigEndian: true);
        var padded = new byte[TargetBytes];
        encoded.CopyTo(padded, TargetBytes - encoded.Length);
        return new ShareTargetCalculationResult(padded, ShareTargetCalculationError.None);
    }

    private static ShareTargetCalculationError ParseDifficulty(
        string? number,
        out BigInteger significand,
        out int power)
    {
        significand = BigInteger.Zero;
        power = 0;
        if (string.IsNullOrEmpty(number))
        {
            return ShareTargetCalculationError.InvalidDifficulty;
        }
        if (number.Length > StratumSetDifficultyParser.AbsoluteMaxDifficultyNumberCharacters)
        {
            return ShareTargetCalculationError.DifficultyTooLong;
        }

        foreach (var character in number)
        {
            if (character is not (>= '0' and <= '9') and not '.' and not '-' and not '+' and not 'e' and not 'E')
            {
                return ShareTargetCalculationError.InvalidDifficulty;
            }
        }

        try
        {
            using var document = JsonDocument.Parse(number);
            if (document.RootElement.ValueKind != JsonValueKind.Number)
            {
                return ShareTargetCalculationError.InvalidDifficulty;
            }
        }
        catch (JsonException)
        {
            return ShareTargetCalculationError.InvalidDifficulty;
        }

        if (!StratumSetDifficultyParser.IsPositiveJsonNumber(number))
        {
            return ShareTargetCalculationError.InvalidDifficulty;
        }

        var exponentIndex = number.IndexOf('e');
        if (exponentIndex < 0)
        {
            exponentIndex = number.IndexOf('E');
        }
        var significandLength = exponentIndex < 0 ? number.Length : exponentIndex;
        var fractionalDigits = 0;
        var afterDecimalPoint = false;
        for (var index = 0; index < significandLength; index++)
        {
            var character = number[index];
            if (character == '.')
            {
                afterDecimalPoint = true;
                continue;
            }

            significand = (significand * 10) + (character - '0');
            if (afterDecimalPoint)
            {
                fractionalDigits++;
            }
        }

        var exponent = 0;
        if (exponentIndex >= 0)
        {
            var index = exponentIndex + 1;
            var negativeExponent = number[index] == '-';
            if (number[index] is '+' or '-')
            {
                index++;
            }

            for (; index < number.Length; index++)
            {
                var digit = number[index] - '0';
                if (exponent > (MaxAbsoluteExponent - digit) / 10)
                {
                    return ShareTargetCalculationError.ExponentOutOfRange;
                }
                exponent = (exponent * 10) + digit;
            }
            if (negativeExponent)
            {
                exponent = -exponent;
            }
        }

        power = exponent - fractionalDigits;
        return ShareTargetCalculationError.None;
    }

    private static ShareTargetCalculationResult Failure(ShareTargetCalculationError error) =>
        new(ReadOnlyMemory<byte>.Empty, error);
}
