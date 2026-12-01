using System.Text;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumBooleanResponseParserTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Parses_matched_boolean_result_without_promoting_false_to_error(bool resultValue)
    {
        var json = $$"""{"id":42,"result":{{resultValue.ToString().ToLowerInvariant()}},"error":null}""";

        var result = StratumBooleanResponseParser.Parse(Encoding.UTF8.GetBytes(json), 42);

        Assert.True(result.HasValue);
        Assert.Equal(42, result.Value!.RequestId);
        Assert.Equal(resultValue, result.Value.Result);
        Assert.Equal(StratumBooleanResponseError.None, result.Error);
    }

    [Fact]
    public void Reports_a_pool_error_with_its_code_but_without_retaining_remote_text()
    {
        var result = StratumBooleanResponseParser.Parse(
            Encoding.UTF8.GetBytes("""{"id":42,"result":null,"error":[24,"sensitive remote text",null]}"""), 42);

        Assert.False(result.HasValue);
        Assert.Null(result.Value);
        Assert.Equal(StratumBooleanResponseError.PoolError, result.Error);
        Assert.Equal(24, result.PoolErrorCode);
        Assert.DoesNotContain("sensitive remote text", result.ToString());
    }

    [Theory]
    [InlineData("""{"id":41,"result":true,"error":null}""", StratumBooleanResponseError.UnexpectedId)]
    [InlineData("""{"id":null,"result":true,"error":null}""", StratumBooleanResponseError.InvalidShape)]
    [InlineData("""{"id":42,"result":"true","error":null}""", StratumBooleanResponseError.InvalidShape)]
    [InlineData("""{"id":42,"result":true}""", StratumBooleanResponseError.InvalidShape)]
    [InlineData("""{"id":42,"result":true,"error":null,"extra":1}""", StratumBooleanResponseError.UnexpectedProperty)]
    [InlineData("""{"id":42,"id":42,"result":true,"error":null}""", StratumBooleanResponseError.DuplicateProperty)]
    [InlineData("""{"id":42,"result":null,"error":[24,"failed"]}""", StratumBooleanResponseError.InvalidShape)]
    [InlineData("""{"id":42,"result":true,"error":[24,"failed",null]}""", StratumBooleanResponseError.InvalidShape)]
    [InlineData("""{"id":42,"result":null,"error":[24,1,null]}""", StratumBooleanResponseError.InvalidShape)]
    [InlineData("""{"id":42,"result":false,"error":null}""", StratumBooleanResponseError.None)]
    public void Validates_response_envelope_and_keeps_false_as_a_valid_result(
        string json,
        StratumBooleanResponseError expected)
    {
        var result = StratumBooleanResponseParser.Parse(Encoding.UTF8.GetBytes(json), 42);

        Assert.Equal(expected, result.Error);
        Assert.Equal(expected == StratumBooleanResponseError.None, result.HasValue);
    }

    [Fact]
    public void Enforces_message_and_request_id_limits()
    {
        var bytes = Encoding.UTF8.GetBytes("""{"id":42,"result":true,"error":null}""");

        Assert.Equal(StratumBooleanResponseError.InvalidRequestId,
            StratumBooleanResponseParser.Parse(bytes, -1).Error);
        Assert.Equal(StratumBooleanResponseError.MessageTooLarge,
            StratumBooleanResponseParser.Parse(bytes, 42, new(MaxMessageBytes: bytes.Length - 1)).Error);
        Assert.Equal(StratumBooleanResponseError.InvalidLimits,
            StratumBooleanResponseParser.Parse(bytes, 42, new(MaxJsonDepth: 0)).Error);
    }

    [Theory]
    [InlineData("""{"id":42,"result":true,"error":null,"\ud800":1}""")]
    [InlineData("""{"id":42,"result":true,"error":"\ud800"}""")]
    public void Invalid_unicode_in_response_is_rejected_as_invalid_json(string json)
    {
        var result = StratumBooleanResponseParser.Parse(Encoding.UTF8.GetBytes(json), 42);

        Assert.Equal(StratumBooleanResponseError.InvalidJson, result.Error);
    }
}
