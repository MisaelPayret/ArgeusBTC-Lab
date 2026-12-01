using System.Text;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumSetVersionMaskParserTests
{
    private const string ValidMessage =
        """{"id":null,"method":"mining.set_version_mask","params":["1fffe000"]}""";

    [Theory]
    [InlineData("1fffe000", 0x1fffe000u)]
    [InlineData("00003000", 0x00003000u)]
    [InlineData("ABCDEF01", 0xabcdef01u)]
    public void Parse_returns_the_32_bit_mask(string mask, uint expected)
    {
        var json = $$"""{"id":null,"method":"mining.set_version_mask","params":["{{mask}}"]}""";

        var result = StratumSetVersionMaskParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.True(result.HasValue);
        Assert.Equal(expected, result.Value!.Mask);
    }

    [Theory]
    [InlineData("""{"id":null,"method":"mining.notify","params":["1fffe000"]}""",
        StratumSetVersionMaskParseError.UnsupportedMethod)]
    [InlineData("""{"id":null,"method":"mining.set_version_mask","params":[]}""",
        StratumSetVersionMaskParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"mining.set_version_mask","params":["1fffe000",1]}""",
        StratumSetVersionMaskParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"mining.set_version_mask","params":[1]}""",
        StratumSetVersionMaskParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"mining.set_version_mask","params":["1fffe000"],"extra":1}""",
        StratumSetVersionMaskParseError.UnexpectedProperty)]
    [InlineData("""{"id":null,"method":"mining.set_version_mask","method":"mining.set_version_mask","params":["1fffe000"]}""",
        StratumSetVersionMaskParseError.DuplicateProperty)]
    public void Parse_rejects_unsupported_or_malformed_messages(string json, StratumSetVersionMaskParseError expected)
    {
        var result = StratumSetVersionMaskParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(expected, result.Error);
        Assert.False(result.HasValue);
    }

    [Theory]
    [InlineData("1234567")]
    [InlineData("123456789")]
    [InlineData("1234567g")]
    public void Parse_rejects_values_that_are_not_8_digit_hex_masks(string mask)
    {
        var json = $$"""{"id":null,"method":"mining.set_version_mask","params":["{{mask}}"]}""";

        var result = StratumSetVersionMaskParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(StratumSetVersionMaskParseError.InvalidMask, result.Error);
    }

    [Fact]
    public void Parse_enforces_message_and_json_depth_limits()
    {
        var message = Encoding.UTF8.GetBytes(ValidMessage);

        Assert.Equal(StratumSetVersionMaskParseError.MessageTooLarge,
            StratumSetVersionMaskParser.Parse(
                message,
                new StratumSetVersionMaskLimits(MaxMessageBytes: message.Length - 1)).Error);
        Assert.Equal(StratumSetVersionMaskParseError.InvalidLimits,
            StratumSetVersionMaskParser.Parse(
                message,
                new StratumSetVersionMaskLimits(MaxJsonDepth: 0)).Error);
    }

    [Fact]
    public void Parse_reports_invalid_string_encoding_as_invalid_json()
    {
        var message = Encoding.UTF8.GetBytes(ValidMessage);
        message[Array.LastIndexOf(message, (byte)'0')] = 0xff;

        var result = StratumSetVersionMaskParser.Parse(message);

        Assert.Equal(StratumSetVersionMaskParseError.InvalidJson, result.Error);
    }
}
