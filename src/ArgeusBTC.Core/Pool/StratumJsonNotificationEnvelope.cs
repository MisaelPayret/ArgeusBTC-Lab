using System.Text.Json;

namespace ArgeusBTC.Core.Pool;

internal enum StratumNotificationEnvelopeError
{
    None,
    MessageTooLarge,
    InvalidJson,
    InvalidShape,
    DuplicateProperty,
    UnexpectedProperty,
    UnsupportedMethod,
}

internal static class StratumJsonNotificationEnvelope
{
    internal static StratumNotificationEnvelopeError TryOpen(
        ReadOnlyMemory<byte> utf8Json,
        int maxMessageBytes,
        int maxJsonDepth,
        string expectedMethod,
        out JsonDocument? document,
        out JsonElement parameters)
    {
        document = null;
        parameters = default;
        if (utf8Json.Length > maxMessageBytes)
        {
            return StratumNotificationEnvelopeError.MessageTooLarge;
        }

        JsonDocument parsedDocument;
        try
        {
            parsedDocument = JsonDocument.Parse(
                utf8Json,
                new JsonDocumentOptions { MaxDepth = maxJsonDepth });
        }
        catch (JsonException)
        {
            return StratumNotificationEnvelopeError.InvalidJson;
        }

        try
        {
            var root = parsedDocument.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return DisposeAndReturn(parsedDocument, StratumNotificationEnvelopeError.InvalidShape);
            }

            var seenProperties = new HashSet<string>(StringComparer.Ordinal);
            var hasId = false;
            var hasMethod = false;
            var hasParams = false;
            var id = default(JsonElement);
            var method = default(JsonElement);
            var parsedParameters = default(JsonElement);

            foreach (var property in root.EnumerateObject())
            {
                var name = ReadPropertyName(property);
                if (!seenProperties.Add(name))
                {
                    return DisposeAndReturn(parsedDocument, StratumNotificationEnvelopeError.DuplicateProperty);
                }

                switch (name)
                {
                    case "id":
                        hasId = true;
                        id = property.Value;
                        break;
                    case "method":
                        hasMethod = true;
                        method = property.Value;
                        break;
                    case "params":
                        hasParams = true;
                        parsedParameters = property.Value;
                        break;
                    default:
                        return DisposeAndReturn(parsedDocument, StratumNotificationEnvelopeError.UnexpectedProperty);
                }
            }

            if (!hasId || !hasMethod || !hasParams ||
                id.ValueKind != JsonValueKind.Null ||
                method.ValueKind != JsonValueKind.String ||
                parsedParameters.ValueKind != JsonValueKind.Array)
            {
                return DisposeAndReturn(parsedDocument, StratumNotificationEnvelopeError.InvalidShape);
            }
            if (!TryGetString(method, out var methodName) ||
                !string.Equals(methodName, expectedMethod, StringComparison.Ordinal))
            {
                return DisposeAndReturn(parsedDocument, StratumNotificationEnvelopeError.UnsupportedMethod);
            }

            document = parsedDocument;
            parameters = parsedParameters;
            return StratumNotificationEnvelopeError.None;
        }
        catch (JsonException)
        {
            parsedDocument.Dispose();
            return StratumNotificationEnvelopeError.InvalidJson;
        }
    }

    internal static bool TryGetString(JsonElement element, out string value)
    {
        value = string.Empty;
        if (element.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        try
        {
            value = element.GetString() ?? string.Empty;
        }
        catch (InvalidOperationException exception)
        {
            throw new JsonException("Invalid JSON string encoding.", exception);
        }
        return true;
    }

    internal static bool IsHex(string value, int expectedLength = -1)
    {
        if ((expectedLength >= 0 && value.Length != expectedLength) || value.Length % 2 != 0)
        {
            return false;
        }

        foreach (var character in value)
        {
            if (!IsHexDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool IsHexDigit(char value) =>
        value is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';

    internal static bool TryParseUInt32(JsonElement element, out uint value)
    {
        value = 0;
        if (!TryGetString(element, out var text) || text.Length != 8)
        {
            return false;
        }

        foreach (var character in text)
        {
            if (!IsHexDigit(character))
            {
                return false;
            }

            value = (value << 4) | (uint)(character switch
            {
                >= '0' and <= '9' => character - '0',
                >= 'a' and <= 'f' => character - 'a' + 10,
                _ => character - 'A' + 10,
            });
        }

        return true;
    }

    internal static string ReadPropertyName(JsonProperty property)
    {
        try
        {
            return property.Name;
        }
        catch (InvalidOperationException exception)
        {
            throw new JsonException("Invalid JSON property name encoding.", exception);
        }
    }

    private static StratumNotificationEnvelopeError DisposeAndReturn(
        JsonDocument document,
        StratumNotificationEnvelopeError error)
    {
        document.Dispose();
        return error;
    }
}
