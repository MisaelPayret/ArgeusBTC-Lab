using System.Text.Json;

namespace ArgeusBTC.Core.Pool;

public sealed record StratumConfigureResponseLimits(
    int MaxMessageBytes = StratumNotifyLimits.DefaultMaxMessageBytes,
    int MaxJsonDepth = 16);

public enum StratumVersionRollingStatus
{
    Enabled,
    Rejected,
    ExtensionError,
}

public sealed record StratumVersionRollingConfiguration(
    long RequestId,
    StratumVersionRollingStatus Status,
    uint? Mask);

public enum StratumConfigureResponseParseError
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
    InvalidMask,
}

public sealed record StratumConfigureResponseParseResult(
    StratumVersionRollingConfiguration? Value,
    StratumConfigureResponseParseError Error,
    int? PoolErrorCode = null)
{
    public bool HasValue => Value is not null && Error == StratumConfigureResponseParseError.None;
}

public static class StratumConfigureResponseParser
{
    private const int AbsoluteMaxJsonDepth = 64;

    /// <summary>
    /// Parses the version-rolling result for a matched mining.configure request.
    /// Other extension results are validated for duplicate names but not retained.
    /// </summary>
    public static StratumConfigureResponseParseResult Parse(
        ReadOnlyMemory<byte> utf8Json,
        long expectedRequestId,
        StratumConfigureResponseLimits? limits = null)
    {
        limits ??= new StratumConfigureResponseLimits();
        if (limits.MaxMessageBytes is <= 0 or > StratumNotifyLimits.AbsoluteMaxMessageBytes ||
            limits.MaxJsonDepth is <= 0 or > AbsoluteMaxJsonDepth)
        {
            return Failure(StratumConfigureResponseParseError.InvalidLimits);
        }
        if (expectedRequestId < 0)
        {
            return Failure(StratumConfigureResponseParseError.InvalidRequestId);
        }
        if (utf8Json.Length > limits.MaxMessageBytes)
        {
            return Failure(StratumConfigureResponseParseError.MessageTooLarge);
        }

        try
        {
            using var document = JsonDocument.Parse(
                utf8Json,
                new JsonDocumentOptions { MaxDepth = limits.MaxJsonDepth });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Failure(StratumConfigureResponseParseError.InvalidShape);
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
                    return Failure(StratumConfigureResponseParseError.DuplicateProperty);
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
                        return Failure(StratumConfigureResponseParseError.UnexpectedProperty);
                }
            }

            if (id.ValueKind != JsonValueKind.Number || !id.TryGetInt64(out var requestId) ||
                requestId < 0 || result.ValueKind == JsonValueKind.Undefined ||
                error.ValueKind == JsonValueKind.Undefined)
            {
                return Failure(StratumConfigureResponseParseError.InvalidShape);
            }
            if (requestId != expectedRequestId)
            {
                return Failure(StratumConfigureResponseParseError.UnexpectedId);
            }
            if (error.ValueKind != JsonValueKind.Null)
            {
                if (result.ValueKind != JsonValueKind.Null || error.ValueKind != JsonValueKind.Array ||
                    error.GetArrayLength() != 3 || error[0].ValueKind != JsonValueKind.Number ||
                    !error[0].TryGetInt32(out var code) ||
                    !StratumJsonNotificationEnvelope.TryGetString(error[1], out _))
                {
                    return Failure(StratumConfigureResponseParseError.InvalidShape);
                }

                return new StratumConfigureResponseParseResult(
                    null,
                    StratumConfigureResponseParseError.PoolError,
                    code);
            }

            return ParseResult(result, requestId);
        }
        catch (JsonException)
        {
            return Failure(StratumConfigureResponseParseError.InvalidJson);
        }
    }

    private static StratumConfigureResponseParseResult ParseResult(JsonElement result, long requestId)
    {
        if (result.ValueKind != JsonValueKind.Object)
        {
            return Failure(StratumConfigureResponseParseError.InvalidShape);
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        var hasVersionRolling = false;
        var versionRolling = default(JsonElement);
        var hasMask = false;
        var maskElement = default(JsonElement);
        foreach (var property in result.EnumerateObject())
        {
            var name = StratumJsonNotificationEnvelope.ReadPropertyName(property);
            if (!names.Add(name))
            {
                return Failure(StratumConfigureResponseParseError.DuplicateProperty);
            }

            switch (name)
            {
                case "version-rolling":
                    hasVersionRolling = true;
                    versionRolling = property.Value;
                    break;
                case "version-rolling.mask":
                    hasMask = true;
                    maskElement = property.Value;
                    break;
            }
        }

        if (!hasVersionRolling)
        {
            return Failure(StratumConfigureResponseParseError.InvalidShape);
        }

        uint? mask = null;
        if (hasMask)
        {
            if (maskElement.ValueKind != JsonValueKind.String ||
                !StratumJsonNotificationEnvelope.TryParseUInt32(maskElement, out var parsedMask))
            {
                return Failure(StratumConfigureResponseParseError.InvalidMask);
            }
            mask = parsedMask;
        }

        var status = versionRolling.ValueKind switch
        {
            JsonValueKind.True => StratumVersionRollingStatus.Enabled,
            JsonValueKind.False => StratumVersionRollingStatus.Rejected,
            JsonValueKind.String => StratumVersionRollingStatus.ExtensionError,
            _ => (StratumVersionRollingStatus?)null,
        };
        if (status is null || (status == StratumVersionRollingStatus.Enabled && mask is null))
        {
            return Failure(StratumConfigureResponseParseError.InvalidShape);
        }
        if (versionRolling.ValueKind == JsonValueKind.String)
        {
            StratumJsonNotificationEnvelope.TryGetString(versionRolling, out _);
        }

        return new StratumConfigureResponseParseResult(
            new StratumVersionRollingConfiguration(
                requestId,
                status.Value,
                status == StratumVersionRollingStatus.Enabled ? mask : null),
            StratumConfigureResponseParseError.None);
    }

    private static StratumConfigureResponseParseResult Failure(
        StratumConfigureResponseParseError error) =>
        new(null, error);
}
