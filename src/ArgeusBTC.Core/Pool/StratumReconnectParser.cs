using System.Text.Json;

namespace ArgeusBTC.Core.Pool;

public sealed record StratumReconnectLimits(
    int MaxMessageBytes = StratumNotifyLimits.DefaultMaxMessageBytes,
    int MaxJsonDepth = 16,
    int MaxHostCharacters = 253,
    int MaxWaitSeconds = 3600);

/// <summary>Untrusted reconnect suggestion; it does not authorize or perform a connection.</summary>
public sealed record StratumReconnectRequest(string Host, int Port, int? WaitSeconds);

public enum StratumReconnectParseError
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
    InvalidHost,
    HostTooLong,
    PortOutOfRange,
    WaitTimeOutOfRange,
}

public sealed record StratumReconnectParseResult(StratumReconnectRequest? Value, StratumReconnectParseError Error)
{
    public bool HasValue => Value is not null && Error == StratumReconnectParseError.None;
}

public static class StratumReconnectParser
{
    private const int AbsoluteMaxJsonDepth = 64;
    private const int AbsoluteMaxHostCharacters = 4096;
    private const int AbsoluteMaxWaitSeconds = 24 * 60 * 60;

    public static StratumReconnectParseResult Parse(
        ReadOnlyMemory<byte> utf8Json,
        StratumReconnectLimits? limits = null)
    {
        limits ??= new StratumReconnectLimits();
        if (limits.MaxMessageBytes is <= 0 or > StratumNotifyLimits.AbsoluteMaxMessageBytes ||
            limits.MaxJsonDepth is <= 0 or > AbsoluteMaxJsonDepth ||
            limits.MaxHostCharacters is <= 0 or > AbsoluteMaxHostCharacters ||
            limits.MaxWaitSeconds is < 0 or > AbsoluteMaxWaitSeconds)
        {
            return Failure(StratumReconnectParseError.InvalidLimits);
        }

        var envelopeError = StratumJsonNotificationEnvelope.TryOpen(
            utf8Json,
            limits.MaxMessageBytes,
            limits.MaxJsonDepth,
            "client.reconnect",
            out var document,
            out var parameters);
        if (envelopeError != StratumNotificationEnvelopeError.None)
        {
            return Failure(MapEnvelopeError(envelopeError));
        }

        try
        {
            using (document!)
            {
                if (parameters.GetArrayLength() is < 2 or > 3 ||
                    !StratumJsonNotificationEnvelope.TryGetString(parameters[0], out var host))
                {
                    return Failure(StratumReconnectParseError.InvalidParameters);
                }
                if (host.Length > limits.MaxHostCharacters)
                {
                    return Failure(StratumReconnectParseError.HostTooLong);
                }
                if (ContainsUnsafeHostCharacters(host))
                {
                    return Failure(StratumReconnectParseError.InvalidHost);
                }

                if (parameters[1].ValueKind != JsonValueKind.Number ||
                    !parameters[1].TryGetInt32(out var port))
                {
                    return Failure(StratumReconnectParseError.InvalidParameters);
                }
                if (port is < 0 or > 65_535)
                {
                    return Failure(StratumReconnectParseError.PortOutOfRange);
                }

                int? waitSeconds = null;
                if (parameters.GetArrayLength() == 3)
                {
                    if (parameters[2].ValueKind != JsonValueKind.Number ||
                        !parameters[2].TryGetInt32(out var wait))
                    {
                        return Failure(StratumReconnectParseError.InvalidParameters);
                    }
                    if (wait < 0 || wait > limits.MaxWaitSeconds)
                    {
                        return Failure(StratumReconnectParseError.WaitTimeOutOfRange);
                    }
                    waitSeconds = wait;
                }

                return new StratumReconnectParseResult(
                    new StratumReconnectRequest(host, port, waitSeconds),
                    StratumReconnectParseError.None);
            }
        }
        catch (JsonException)
        {
            return Failure(StratumReconnectParseError.InvalidJson);
        }
    }

    private static bool ContainsUnsafeHostCharacters(string host)
    {
        foreach (var character in host)
        {
            if (char.IsControl(character) || char.IsWhiteSpace(character) ||
                character is '/' or '\\' or '@' or '?' or '#')
            {
                return true;
            }
        }

        return false;
    }

    private static StratumReconnectParseError MapEnvelopeError(StratumNotificationEnvelopeError error) =>
        error switch
        {
            StratumNotificationEnvelopeError.None => StratumReconnectParseError.None,
            StratumNotificationEnvelopeError.MessageTooLarge => StratumReconnectParseError.MessageTooLarge,
            StratumNotificationEnvelopeError.InvalidJson => StratumReconnectParseError.InvalidJson,
            StratumNotificationEnvelopeError.InvalidShape => StratumReconnectParseError.InvalidShape,
            StratumNotificationEnvelopeError.DuplicateProperty => StratumReconnectParseError.DuplicateProperty,
            StratumNotificationEnvelopeError.UnexpectedProperty => StratumReconnectParseError.UnexpectedProperty,
            StratumNotificationEnvelopeError.UnsupportedMethod => StratumReconnectParseError.UnsupportedMethod,
            _ => throw new ArgumentOutOfRangeException(nameof(error)),
        };

    private static StratumReconnectParseResult Failure(StratumReconnectParseError error) =>
        new(null, error);
}
