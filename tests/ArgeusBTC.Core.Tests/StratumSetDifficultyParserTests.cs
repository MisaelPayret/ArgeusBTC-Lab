using System.Text;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumSetDifficultyParserTests
{
    [Theory]
    [InlineData("0.00000001")]
    [InlineData("1e-8")]
    [InlineData("1.25E+12")]
    public void Parse_preserves_a_positive_json_number_without_rounding(string difficulty)
    {
        var json = $$"""{"id":null,"method":"mining.set_difficulty","params":[{{difficulty}}]}""";

        var result = StratumSetDifficultyParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.True(result.HasValue);
        Assert.Equal(difficulty, result.Value!.DifficultyJsonNumber);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-0")]
    [InlineData("0.0")]
    [InlineData("0e12")]
    [InlineData("0.0E-9")]
    [InlineData("-1")]
    public void Parse_rejects_nonpositive_difficulty(string difficulty)
    {
        var json = $$"""{"id":null,"method":"mining.set_difficulty","params":[{{difficulty}}]}""";

        var result = StratumSetDifficultyParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(StratumSetDifficultyParseError.InvalidDifficulty, result.Error);
    }

    [Fact]
    public void Parse_rejects_non_numeric_difficulty_as_invalid_parameters()
    {
        var json = """{"id":null,"method":"mining.set_difficulty","params":["1"]}""";

        var result = StratumSetDifficultyParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(StratumSetDifficultyParseError.InvalidParameters, result.Error);
    }

    [Fact]
    public void Parse_rejects_a_difficulty_token_over_its_character_limit()
    {
        var json = $$"""{"id":null,"method":"mining.set_difficulty","params":[1.{{new string('1', 65)}}]}""";
        var result = StratumSetDifficultyParser.Parse(
            Encoding.UTF8.GetBytes(json),
            new StratumSetDifficultyLimits(MaxDifficultyNumberCharacters: 8));

        Assert.Equal(StratumSetDifficultyParseError.DifficultyTooLong, result.Error);
    }

    [Fact]
    public void Parse_uses_the_shared_strict_envelope()
    {
        var json = """{"id":null,"method":"mining.set_difficulty","params":[1],"extra":true}""";

        var result = StratumSetDifficultyParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(StratumSetDifficultyParseError.UnexpectedProperty, result.Error);
    }
}
