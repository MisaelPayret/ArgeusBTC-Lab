using System.Text.Json;

namespace ArgeusBTC.Core.Pool;

public sealed record StratumBooleanResponseLimits(
    int MaxMessageBytes = StratumNotifyLimits.DefaultMaxMessageBytes,
    int MaxJsonDepth = 16);

public sealed record StratumBooleanResponse(long RequestId, bool Result);

public enum StratumBooleanResponseError
{
    None,
    InvalidLimits,
    InvalidRequestId,
    MessageTooLarge,
    InvalidJson,
    InvalidShape,
    DuplicateProperty,
    UnexpectedProperty,
    UnexpectedId,
    PoolError,
}

public sealed record StratumBooleanResponseParseResult(
    StratumBooleanResponse? Value,
    StratumBooleanResponseError Error,
    int? PoolErrorCode = null)
{
    public bool HasValue => Value is not null && Error == StratumBooleanResponseError.None;
}

public static class StratumBooleanResponseParser
{
    /// <summary>Parses an offline Stratum boolean response for a caller-matched pending request ID.</summary>
    public static StratumBooleanResponseParseResult Parse(
        ReadOnlyMemory<byte> utf8Json,
        long expectedRequestId,
        StratumBooleanResponseLimits? limits = null)
    {
        limits ??= new StratumBooleanResponseLimits();
        if (limits.MaxMessageBytes is <= 0 or > StratumNotifyLimits.AbsoluteMaxMessageBytes ||
            limits.MaxJsonDepth is <= 0 or > 64)
        {
            return Failure(StratumBooleanResponseError.InvalidLimits);
        }
        if (expectedRequestId < 0)
        {
            return Failure(StratumBooleanResponseError.InvalidRequestId);
        }
        if (utf8Json.Length > limits.MaxMessageBytes)
        {
            return Failure(StratumBooleanResponseError.MessageTooLarge);
        }

        try
        {
            using var document = JsonDocument.Parse(
                utf8Json,
                new JsonDocumentOptions { MaxDepth = limits.MaxJsonDepth });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Failure(StratumBooleanResponseError.InvalidShape);
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var id = default(JsonElement);
            var result = default(JsonElement);
            var error = default(JsonElement);
            foreach (var property in root.EnumerateObject())
            {
                var name = StratumJsonNotificationEnvelope.ReadPropertyName(property);
                if (!names.Add(name))
                {
                    return Failure(StratumBooleanResponseError.DuplicateProperty);
                }
                switch (name)
                {
                    case "id":
                        id = property.Value;
                        break;
                    case "result":
                        result = property.Value;
                        break;
                    case "error":
                        error = property.Value;
                        break;
                    default:
                        return Failure(StratumBooleanResponseError.UnexpectedProperty);
                }
            }

            if (id.ValueKind != JsonValueKind.Number || !id.TryGetInt64(out var requestId) ||
                requestId < 0 || result.ValueKind == JsonValueKind.Undefined ||
                error.ValueKind == JsonValueKind.Undefined)
            {
                return Failure(StratumBooleanResponseError.InvalidShape);
            }
            if (requestId != expectedRequestId)
            {
                return Failure(StratumBooleanResponseError.UnexpectedId);
            }
            if (error.ValueKind != JsonValueKind.Null)
            {
                if (error.ValueKind == JsonValueKind.String)
                {
                    StratumJsonNotificationEnvelope.TryGetString(error, out _);
                }
                if (result.ValueKind != JsonValueKind.Null || error.ValueKind != JsonValueKind.Array ||
                    error.GetArrayLength() != 3 || error[0].ValueKind != JsonValueKind.Number ||
                    !error[0].TryGetInt32(out var code) ||
                    !StratumJsonNotificationEnvelope.TryGetString(error[1], out _))
                {
                    return Failure(StratumBooleanResponseError.InvalidShape);
                }

                return new StratumBooleanResponseParseResult(null, StratumBooleanResponseError.PoolError, code);
            }
            if (result.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return Failure(StratumBooleanResponseError.InvalidShape);
            }

            return new StratumBooleanResponseParseResult(
                new StratumBooleanResponse(requestId, result.GetBoolean()),
                StratumBooleanResponseError.None);
        }
        catch (JsonException)
        {
            return Failure(StratumBooleanResponseError.InvalidJson);
        }
    }

    private static StratumBooleanResponseParseResult Failure(StratumBooleanResponseError error) =>
        new(null, error);
}
