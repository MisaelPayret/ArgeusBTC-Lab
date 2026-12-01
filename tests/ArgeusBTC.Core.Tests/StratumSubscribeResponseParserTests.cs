using System.Text;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumSubscribeResponseParserTests
{
    private const string ValidResponse =
        """{"id":7,"result":[[["mining.set_difficulty","abc"],["mining.notify","def"]],"aAbBccDd",4],"error":null}""";

    [Fact]
    public void Reads_subscriptions_and_exact_extranonce_from_matched_response()
    {
        var result = StratumSubscribeResponseParser.Parse(Encoding.UTF8.GetBytes(ValidResponse), 7);

        Assert.True(result.HasValue);
        Assert.Equal(7, result.Value!.RequestId);
        Assert.Equal(
            new[] { new StratumSubscription("mining.set_difficulty", "abc"), new StratumSubscription("mining.notify", "def") },
            result.Value.Subscriptions);
        Assert.Equal(new StratumExtranonceUpdate("aAbBccDd", 4), result.Value.Extranonce);
    }

    [Theory]
    [InlineData("""{"id":8,"result":[[],"ab",4],"error":null}""", StratumSubscribeResponseError.UnexpectedId)]
    [InlineData("""{"id":null,"result":[[],"ab",4],"error":null}""", StratumSubscribeResponseError.InvalidShape)]
    [InlineData("""{"id":"7","result":[[],"ab",4],"error":null}""", StratumSubscribeResponseError.InvalidShape)]
    [InlineData("""{"id":7,"id":7,"result":[[],"ab",4],"error":null}""", StratumSubscribeResponseError.DuplicateProperty)]
    [InlineData("""{"id":7,"result":[[],"ab",4],"error":null,"extra":1}""", StratumSubscribeResponseError.UnexpectedProperty)]
    [InlineData("""{"id":7,"result":[[],"ab",4]}""", StratumSubscribeResponseError.InvalidShape)]
    [InlineData("""{"id":7,"result":null,"error":null}""", StratumSubscribeResponseError.InvalidShape)]
    [InlineData("""{"id":7,"result":[[],"ab",4],"error":[20,"error",null]}""", StratumSubscribeResponseError.InvalidShape)]
    [InlineData("""{"id":7,"result":null,"error":"bad"}""", StratumSubscribeResponseError.InvalidShape)]
    [InlineData("""{"id":7,"result":null,"error":[20,"error"]}""", StratumSubscribeResponseError.InvalidShape)]
    [InlineData("""{"id":7,"result":[[],"xyz",4],"error":null}""", StratumSubscribeResponseError.InvalidHex)]
    [InlineData("""{"id":7,"result":[[],"ab",-1],"error":null}""", StratumSubscribeResponseError.Extranonce2SizeOutOfRange)]
    [InlineData("""{"id":7,"result":[[],"ab",1.5],"error":null}""", StratumSubscribeResponseError.InvalidShape)]
    [InlineData("""{"id":7,"result":[[["mining.notify"]],"ab",4],"error":null}""", StratumSubscribeResponseError.InvalidShape)]
    [InlineData("""{"id":7,"result":[[["","abc"]],"ab",4],"error":null}""", StratumSubscribeResponseError.InvalidShape)]
    [InlineData("""{"id":7,"result":[[["mining.notify",""]],"ab",4],"error":null}""", StratumSubscribeResponseError.InvalidShape)]
    public void Rejects_unmatched_malformed_or_ambiguous_responses(string json, StratumSubscribeResponseError expected)
    {
        var result = StratumSubscribeResponseParser.Parse(Encoding.UTF8.GetBytes(json), 7);

        Assert.False(result.HasValue);
        Assert.Null(result.Value);
        Assert.Equal(expected, result.Error);
    }

    [Fact]
    public void Reports_a_pool_error_without_calling_it_success()
    {
        var result = StratumSubscribeResponseParser.Parse(
            Encoding.UTF8.GetBytes("""{"id":7,"result":null,"error":[20,"rejected",null]}"""), 7);

        Assert.False(result.HasValue);
        Assert.Null(result.Value);
        Assert.Equal(StratumSubscribeResponseError.PoolError, result.Error);
        Assert.Equal(20, result.PoolErrorCode);
    }

    [Fact]
    public void Enforces_message_subscription_string_and_extranonce_limits()
    {
        var bytes = Encoding.UTF8.GetBytes(ValidResponse);
        Assert.Equal(StratumSubscribeResponseError.MessageTooLarge,
            StratumSubscribeResponseParser.Parse(bytes, 7, new(MaxMessageBytes: bytes.Length - 1)).Error);
        Assert.Equal(StratumSubscribeResponseError.TooManySubscriptions,
            StratumSubscribeResponseParser.Parse(bytes, 7, new(MaxSubscriptions: 1)).Error);
        Assert.Equal(StratumSubscribeResponseError.SubscriptionTextTooLong,
            StratumSubscribeResponseParser.Parse(bytes, 7, new(MaxSubscriptionTextCharacters: 5)).Error);
        Assert.Equal(StratumSubscribeResponseError.Extranonce1TooLarge,
            StratumSubscribeResponseParser.Parse(bytes, 7, new(MaxExtranonce1Bytes: 3)).Error);
        Assert.Equal(StratumSubscribeResponseError.Extranonce2SizeOutOfRange,
            StratumSubscribeResponseParser.Parse(bytes, 7, new(MaxExtranonce2Size: 3)).Error);
    }

    [Fact]
    public void Rejects_invalid_limits_and_request_identifiers()
    {
        var bytes = Encoding.UTF8.GetBytes(ValidResponse);
        Assert.Equal(StratumSubscribeResponseError.InvalidLimits,
            StratumSubscribeResponseParser.Parse(bytes, 7, new(MaxJsonDepth: 0)).Error);
        Assert.Equal(StratumSubscribeResponseError.InvalidRequestId,
            StratumSubscribeResponseParser.Parse(bytes, -1).Error);
    }

    [Theory]
    [InlineData("""{"id":7,"result":[[["mining.notify","\ud800"]],"ab",4],"error":null}""")]
    [InlineData("""{"id":7,"result":null,"error":[20,"\ud800",null]}""")]
    [InlineData("""{"id":7,"result":[[],"ab",4],"error":null,"\ud800":1}""")]
    public void Invalid_unicode_in_protocol_strings_is_invalid_json(string json)
    {
        var result = StratumSubscribeResponseParser.Parse(Encoding.UTF8.GetBytes(json), 7);

        Assert.Equal(StratumSubscribeResponseError.InvalidJson, result.Error);
    }
}
