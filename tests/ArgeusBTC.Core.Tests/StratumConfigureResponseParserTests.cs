using System.Text;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumConfigureResponseParserTests
{
    [Fact]
    public void Parse_returns_enabled_version_rolling_and_mask()
    {
        var json = """
            {"id":7,"result":{"version-rolling":true,"version-rolling.mask":"18000000"},"error":null}
            """;

        var result = StratumConfigureResponseParser.Parse(Encoding.UTF8.GetBytes(json), 7);

        Assert.True(result.HasValue);
        Assert.Equal(StratumVersionRollingStatus.Enabled, result.Value!.Status);
        Assert.Equal(7, result.Value.RequestId);
        Assert.Equal(0x18000000u, result.Value.Mask);
    }

    [Fact]
    public void Parse_accepts_other_negotiated_extensions_without_retaining_them()
    {
        var json = """
            {"id":7,"result":{"version-rolling":true,"version-rolling.mask":"18000000","minimum-difficulty":true},"error":null}
            """;

        var result = StratumConfigureResponseParser.Parse(Encoding.UTF8.GetBytes(json), 7);

        Assert.True(result.HasValue);
        Assert.Equal(StratumVersionRollingStatus.Enabled, result.Value!.Status);
        Assert.DoesNotContain("minimum-difficulty", result.Value.ToString());
    }

    [Fact]
    public void Parse_distinguishes_rejection_from_an_extension_error_without_retaining_text()
    {
        var rejected = StratumConfigureResponseParser.Parse(
            Encoding.UTF8.GetBytes("""{"id":7,"result":{"version-rolling":false},"error":null}"""), 7);
        var extensionError = StratumConfigureResponseParser.Parse(
            Encoding.UTF8.GetBytes("""{"id":7,"result":{"version-rolling":"unsupported here"},"error":null}"""), 7);

        Assert.True(rejected.HasValue);
        Assert.Equal(StratumVersionRollingStatus.Rejected, rejected.Value!.Status);
        Assert.Null(rejected.Value.Mask);
        Assert.True(extensionError.HasValue);
        Assert.Equal(StratumVersionRollingStatus.ExtensionError, extensionError.Value!.Status);
        Assert.Null(extensionError.Value.Mask);
        Assert.DoesNotContain("unsupported here", extensionError.Value.ToString());
    }

    [Fact]
    public void Parse_reports_pool_error_code_without_retaining_remote_text()
    {
        var result = StratumConfigureResponseParser.Parse(
            Encoding.UTF8.GetBytes("""{"id":7,"result":null,"error":[24,"remote detail",null]}"""), 7);

        Assert.Equal(StratumConfigureResponseParseError.PoolError, result.Error);
        Assert.Equal(24, result.PoolErrorCode);
        Assert.DoesNotContain("remote detail", result.ToString());
    }

    [Theory]
    [InlineData("""{"id":6,"result":{"version-rolling":false},"error":null}""",
        StratumConfigureResponseParseError.UnexpectedId)]
    [InlineData("""{"id":7,"result":{"version-rolling":true},"error":null}""",
        StratumConfigureResponseParseError.InvalidShape)]
    [InlineData("""{"id":7,"result":{"version-rolling":true,"version-rolling.mask":"bad"},"error":null}""",
        StratumConfigureResponseParseError.InvalidMask)]
    [InlineData("""{"id":7,"result":{"minimum-difficulty":true},"error":null}""",
        StratumConfigureResponseParseError.InvalidShape)]
    [InlineData("""{"id":7,"result":{"version-rolling":1},"error":null}""",
        StratumConfigureResponseParseError.InvalidShape)]
    [InlineData("""{"id":7,"result":{"version-rolling":false,"version-rolling.mask":"bad"},"error":null}""",
        StratumConfigureResponseParseError.InvalidMask)]
    [InlineData("""{"id":7,"result":{"version-rolling":true,"version-rolling.mask":"18000000","version-rolling.mask":"18000000"},"error":null}""",
        StratumConfigureResponseParseError.DuplicateProperty)]
    [InlineData("""{"id":7,"result":{"version-rolling":true,"version-rolling.mask":"18000000"},"error":null,"extra":1}""",
        StratumConfigureResponseParseError.UnexpectedProperty)]
    public void Parse_rejects_mismatched_or_malformed_responses(
        string json,
        StratumConfigureResponseParseError expected)
    {
        var result = StratumConfigureResponseParser.Parse(Encoding.UTF8.GetBytes(json), 7);

        Assert.Equal(expected, result.Error);
        Assert.False(result.HasValue);
    }

    [Fact]
    public void Parse_enforces_request_id_and_size_limits()
    {
        var json = Encoding.UTF8.GetBytes(
            """{"id":7,"result":{"version-rolling":false},"error":null}""");

        Assert.Equal(StratumConfigureResponseParseError.InvalidRequestId,
            StratumConfigureResponseParser.Parse(json, -1).Error);
        Assert.Equal(StratumConfigureResponseParseError.MessageTooLarge,
            StratumConfigureResponseParser.Parse(
                json,
                7,
                new StratumConfigureResponseLimits(MaxMessageBytes: json.Length - 1)).Error);
        Assert.Equal(StratumConfigureResponseParseError.InvalidLimits,
            StratumConfigureResponseParser.Parse(
                json,
                7,
                new StratumConfigureResponseLimits(MaxJsonDepth: 0)).Error);
    }

    [Fact]
    public void Parse_rejects_invalid_unicode_in_extension_error_text()
    {
        var json = """{"id":7,"result":{"version-rolling":"\ud800"},"error":null}""";

        var result = StratumConfigureResponseParser.Parse(Encoding.UTF8.GetBytes(json), 7);

        Assert.Equal(StratumConfigureResponseParseError.InvalidJson, result.Error);
    }
}
