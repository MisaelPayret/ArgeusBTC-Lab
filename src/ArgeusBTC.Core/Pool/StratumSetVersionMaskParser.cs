using System.Text.Json;

namespace ArgeusBTC.Core.Pool;

public sealed record StratumSetVersionMaskLimits(
    int MaxMessageBytes = StratumNotifyLimits.DefaultMaxMessageBytes,
    int MaxJsonDepth = 16);

/// <summary>Unsigned mask supplied by a Stratum version-rolling server.</summary>
public sealed record StratumVersionMaskUpdate(uint Mask);

public enum StratumSetVersionMaskParseError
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
    InvalidMask,
}

public sealed record StratumSetVersionMaskParseResult(
    StratumVersionMaskUpdate? Value,
    StratumSetVersionMaskParseError Error)
{
    public bool HasValue => Value is not null && Error == StratumSetVersionMaskParseError.None;
}

public static class StratumSetVersionMaskParser
{
    private const int AbsoluteMaxJsonDepth = 64;

    public static StratumSetVersionMaskParseResult Parse(
        ReadOnlyMemory<byte> utf8Json,
        StratumSetVersionMaskLimits? limits = null)
    {
        limits ??= new StratumSetVersionMaskLimits();
        if (limits.MaxMessageBytes is <= 0 or > StratumNotifyLimits.AbsoluteMaxMessageBytes ||
            limits.MaxJsonDepth is <= 0 or > AbsoluteMaxJsonDepth)
        {
            return Failure(StratumSetVersionMaskParseError.InvalidLimits);
        }

        try
        {
            var envelopeError = StratumJsonNotificationEnvelope.TryOpen(
                utf8Json,
                limits.MaxMessageBytes,
                limits.MaxJsonDepth,
                "mining.set_version_mask",
                out var document,
                out var parameters);
            if (envelopeError != StratumNotificationEnvelopeError.None)
            {
                return Failure(MapEnvelopeError(envelopeError));
            }

            using (document!)
            {
                if (parameters.GetArrayLength() != 1 ||
                    parameters[0].ValueKind != JsonValueKind.String)
                {
                    return Failure(StratumSetVersionMaskParseError.InvalidParameters);
                }
                if (!StratumJsonNotificationEnvelope.TryParseUInt32(parameters[0], out var mask))
                {
                    return Failure(StratumSetVersionMaskParseError.InvalidMask);
                }

                return new StratumSetVersionMaskParseResult(
                    new StratumVersionMaskUpdate(mask),
                    StratumSetVersionMaskParseError.None);
            }
        }
        catch (JsonException)
        {
            return Failure(StratumSetVersionMaskParseError.InvalidJson);
        }
    }

    private static StratumSetVersionMaskParseError MapEnvelopeError(
        StratumNotificationEnvelopeError error) =>
        error switch
        {
            StratumNotificationEnvelopeError.None => StratumSetVersionMaskParseError.None,
            StratumNotificationEnvelopeError.MessageTooLarge => StratumSetVersionMaskParseError.MessageTooLarge,
            StratumNotificationEnvelopeError.InvalidJson => StratumSetVersionMaskParseError.InvalidJson,
            StratumNotificationEnvelopeError.InvalidShape => StratumSetVersionMaskParseError.InvalidShape,
            StratumNotificationEnvelopeError.DuplicateProperty => StratumSetVersionMaskParseError.DuplicateProperty,
            StratumNotificationEnvelopeError.UnexpectedProperty => StratumSetVersionMaskParseError.UnexpectedProperty,
            StratumNotificationEnvelopeError.UnsupportedMethod => StratumSetVersionMaskParseError.UnsupportedMethod,
            _ => throw new ArgumentOutOfRangeException(nameof(error)),
        };

    private static StratumSetVersionMaskParseResult Failure(StratumSetVersionMaskParseError error) =>
        new(null, error);
}
