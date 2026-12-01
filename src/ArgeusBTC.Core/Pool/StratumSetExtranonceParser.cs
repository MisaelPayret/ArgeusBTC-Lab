using System.Text.Json;

namespace ArgeusBTC.Core.Pool;

public sealed record StratumSetExtranonceLimits(
    int MaxMessageBytes = StratumNotifyLimits.DefaultMaxMessageBytes,
    int MaxJsonDepth = 16,
    int MaxExtranonce1Bytes = 32,
    int MaxExtranonce2Size = 32);

/// <summary>Extranonce1 remains in the exact hexadecimal order supplied by the pool.</summary>
public sealed record StratumExtranonceUpdate(string Extranonce1Hex, int Extranonce2Size);

public enum StratumSetExtranonceParseError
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
    InvalidHex,
    Extranonce1TooLarge,
    Extranonce2SizeOutOfRange,
}

public sealed record StratumSetExtranonceParseResult(
    StratumExtranonceUpdate? Value,
    StratumSetExtranonceParseError Error)
{
    public bool HasValue => Value is not null && Error == StratumSetExtranonceParseError.None;
}

public static class StratumSetExtranonceParser
{
    private const int AbsoluteMaxJsonDepth = 64;
    private const int AbsoluteMaxExtranonceBytes = 4096;

    public static StratumSetExtranonceParseResult Parse(
        ReadOnlyMemory<byte> utf8Json,
        StratumSetExtranonceLimits? limits = null)
    {
        limits ??= new StratumSetExtranonceLimits();
        if (!AreValid(limits))
        {
            return Failure(StratumSetExtranonceParseError.InvalidLimits);
        }

        try
        {
            var envelopeError = StratumJsonNotificationEnvelope.TryOpen(
                utf8Json,
                limits.MaxMessageBytes,
                limits.MaxJsonDepth,
                "mining.set_extranonce",
                out var document,
                out var parameters);
            if (envelopeError != StratumNotificationEnvelopeError.None)
            {
                return Failure(MapEnvelopeError(envelopeError));
            }

            using (document!)
            {
                if (parameters.GetArrayLength() != 2)
                {
                    return Failure(StratumSetExtranonceParseError.InvalidParameters);
                }

                if (!StratumJsonNotificationEnvelope.TryGetString(parameters[0], out var extranonce1) ||
                    !StratumJsonNotificationEnvelope.IsHex(extranonce1))
                {
                    return Failure(StratumSetExtranonceParseError.InvalidHex);
                }
                if (extranonce1.Length / 2 > limits.MaxExtranonce1Bytes)
                {
                    return Failure(StratumSetExtranonceParseError.Extranonce1TooLarge);
                }

                var extranonce2SizeElement = parameters[1];
                if (extranonce2SizeElement.ValueKind != JsonValueKind.Number ||
                    !extranonce2SizeElement.TryGetInt32(out var extranonce2Size))
                {
                    return Failure(StratumSetExtranonceParseError.InvalidParameters);
                }
                if (extranonce2Size is < 0 || extranonce2Size > limits.MaxExtranonce2Size)
                {
                    return Failure(StratumSetExtranonceParseError.Extranonce2SizeOutOfRange);
                }

                return new StratumSetExtranonceParseResult(
                    new StratumExtranonceUpdate(extranonce1, extranonce2Size),
                    StratumSetExtranonceParseError.None);
            }
        }
        catch (JsonException)
        {
            return Failure(StratumSetExtranonceParseError.InvalidJson);
        }
    }

    private static bool AreValid(StratumSetExtranonceLimits limits) =>
        limits.MaxMessageBytes is > 0 and <= StratumNotifyLimits.AbsoluteMaxMessageBytes &&
        limits.MaxJsonDepth is > 0 and <= AbsoluteMaxJsonDepth &&
        limits.MaxExtranonce1Bytes is >= 0 and <= AbsoluteMaxExtranonceBytes &&
        limits.MaxExtranonce2Size is >= 0 and <= AbsoluteMaxExtranonceBytes;

    private static StratumSetExtranonceParseError MapEnvelopeError(
        StratumNotificationEnvelopeError error) =>
        error switch
        {
            StratumNotificationEnvelopeError.None => StratumSetExtranonceParseError.None,
            StratumNotificationEnvelopeError.MessageTooLarge => StratumSetExtranonceParseError.MessageTooLarge,
            StratumNotificationEnvelopeError.InvalidJson => StratumSetExtranonceParseError.InvalidJson,
            StratumNotificationEnvelopeError.InvalidShape => StratumSetExtranonceParseError.InvalidShape,
            StratumNotificationEnvelopeError.DuplicateProperty => StratumSetExtranonceParseError.DuplicateProperty,
            StratumNotificationEnvelopeError.UnexpectedProperty => StratumSetExtranonceParseError.UnexpectedProperty,
            StratumNotificationEnvelopeError.UnsupportedMethod => StratumSetExtranonceParseError.UnsupportedMethod,
            _ => throw new ArgumentOutOfRangeException(nameof(error)),
        };

    private static StratumSetExtranonceParseResult Failure(StratumSetExtranonceParseError error) =>
        new(null, error);
}
