using ArgeusBTC.Desktop.Services;
using System.IO;
using System.IO.Pipes;
using System.Threading;

namespace ArgeusBTC.Desktop.Tests;

public class WorkerHeartbeatProtocolTests
{
    [Fact]
    public void Writes_and_reads_a_versioned_sequence_frame()
    {
        Span<byte> frame = stackalloc byte[WorkerHeartbeatProtocol.FrameLength];

        WorkerHeartbeatProtocol.Write(frame, 42);

        Assert.True(WorkerHeartbeatProtocol.TryRead(frame, out var sequence));
        Assert.Equal(42UL, sequence);
    }

    [Fact]
    public void Rejects_wrong_frame_lengths_magic_and_zero_sequence()
    {
        Span<byte> frame = stackalloc byte[WorkerHeartbeatProtocol.FrameLength];
        WorkerHeartbeatProtocol.Write(frame, 1);
        var invalidMagic = frame.ToArray();
        invalidMagic[0] ^= 0xff;
        Span<byte> zeroSequence = stackalloc byte[WorkerHeartbeatProtocol.FrameLength];
        zeroSequence.Clear();
        var zeroBuffer = new byte[WorkerHeartbeatProtocol.FrameLength];

        Assert.False(WorkerHeartbeatProtocol.TryRead(frame[..^1], out _));
        Assert.False(WorkerHeartbeatProtocol.TryRead(invalidMagic, out _));
        Assert.False(WorkerHeartbeatProtocol.TryRead(zeroSequence, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => WorkerHeartbeatProtocol.Write(zeroBuffer, 0));
    }

    [Fact]
    public async Task Client_emits_incrementing_frames_until_cancelled()
    {
        using var stream = new MemoryStream();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(60));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            WorkerHeartbeatClient.RunAsync(stream, TimeSpan.FromMilliseconds(10), cancellation.Token));

        var frames = stream.ToArray();
        Assert.True(frames.Length >= WorkerHeartbeatProtocol.FrameLength);
        Assert.Equal(0, frames.Length % WorkerHeartbeatProtocol.FrameLength);
        var sequence = 0UL;
        for (var offset = 0; offset < frames.Length; offset += WorkerHeartbeatProtocol.FrameLength)
        {
            Assert.True(WorkerHeartbeatProtocol.TryRead(
                frames.AsSpan(offset, WorkerHeartbeatProtocol.FrameLength),
                out var actual));
            Assert.Equal(++sequence, actual);
        }
    }

    [Fact]
    public async Task Client_connects_only_to_a_valid_local_worker_pipe()
    {
        var pipeName = WorkerHeartbeatClient.CreatePipeName();
        Assert.True(WorkerHeartbeatClient.IsValidPipeName(pipeName));
        Assert.False(WorkerHeartbeatClient.IsValidPipeName(@"\\.\pipe\untrusted"));

        await using var server = new NamedPipeServerStream(
            pipeName,
            PipeDirection.In,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        using var cancellation = new CancellationTokenSource();
        var client = WorkerHeartbeatClient.ConnectAndRunAsync(
            pipeName,
            TimeSpan.FromMilliseconds(10),
            cancellation.Token);
        await server.WaitForConnectionAsync().WaitAsync(TimeSpan.FromSeconds(5));

        var frame = new byte[WorkerHeartbeatProtocol.FrameLength];
        await server.ReadExactlyAsync(frame);
        Assert.True(WorkerHeartbeatProtocol.TryRead(frame, out var firstSequence));
        await server.ReadExactlyAsync(frame);
        Assert.True(WorkerHeartbeatProtocol.TryRead(frame, out var secondSequence));
        Assert.Equal(1UL, firstSequence);
        Assert.Equal(2UL, secondSequence);

        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client);
    }
}
