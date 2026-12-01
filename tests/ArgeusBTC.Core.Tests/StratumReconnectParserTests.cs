using System.Text;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumReconnectParserTests
{
    [Fact]
    public void Parse_returns_host_port_and_optional_wait_without_following_the_suggestion()
    {
        var json = """
            {"id":null,"method":"client.reconnect","params":["pool.example.org",3333,15]}
            """;

        var result = StratumReconnectParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.True(result.HasValue);
        Assert.Equal("pool.example.org", result.Value!.Host);
        Assert.Equal(3333, result.Value.Port);
        Assert.Equal(15, result.Value.WaitSeconds);
    }

    [Fact]
    public void Parse_preserves_a_reconnect_suggestion_with_no_wait_value()
    {
        var json = """{"id":null,"method":"client.reconnect","params":["",0]}""";

        var result = StratumReconnectParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.True(result.HasValue);
        Assert.Equal("", result.Value!.Host);
        Assert.Equal(0, result.Value.Port);
        Assert.Null(result.Value.WaitSeconds);
    }

    [Theory]
    [InlineData("""{"id":null,"method":"mining.notify","params":["pool.example.org",3333]}""",
        StratumReconnectParseError.UnsupportedMethod)]
    [InlineData("""{"id":null,"method":"client.reconnect","params":[]}""",
        StratumReconnectParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"client.reconnect","params":["pool.example.org"]}""",
        StratumReconnectParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"client.reconnect","params":["pool.example.org",3333,15,1]}""",
        StratumReconnectParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"client.reconnect","params":["pool.example.org","3333"]}""",
        StratumReconnectParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"client.reconnect","params":["pool.example.org",3333.5]}""",
        StratumReconnectParseError.InvalidParameters)]
    [InlineData("""{"id":null,"method":"client.reconnect","params":["pool.example.org",3333],"extra":1}""",
        StratumReconnectParseError.UnexpectedProperty)]
    [InlineData("""{"id":null,"method":"client.reconnect","method":"client.reconnect","params":["pool.example.org",3333]}""",
        StratumReconnectParseError.DuplicateProperty)]
    public void Parse_rejects_unsupported_or_malformed_notifications(
        string json,
        StratumReconnectParseError expected)
    {
        var result = StratumReconnectParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(expected, result.Error);
        Assert.False(result.HasValue);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(65536)]
    public void Parse_rejects_ports_outside_the_tcp_port_range(int port)
    {
        var json = $$"""{"id":null,"method":"client.reconnect","params":["pool.example.org",{{port}}]}""";

        var result = StratumReconnectParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(StratumReconnectParseError.PortOutOfRange, result.Error);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3601)]
    public void Parse_rejects_wait_times_outside_the_default_limit(int waitSeconds)
    {
        var json = $$"""{"id":null,"method":"client.reconnect","params":["pool.example.org",3333,{{waitSeconds}}]}""";

        var result = StratumReconnectParser.Parse(Encoding.UTF8.GetBytes(json));

        Assert.Equal(StratumReconnectParseError.WaitTimeOutOfRange, result.Error);
    }

    [Fact]
    public void Parse_rejects_unbounded_or_unsafe_host_text()
    {
        var tooLongHost = new string('a', 254);
        var tooLongJson = $$"""{"id":null,"method":"client.reconnect","params":["{{tooLongHost}}",3333]}""";
        var unsafeJson = """{"id":null,"method":"client.reconnect","params":["pool.example.org\r\nHost: forged",3333]}""";

        Assert.Equal(StratumReconnectParseError.HostTooLong,
            StratumReconnectParser.Parse(Encoding.UTF8.GetBytes(tooLongJson)).Error);
        Assert.Equal(StratumReconnectParseError.InvalidHost,
            StratumReconnectParser.Parse(Encoding.UTF8.GetBytes(unsafeJson)).Error);
    }

    [Fact]
    public void Parse_enforces_message_limits_and_invalid_unicode_is_explicit()
    {
        var json = Encoding.UTF8.GetBytes(
            """{"id":null,"method":"client.reconnect","params":["pool.example.org",3333]}""");
        var invalidUnicode = Encoding.UTF8.GetBytes(
            """{"id":null,"method":"client.reconnect","params":["\ud800",3333]}""");

        Assert.Equal(StratumReconnectParseError.MessageTooLarge,
            StratumReconnectParser.Parse(
                json,
                new StratumReconnectLimits(MaxMessageBytes: json.Length - 1)).Error);
        Assert.Equal(StratumReconnectParseError.InvalidLimits,
            StratumReconnectParser.Parse(json, new StratumReconnectLimits(MaxJsonDepth: 0)).Error);
        Assert.Equal(StratumReconnectParseError.InvalidJson,
            StratumReconnectParser.Parse(invalidUnicode).Error);
    }
}
