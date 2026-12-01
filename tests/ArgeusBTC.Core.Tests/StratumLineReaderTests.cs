using System.Text;
using ArgeusBTC.Core.Pool;

namespace ArgeusBTC.Core.Tests;

public class StratumLineReaderTests
{
    [Fact]
    public async Task Fragmented_utf8_message_reaches_notify_parser_unchanged()
    {
        var json = "{\"id\":null,\"method\":\"mining.notify\",\"params\":[\"job-\u00f1\",\""
            + new string('0', 64)
            + "\",\"00\",\"ff\",[],\"20000000\",\"1d00ffff\",\"65000000\",true]}";
        using var stream = new FragmentedStream(Encoding.UTF8.GetBytes(json + "\n"), 1);
        var reader = new StratumLineReader(stream);

        var line = await reader.ReadAsync();
        var parsed = StratumNotifyParser.Parse(line.Message);

        Assert.Equal(StratumLineReadStatus.Message, line.Status);
        Assert.Equal(Encoding.UTF8.GetBytes(json), line.Message.ToArray());
        Assert.True(parsed.HasValue);
        Assert.Equal("job-\u00f1", parsed.Value!.JobId);
        Assert.Equal(StratumLineReadStatus.EndOfStream, (await reader.ReadAsync()).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Framed_invalid_utf8_or_unicode_escape_is_rejected_as_invalid_json(bool escapedSurrogate)
    {
        var jobId = escapedSurrogate ? "\\uD800" : "!";
        var json = "{\"id\":null,\"method\":\"mining.notify\",\"params\":[\"" + jobId + "\",\""
            + new string('0', 64)
            + "\",\"00\",\"ff\",[],\"20000000\",\"1d00ffff\",\"65000000\",true]}\n";
        var bytes = Encoding.UTF8.GetBytes(json);
        if (!escapedSurrogate)
        {
            bytes[Array.IndexOf(bytes, (byte)'!')] = 0xff;
        }

        using var stream = new FragmentedStream(bytes, 2);
        var reader = new StratumLineReader(stream);
        var line = await reader.ReadAsync();
        var parsed = StratumNotifyParser.Parse(line.Message);

        Assert.Equal(StratumLineReadStatus.Message, line.Status);
        Assert.Equal(StratumNotifyParseError.InvalidJson, parsed.Error);
    }

    [Fact]
    public async Task Framed_invalid_unicode_property_name_is_rejected_as_invalid_json()
    {
        using var stream = new MemoryStream(
            Encoding.UTF8.GetBytes("{\"\\uD800\":null,\"id\":null,\"method\":\"mining.notify\",\"params\":[]}\n"));
        var reader = new StratumLineReader(stream);

        var line = await reader.ReadAsync();
        var parsed = StratumNotifyParser.Parse(line.Message);

        Assert.Equal(StratumLineReadStatus.Message, line.Status);
        Assert.Equal(StratumNotifyParseError.InvalidJson, parsed.Error);
    }

    [Fact]
    public async Task Multiple_messages_in_one_stream_remain_ordered()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("one\ntwo\n"));
        var reader = new StratumLineReader(stream, 3);

        var first = await reader.ReadAsync();
        var second = await reader.ReadAsync();

        Assert.Equal(StratumLineReadStatus.Message, first.Status);
        Assert.Equal("one", Encoding.UTF8.GetString(first.Message.Span));
        Assert.Equal(StratumLineReadStatus.Message, second.Status);
        Assert.Equal("two", Encoding.UTF8.GetString(second.Message.Span));
        Assert.Equal(StratumLineReadStatus.EndOfStream, (await reader.ReadAsync()).Status);
    }

    [Theory]
    [InlineData("abc\n")]
    [InlineData("abc\r\n")]
    public async Task Exact_byte_limit_accepts_lf_and_split_crlf(string input)
    {
        using var stream = new FragmentedStream(Encoding.UTF8.GetBytes(input), 1);
        var reader = new StratumLineReader(stream, 3);

        var result = await reader.ReadAsync();

        Assert.Equal(StratumLineReadStatus.Message, result.Status);
        Assert.Equal("abc", Encoding.UTF8.GetString(result.Message.Span));
    }

    [Theory]
    [InlineData("abcd\n")]
    [InlineData("abcd")]
    [InlineData("abc\rd\n")]
    public async Task Oversized_message_is_rejected_and_reader_stays_failed(string input)
    {
        using var stream = new FragmentedStream(Encoding.UTF8.GetBytes(input + "ok\n"), 1);
        var reader = new StratumLineReader(stream, 3);

        Assert.Equal(StratumLineReadStatus.MessageTooLarge, (await reader.ReadAsync()).Status);
        Assert.Equal(StratumLineReadStatus.MessageTooLarge, (await reader.ReadAsync()).Status);
    }

    [Fact]
    public async Task Message_size_counts_utf8_bytes_not_characters()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("\u00e9\u00e9\n"));
        var reader = new StratumLineReader(stream, 3);

        Assert.Equal(StratumLineReadStatus.MessageTooLarge, (await reader.ReadAsync()).Status);
    }

    [Theory]
    [InlineData(65_536, StratumLineReadStatus.Message)]
    [InlineData(65_537, StratumLineReadStatus.MessageTooLarge)]
    public async Task Default_limit_is_exactly_64_kib(int messageBytes, StratumLineReadStatus expected)
    {
        var bytes = Encoding.ASCII.GetBytes(new string('a', messageBytes) + "\n");
        using var stream = new MemoryStream(bytes);
        var reader = new StratumLineReader(stream);

        var result = await reader.ReadAsync();

        Assert.Equal(expected, result.Status);
        if (expected == StratumLineReadStatus.Message)
        {
            Assert.Equal(messageBytes, result.Message.Length);
        }
    }

    [Fact]
    public async Task An_oversized_frame_after_a_valid_frame_terminates_the_reader()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("ok\nlong\nnext\n"));
        var reader = new StratumLineReader(stream, 3);

        Assert.Equal("ok", Encoding.UTF8.GetString((await reader.ReadAsync()).Message.Span));
        Assert.Equal(StratumLineReadStatus.MessageTooLarge, (await reader.ReadAsync()).Status);
        Assert.Equal(StratumLineReadStatus.MessageTooLarge, (await reader.ReadAsync()).Status);
    }

    [Fact]
    public async Task Unterminated_oversized_input_is_rejected_without_reading_unbounded_data()
    {
        using var stream = new MemoryStream(new byte[100_000]);
        var reader = new StratumLineReader(stream, 16);

        Assert.Equal(StratumLineReadStatus.MessageTooLarge, (await reader.ReadAsync()).Status);
        Assert.InRange(stream.Position, 0, 18);
    }

    [Fact]
    public async Task End_of_stream_rejects_incomplete_message_without_returning_it()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("abc"));
        var reader = new StratumLineReader(stream, 3);

        var result = await reader.ReadAsync();

        Assert.Equal(StratumLineReadStatus.IncompleteMessage, result.Status);
        Assert.True(result.Message.IsEmpty);
        Assert.Equal(StratumLineReadStatus.IncompleteMessage, (await reader.ReadAsync()).Status);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task Empty_frames_are_rejected(string input)
    {
        using var stream = new FragmentedStream(Encoding.UTF8.GetBytes(input), 1);
        var reader = new StratumLineReader(stream, 3);

        Assert.Equal(StratumLineReadStatus.EmptyMessage, (await reader.ReadAsync()).Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1_048_577)]
    public void Invalid_frame_limits_are_rejected(int maxMessageBytes) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new StratumLineReader(Stream.Null, maxMessageBytes));

    [Fact]
    public async Task Cancellation_before_reading_does_not_consume_the_stream()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("ok\n"));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var reader = new StratumLineReader(stream, 3);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadAsync(cancellation.Token));
        var result = await reader.ReadAsync();
        Assert.Equal("ok", Encoding.UTF8.GetString(result.Message.Span));
    }

    [Fact]
    public async Task Io_failure_is_propagated_and_reader_cannot_be_reused()
    {
        using var stream = new FailingStream();
        var reader = new StratumLineReader(stream, 3);

        await Assert.ThrowsAsync<IOException>(() => reader.ReadAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ReadAsync());
    }

    [Fact]
    public async Task Concurrent_reads_are_rejected_and_cancelled_io_invalidates_reader()
    {
        using var stream = new BlockingStream();
        using var cancellation = new CancellationTokenSource();
        var reader = new StratumLineReader(stream, 3);

        var pending = reader.ReadAsync(cancellation.Token);
        await stream.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ReadAsync());

        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ReadAsync());
    }

    private sealed class FragmentedStream(byte[] bytes, int chunkSize) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, chunkSize)], cancellationToken);
    }

    private sealed class FailingStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(new IOException("Read failed."));
    }

    private sealed class BlockingStream : MemoryStream
    {
        public TaskCompletionSource<bool> Entered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            Entered.TrySetResult(true);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }
}
