using System.IO;
using System.IO.Pipes;
using System.Threading;

namespace ArgeusBTC.Desktop.Services;

internal static class WorkerHeartbeatClient
{
    public const string WorkerModeArgument = "--worker-heartbeat";
    private const string PipeNamePrefix = "ArgeusBtcWorker_";

    public static string CreatePipeName() => PipeNamePrefix + Guid.NewGuid().ToString("N");

    public static bool IsValidPipeName(string? pipeName) =>
        pipeName is not null &&
        pipeName.StartsWith(PipeNamePrefix, StringComparison.Ordinal) &&
        Guid.TryParseExact(pipeName[PipeNamePrefix.Length..], "N", out _);

    public static Task ConnectAndRunAsync(string pipeName, CancellationToken cancellationToken) =>
        ConnectAndRunAsync(pipeName, TimeSpan.FromSeconds(1), cancellationToken);

    public static async Task ConnectAndRunAsync(
        string pipeName,
        TimeSpan interval,
        CancellationToken cancellationToken)
    {
        if (!IsValidPipeName(pipeName))
        {
            throw new ArgumentException("Worker pipe name is invalid.", nameof(pipeName));
        }
        if (interval <= TimeSpan.Zero || interval > TimeSpan.FromSeconds(10))
        {
            throw new ArgumentOutOfRangeException(nameof(interval));
        }

        using var pipe = new NamedPipeClientStream(
            ".",
            pipeName,
            PipeDirection.Out,
            PipeOptions.Asynchronous);
        await pipe.ConnectAsync(5_000, cancellationToken).ConfigureAwait(false);
        await RunAsync(pipe, interval, cancellationToken).ConfigureAwait(false);
    }

    public static async Task RunAsync(
        Stream heartbeatStream,
        TimeSpan interval,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(heartbeatStream);
        if (!heartbeatStream.CanWrite)
        {
            throw new ArgumentException("Heartbeat stream must be writable.", nameof(heartbeatStream));
        }
        if (interval <= TimeSpan.Zero || interval > TimeSpan.FromSeconds(10))
        {
            throw new ArgumentOutOfRangeException(nameof(interval));
        }

        var frame = new byte[WorkerHeartbeatProtocol.FrameLength];
        ulong sequence = 0;
        while (true)
        {
            if (sequence == ulong.MaxValue - 1)
            {
                throw new InvalidOperationException("Worker heartbeat sequence is exhausted.");
            }

            WorkerHeartbeatProtocol.Write(frame, ++sequence);
            await heartbeatStream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
            await heartbeatStream.FlushAsync(cancellationToken).ConfigureAwait(false);
            await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
        }
    }
}
