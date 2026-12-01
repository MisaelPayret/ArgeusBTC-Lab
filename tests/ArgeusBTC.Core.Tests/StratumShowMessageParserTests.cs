using System.Text;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumShowMessageParserTests
{
    [Theory]
    [InlineData("Pool maintenance in five minutes")]
    [InlineData("")]
    [InlineData("señal ✅")]
    public void Preserves_bounded_message_text_without_interpreting_it(string message)
    {
        var json = $$"""{"id":null,"method":"client.show_message","params":[{{System.Text.Json.JsonSerializer.Serialize(message)}}]}""";

        var result = StratumShowMessageParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.True(result.HasValue);
        Assert.Equal(message, result.Value!.Message);
    }

    [Theory]
    [InlineData("""{"id":null,"method":"mining.notify","params":["hello"]}""", StratumShowMessageParseError.UnsupportedMethod)]
    [InlineData("""{"id":null,"method":"client.show_message","params":[]}""", StratumShowMessageParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"client.show_message","params":["hello",1]}""", StratumShowMessageParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"client.show_message","params":[1]}""", StratumShowMessageParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"client.show_message","params":["hello"],"extra":1}""", StratumShowMessageParseError.UnexpectedProperty)]
    [InlineData("""{"id":null,"method":"client.show_message","method":"client.show_message","params":["hello"]}""", StratumShowMessageParseError.DuplicateProperty)]
    public void Rejects_unsupported_or_malformed_notifications(string json, StratumShowMessageParseError expected)
    {
        var result = StratumShowMessageParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(expected, result.Error);
        Assert.False(result.HasValue);
    }

    [Fact]
    public void Enforces_message_character_and_byte_limits()
    {
        var message = Encoding.UTF8.GetBytes("""{"id":null,"method":"client.show_message","params":["12345"]}""");

        Assert.Equal(StratumShowMessageParseError.TextTooLong,
            StratumShowMessageParser.Parse(message, new(MaxMessageCharacters: 4)).Error);
        Assert.Equal(StratumShowMessageParseError.MessageTooLarge,
            StratumShowMessageParser.Parse(message, new(MaxMessageBytes: message.Length - 1)).Error);
        Assert.Equal(StratumShowMessageParseError.InvalidLimits,
            StratumShowMessageParser.Parse(message, new(MaxJsonDepth: 0)).Error);
    }

    [Fact]
    public void Treats_invalid_utf8_and_invalid_unicode_escape_as_invalid_json()
    {
        var invalidUtf8 = Encoding.UTF8.GetBytes("""{"id":null,"method":"client.show_message","params":["a"]}""");
        invalidUtf8[^4] = 0xff;
        var invalidEscape = Encoding.UTF8.GetBytes("""{"id":null,"method":"client.show_message","params":["\ud800"]}""");

        Assert.Equal(StratumShowMessageParseError.InvalidJson, StratumShowMessageParser.Parse(invalidUtf8).Error);
        Assert.Equal(StratumShowMessageParseError.InvalidJson, StratumShowMessageParser.Parse(invalidEscape).Error);
    }
}
