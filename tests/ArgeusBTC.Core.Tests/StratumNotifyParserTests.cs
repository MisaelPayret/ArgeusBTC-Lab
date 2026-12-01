using System.Text;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumNotifyParserTests
{
    private const string ValidNotification =
        """{"id":null,"method":"mining.notify","params":["job-1","000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f","0102","ff",["202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f"],"20000000","1d00ffff","65000000",true]}""";

    [Fact]
    public void Parse_returns_typed_notification_without_reordering_hex_fields()
    {
        var result = StratumNotifyParser.Parse(Encoding.UTF8.GetBytes(ValidNotification));

        Assert.True(result.HasValue);
        Assert.Equal("job-1", result.Value!.JobId);
        Assert.Equal("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f",
            result.Value.PreviousBlockHashHex);
        Assert.Equal("0102", result.Value.CoinbasePrefixHex);
        Assert.Equal("ff", result.Value.CoinbaseSuffixHex);
        Assert.Equal("202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f",
            Assert.Single(result.Value.MerkleBranchHex));
        Assert.Equal(0x20000000u, result.Value.Version);
        Assert.Equal(0x1d00ffffu, result.Value.CompactBits);
        Assert.Equal(0x65000000u, result.Value.Timestamp);
        Assert.True(result.Value.CleanJobs);
    }

    [Fact]
    public void Parse_rejects_oversized_input_before_json_parsing()
    {
        var bytes = new byte[128];
        var result = StratumNotifyParser.Parse(bytes, new StratumNotifyLimits(MaxMessageBytes: 64));

        Assert.Equal(StratumNotifyParseError.MessageTooLarge, result.Error);
    }

    [Theory]
    [InlineData("""{"id":null,"method":"mining.notify","method":"mining.notify","params":[]}""",
        StratumNotifyParseError.DuplicateProperty)]
    [InlineData("""{"id":null,"method":"mining.submit","params":[]}""",
        StratumNotifyParseError.UnsupportedMethod)]
    [InlineData("""{"id":null,"method":"mining.notify","params":[]}""",
        StratumNotifyParseError.InvalidParameters)]
    public void Parse_rejects_duplicate_unsupported_or_malformed_messages(
        string json,
        StratumNotifyParseError expectedError)
    {
        var result = StratumNotifyParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(expectedError, result.Error);
    }

    [Fact]
    public void Parse_enforces_job_id_byte_limit()
    {
        var limits = new StratumNotifyLimits(MaxJobIdBytes: 2);
        var result = StratumNotifyParser.Parse(Encoding.UTF8.GetBytes(ValidNotification), limits);

        Assert.Equal(StratumNotifyParseError.JobIdTooLarge, result.Error);
    }

    [Fact]
    public void Parse_enforces_merkle_branch_limit_before_building_result()
    {
        var limits = new StratumNotifyLimits(MaxMerkleBranches: 0);
        var result = StratumNotifyParser.Parse(Encoding.UTF8.GetBytes(ValidNotification), limits);

        Assert.Equal(StratumNotifyParseError.TooManyMerkleBranches, result.Error);
    }

    [Fact]
    public void Parse_rejects_invalid_hex_and_aggregate_coinbase_size()
    {
        var invalidHex = ValidNotification.Replace("\"0102\"", "\"0z\"", StringComparison.Ordinal);
        var invalidHexResult = StratumNotifyParser.Parse(Encoding.UTF8.GetBytes(invalidHex));
        Assert.Equal(StratumNotifyParseError.InvalidHex, invalidHexResult.Error);

        var limits = new StratumNotifyLimits(MaxCoinbaseBytes: 2);
        var oversizedResult = StratumNotifyParser.Parse(Encoding.UTF8.GetBytes(ValidNotification), limits);
        Assert.Equal(StratumNotifyParseError.CoinbaseTooLarge, oversizedResult.Error);
    }

    [Fact]
    public void Parse_rejects_invalid_json_and_invalid_limits()
    {
        var invalidJson = StratumNotifyParser.Parse(Encoding.UTF8.GetBytes("{"));
        Assert.Equal(StratumNotifyParseError.InvalidJson, invalidJson.Error);

        var invalidLimits = StratumNotifyParser.Parse(
            Encoding.UTF8.GetBytes(ValidNotification),
            new StratumNotifyLimits(MaxJsonDepth: 0));
        Assert.Equal(StratumNotifyParseError.InvalidLimits, invalidLimits.Error);
    }
}
