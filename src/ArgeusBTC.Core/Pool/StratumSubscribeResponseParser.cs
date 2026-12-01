using System.Text.Json;

namespace ArgeusBTC.Core.Pool;

public sealed record StratumSubscribeResponseLimits(
    int MaxMessageBytes = StratumNotifyLimits.DefaultMaxMessageBytes,
    int MaxJsonDepth = 16,
    int MaxSubscriptions = 32,
    int MaxSubscriptionTextCharacters = 256,
    int MaxExtranonce1Bytes = 32,
    int MaxExtranonce2Size = 32);

public sealed record StratumSubscription(string Method, string SubscriptionId);

public sealed record StratumSubscribeResponse(
    long RequestId,
    IReadOnlyList<StratumSubscription> Subscriptions,
    StratumExtranonceUpdate Extranonce);

public enum StratumSubscribeResponseError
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
    TooManySubscriptions,
    SubscriptionTextTooLong,
    InvalidHex,
    Extranonce1TooLarge,
    Extranonce2SizeOutOfRange,
}

public sealed record StratumSubscribeResponseParseResult(
    StratumSubscribeResponse? Value,
    StratumSubscribeResponseError Error,
    int? PoolErrorCode = null)
{
    public bool HasValue => Value is not null && Error == StratumSubscribeResponseError.None;
}

public static class StratumSubscribeResponseParser
{
    /// <summary>Parses one offline V1 response and requires its numeric ID to match the pending request.</summary>
    public static StratumSubscribeResponseParseResult Parse(
        ReadOnlyMemory<byte> utf8Json,
        long expectedRequestId,
        StratumSubscribeResponseLimits? limits = null)
    {
        limits ??= new StratumSubscribeResponseLimits();
        if (!AreValid(limits))
        {
            return Failure(StratumSubscribeResponseError.InvalidLimits);
        }
        if (expectedRequestId < 0)
        {
            return Failure(StratumSubscribeResponseError.InvalidRequestId);
        }
        if (utf8Json.Length > limits.MaxMessageBytes)
        {
            return Failure(StratumSubscribeResponseError.MessageTooLarge);
        }

        try
        {
            using var document = JsonDocument.Parse(
                utf8Json,
                new JsonDocumentOptions { MaxDepth = limits.MaxJsonDepth });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Failure(StratumSubscribeResponseError.InvalidShape);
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
                    return Failure(StratumSubscribeResponseError.DuplicateProperty);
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
                        return Failure(StratumSubscribeResponseError.UnexpectedProperty);
                }
            }

            if (id.ValueKind != JsonValueKind.Number || !id.TryGetInt64(out var requestId) ||
                requestId < 0 || result.ValueKind == JsonValueKind.Undefined ||
                error.ValueKind == JsonValueKind.Undefined)
            {
                return Failure(StratumSubscribeResponseError.InvalidShape);
            }
            if (requestId != expectedRequestId)
            {
                return Failure(StratumSubscribeResponseError.UnexpectedId);
            }
            if (error.ValueKind != JsonValueKind.Null)
            {
                if (result.ValueKind != JsonValueKind.Null || error.ValueKind != JsonValueKind.Array ||
                    error.GetArrayLength() != 3 || error[0].ValueKind != JsonValueKind.Number ||
                    !error[0].TryGetInt32(out var code) ||
                    !StratumJsonNotificationEnvelope.TryGetString(error[1], out _))
                {
                    return Failure(StratumSubscribeResponseError.InvalidShape);
                }

                return new StratumSubscribeResponseParseResult(null, StratumSubscribeResponseError.PoolError, code);
            }

            return ParseResult(result, requestId, limits);
        }
        catch (JsonException)
        {
            return Failure(StratumSubscribeResponseError.InvalidJson);
        }
    }

    private static StratumSubscribeResponseParseResult ParseResult(
        JsonElement result,
        long requestId,
        StratumSubscribeResponseLimits limits)
    {
        if (result.ValueKind != JsonValueKind.Array || result.GetArrayLength() != 3 ||
            result[0].ValueKind != JsonValueKind.Array)
        {
            return Failure(StratumSubscribeResponseError.InvalidShape);
        }
        if (result[0].GetArrayLength() > limits.MaxSubscriptions)
        {
            return Failure(StratumSubscribeResponseError.TooManySubscriptions);
        }

        var subscriptions = new List<StratumSubscription>();
        foreach (var entry in result[0].EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Array || entry.GetArrayLength() != 2 ||
                !StratumJsonNotificationEnvelope.TryGetString(entry[0], out var method) ||
                !StratumJsonNotificationEnvelope.TryGetString(entry[1], out var subscriptionId) ||
                method.Length == 0 || subscriptionId.Length == 0)
            {
                return Failure(StratumSubscribeResponseError.InvalidShape);
            }
            if (method.Length > limits.MaxSubscriptionTextCharacters ||
                subscriptionId.Length > limits.MaxSubscriptionTextCharacters)
            {
                return Failure(StratumSubscribeResponseError.SubscriptionTextTooLong);
            }
            subscriptions.Add(new StratumSubscription(method, subscriptionId));
        }

        if (!StratumJsonNotificationEnvelope.TryGetString(result[1], out var extranonce1) ||
            !StratumJsonNotificationEnvelope.IsHex(extranonce1))
        {
            return Failure(StratumSubscribeResponseError.InvalidHex);
        }
        if (extranonce1.Length / 2 > limits.MaxExtranonce1Bytes)
        {
            return Failure(StratumSubscribeResponseError.Extranonce1TooLarge);
        }
        if (result[2].ValueKind != JsonValueKind.Number || !result[2].TryGetInt32(out var extranonce2Size))
        {
            return Failure(StratumSubscribeResponseError.InvalidShape);
        }
        if (extranonce2Size < 0 || extranonce2Size > limits.MaxExtranonce2Size)
        {
            return Failure(StratumSubscribeResponseError.Extranonce2SizeOutOfRange);
        }

        return new StratumSubscribeResponseParseResult(
            new StratumSubscribeResponse(requestId, subscriptions.AsReadOnly(), new(extranonce1, extranonce2Size)),
            StratumSubscribeResponseError.None);
    }

    private static bool AreValid(StratumSubscribeResponseLimits limits) =>
        limits.MaxMessageBytes is > 0 and <= StratumNotifyLimits.AbsoluteMaxMessageBytes &&
        limits.MaxJsonDepth is > 0 and <= 64 &&
        limits.MaxSubscriptions is >= 0 and <= 4096 &&
        limits.MaxSubscriptionTextCharacters is > 0 and <= 4096 &&
        limits.MaxExtranonce1Bytes is >= 0 and <= 4096 &&
        limits.MaxExtranonce2Size is >= 0 and <= 4096;

    private static StratumSubscribeResponseParseResult Failure(StratumSubscribeResponseError error) =>
        new(null, error);
}
