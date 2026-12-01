using System.Text.Json;

namespace ArgeusBTC.Core.Pool;

public sealed record StratumSetDifficultyLimits(
    int MaxMessageBytes = StratumNotifyLimits.DefaultMaxMessageBytes,
    int MaxJsonDepth = 16,
    int MaxDifficultyNumberCharacters = 64);

/// <summary>Retains the exact positive JSON number; no share target is derived here.</summary>
public sealed record StratumDifficultyUpdate(string DifficultyJsonNumber);

public enum StratumSetDifficultyParseError
{
    None,
    InvalidLimits,
    MessageTooLarge,
    InvalidJson,
    InvalidShape,
    DuplicateProperty,
    UnexpectedProperty,
    UnsupportedMethod,
    InvalidParameters,
    InvalidDifficulty,
    DifficultyTooLong,
}

public sealed record StratumSetDifficultyParseResult(
    StratumDifficultyUpdate? Value,
    StratumSetDifficultyParseError Error)
{
    public bool HasValue => Value is not null && Error == StratumSetDifficultyParseError.None;
}

public static class StratumSetDifficultyParser
{
    private const int AbsoluteMaxJsonDepth = 64;
    internal const int AbsoluteMaxDifficultyNumberCharacters = 128;

    public static StratumSetDifficultyParseResult Parse(
        ReadOnlyMemory<byte> utf8Json,
        StratumSetDifficultyLimits? limits = null)
    {
        limits ??= new StratumSetDifficultyLimits();
        if (!AreValid(limits))
        {
            return Failure(StratumSetDifficultyParseError.InvalidLimits);
        }

        var envelopeError = StratumJsonNotificationEnvelope.TryOpen(
            utf8Json,
            limits.MaxMessageBytes,
            limits.MaxJsonDepth,
            "mining.set_difficulty",
            out var document,
            out var parameters);
        if (envelopeError != StratumNotificationEnvelopeError.None)
        {
            return Failure(MapEnvelopeError(envelopeError));
        }

        using (document!)
        {
            if (parameters.GetArrayLength() != 1 || parameters[0].ValueKind != JsonValueKind.Number)
            {
                return Failure(StratumSetDifficultyParseError.InvalidParameters);
            }

            var difficulty = parameters[0].GetRawText();
            if (difficulty.Length > limits.MaxDifficultyNumberCharacters)
            {
                return Failure(StratumSetDifficultyParseError.DifficultyTooLong);
            }
            if (!IsPositiveJsonNumber(difficulty))
            {
                return Failure(StratumSetDifficultyParseError.InvalidDifficulty);
            }

            return new StratumSetDifficultyParseResult(
                new StratumDifficultyUpdate(difficulty),
                StratumSetDifficultyParseError.None);
        }
    }

    private static bool AreValid(StratumSetDifficultyLimits limits) =>
        limits.MaxMessageBytes is > 0 and <= StratumNotifyLimits.AbsoluteMaxMessageBytes &&
        limits.MaxJsonDepth is > 0 and <= AbsoluteMaxJsonDepth &&
        limits.MaxDifficultyNumberCharacters is > 0 and <= AbsoluteMaxDifficultyNumberCharacters;

    internal static bool IsPositiveJsonNumber(string value)
    {
        if (value.Length == 0 || value[0] == '-')
        {
            return false;
        }

        var exponentIndex = value.IndexOf('e');
        if (exponentIndex < 0)
        {
            exponentIndex = value.IndexOf('E');
        }

        var significandLength = exponentIndex < 0 ? value.Length : exponentIndex;
        for (var index = 0; index < significandLength; index++)
        {
            if (value[index] is >= '1' and <= '9')
            {
                return true;
            }
        }

        return false;
    }

    private static StratumSetDifficultyParseError MapEnvelopeError(
        StratumNotificationEnvelopeError error) =>
        error switch
        {
            StratumNotificationEnvelopeError.None => StratumSetDifficultyParseError.None,
            StratumNotificationEnvelopeError.MessageTooLarge => StratumSetDifficultyParseError.MessageTooLarge,
            StratumNotificationEnvelopeError.InvalidJson => StratumSetDifficultyParseError.InvalidJson,
            StratumNotificationEnvelopeError.InvalidShape => StratumSetDifficultyParseError.InvalidShape,
            StratumNotificationEnvelopeError.DuplicateProperty => StratumSetDifficultyParseError.DuplicateProperty,
            StratumNotificationEnvelopeError.UnexpectedProperty => StratumSetDifficultyParseError.UnexpectedProperty,
            StratumNotificationEnvelopeError.UnsupportedMethod => StratumSetDifficultyParseError.UnsupportedMethod,
            _ => throw new ArgumentOutOfRangeException(nameof(error)),
        };

    private static StratumSetDifficultyParseResult Failure(StratumSetDifficultyParseError error) =>
        new(null, error);
}
