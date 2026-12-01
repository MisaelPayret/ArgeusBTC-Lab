namespace ArgeusBTC.Core.Pool;

public sealed record StratumShowMessageLimits(
    int MaxMessageBytes = StratumNotifyLimits.DefaultMaxMessageBytes,
    int MaxJsonDepth = 16,
    int MaxMessageCharacters = 1024);

public sealed record StratumShowMessage(string Message);

public enum StratumShowMessageParseError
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
    TextTooLong,
}

public sealed record StratumShowMessageParseResult(StratumShowMessage? Value, StratumShowMessageParseError Error)
{
    public bool HasValue => Value is not null && Error == StratumShowMessageParseError.None;
}

public static class StratumShowMessageParser
{
    private const int AbsoluteMaxJsonDepth = 64;
    private const int AbsoluteMaxMessageCharacters = 65_536;

    /// <summary>Parses bounded server text as data only; it performs no display or command execution.</summary>
    public static StratumShowMessageParseResult Parse(
        ReadOnlyMemory<byte> utf8Json,
        StratumShowMessageLimits? limits = null)
    {
        limits ??= new StratumShowMessageLimits();
        if (limits.MaxMessageBytes is <= 0 or > StratumNotifyLimits.AbsoluteMaxMessageBytes ||
            limits.MaxJsonDepth is <= 0 or > AbsoluteMaxJsonDepth ||
            limits.MaxMessageCharacters is < 0 or > AbsoluteMaxMessageCharacters)
        {
            return Failure(StratumShowMessageParseError.InvalidLimits);
        }

        var envelopeError = StratumJsonNotificationEnvelope.TryOpen(
            utf8Json,
            limits.MaxMessageBytes,
            limits.MaxJsonDepth,
            "client.show_message",
            out var document,
            out var parameters);
        if (envelopeError != StratumNotificationEnvelopeError.None)
        {
            return Failure(MapEnvelopeError(envelopeError));
        }

        using (document!)
        {
            if (parameters.GetArrayLength() != 1)
            {
                return Failure(StratumShowMessageParseError.InvalidParameters);
            }
            string message;
            try
            {
                if (!StratumJsonNotificationEnvelope.TryGetString(parameters[0], out message))
                {
                    return Failure(StratumShowMessageParseError.InvalidParameters);
                }
            }
            catch (System.Text.Json.JsonException)
            {
                return Failure(StratumShowMessageParseError.InvalidJson);
            }
            if (message.Length > limits.MaxMessageCharacters)
            {
                return Failure(StratumShowMessageParseError.TextTooLong);
            }

            return new StratumShowMessageParseResult(
                new StratumShowMessage(message),
                StratumShowMessageParseError.None);
        }
    }

    private static StratumShowMessageParseError MapEnvelopeError(StratumNotificationEnvelopeError error) =>
        error switch
        {
            StratumNotificationEnvelopeError.None => StratumShowMessageParseError.None,
            StratumNotificationEnvelopeError.MessageTooLarge => StratumShowMessageParseError.MessageTooLarge,
            StratumNotificationEnvelopeError.InvalidJson => StratumShowMessageParseError.InvalidJson,
            StratumNotificationEnvelopeError.InvalidShape => StratumShowMessageParseError.InvalidShape,
            StratumNotificationEnvelopeError.DuplicateProperty => StratumShowMessageParseError.DuplicateProperty,
            StratumNotificationEnvelopeError.UnexpectedProperty => StratumShowMessageParseError.UnexpectedProperty,
            StratumNotificationEnvelopeError.UnsupportedMethod => StratumShowMessageParseError.UnsupportedMethod,
            _ => throw new ArgumentOutOfRangeException(nameof(error)),
        };

    private static StratumShowMessageParseResult Failure(StratumShowMessageParseError error) =>
        new(null, error);
}
