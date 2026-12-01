using System.Text;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumSetExtranonceParserTests
{
    private const string ValidMessage =
        """{"id":null,"method":"mining.set_extranonce","params":["aabbcc",4]}""";

    [Fact]
    public void Parse_returns_extranonce_fields_without_reordering_hex()
    {
        var result = StratumSetExtranonceParser.Parse(Encoding.UTF8.GetBytes(ValidMessage));

        Assert.True(result.HasValue);
        Assert.Equal("aabbcc", result.Value!.Extranonce1Hex);
        Assert.Equal(4, result.Value.Extranonce2Size);
    }

    [Theory]
    [InlineData("""{"id":null,"method":"mining.notify","params":[]}""",
        StratumSetExtranonceParseError.UnsupportedMethod)]
    [InlineData("""{"id":null,"method":"mining.set_extranonce","params":["aabbcc"]}""",
        StratumSetExtranonceParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"mining.set_extranonce","params":["aabbcc","4"]}""",
        StratumSetExtranonceParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"mining.set_extranonce","method":"mining.set_extranonce","params":["aabbcc",4]}""",
        StratumSetExtranonceParseError.DuplicateProperty)]
    public void Parse_rejects_unsupported_or_malformed_messages(
        string json,
        StratumSetExtranonceParseError expectedError)
    {
        var result = StratumSetExtranonceParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(expectedError, result.Error);
    }

    [Fact]
    public void Parse_rejects_invalid_hex_and_enforces_extranonce_limits()
    {
        var invalidHex = StratumSetExtranonceParser.Parse(
            Encoding.UTF8.GetBytes(ValidMessage.Replace("aabbcc", "abc", StringComparison.Ordinal)));
        Assert.Equal(StratumSetExtranonceParseError.InvalidHex, invalidHex.Error);

        var extranonce1TooLarge = StratumSetExtranonceParser.Parse(
            Encoding.UTF8.GetBytes(ValidMessage),
            new StratumSetExtranonceLimits(MaxExtranonce1Bytes: 2));
        Assert.Equal(StratumSetExtranonceParseError.Extranonce1TooLarge, extranonce1TooLarge.Error);

        var extranonce2TooLarge = StratumSetExtranonceParser.Parse(
            Encoding.UTF8.GetBytes(ValidMessage),
            new StratumSetExtranonceLimits(MaxExtranonce2Size: 3));
        Assert.Equal(StratumSetExtranonceParseError.Extranonce2SizeOutOfRange, extranonce2TooLarge.Error);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(257)]
    public void Parse_rejects_out_of_range_extranonce2_size(int size)
    {
        var json = $$"""{"id":null,"method":"mining.set_extranonce","params":["aabbcc",{{size}}]}""";

        var result = StratumSetExtranonceParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(StratumSetExtranonceParseError.Extranonce2SizeOutOfRange, result.Error);
    }

    [Fact]
    public void Parse_rejects_oversized_json_before_parsing()
    {
        var result = StratumSetExtranonceParser.Parse(
            new byte[128],
            new StratumSetExtranonceLimits(MaxMessageBytes: 64));

        Assert.Equal(StratumSetExtranonceParseError.MessageTooLarge, result.Error);
    }

    [Fact]
    public void Parse_rejects_invalid_policy()
    {
        var result = StratumSetExtranonceParser.Parse(
            Encoding.UTF8.GetBytes(ValidMessage),
            new StratumSetExtranonceLimits(MaxJsonDepth: 0));

        Assert.Equal(StratumSetExtranonceParseError.InvalidLimits, result.Error);
    }
}
