namespace ArgeusBTC.Core.Pool;

public enum StratumLineReadStatus
{
    Message,
    EndOfStream,
    MessageTooLarge,
    IncompleteMessage,
    EmptyMessage,
}

public sealed class StratumLineReadResult
{
    internal StratumLineReadResult(StratumLineReadStatus status, ReadOnlyMemory<byte> message = default)
    {
        Status = status;
        Message = message;
    }

    public StratumLineReadStatus Status { get; }
    public ReadOnlyMemory<byte> Message { get; }
}

/// <summary>
/// Reads bounded LF- or CRLF-terminated byte messages from a caller-owned stream.
/// A protocol error or failed I/O ends the reader; concurrent reads are not allowed.
/// </summary>
public sealed class StratumLineReader
{
    private readonly Stream stream;
    private readonly int maxMessageBytes;
    private readonly byte[] buffer;
    private int start;
    private int end;
    private int scan;
    private int reading;
    private bool ioFailed;
    private StratumLineReadStatus? terminalStatus;

    public StratumLineReader(Stream stream, int maxMessageBytes = StratumNotifyLimits.DefaultMaxMessageBytes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("Stream must be readable.", nameof(stream));
        }
        if (maxMessageBytes is <= 0 or > StratumNotifyLimits.AbsoluteMaxMessageBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(maxMessageBytes));
        }

        this.stream = stream;
        this.maxMessageBytes = maxMessageBytes;
        buffer = new byte[maxMessageBytes + 2];
    }

    public async Task<StratumLineReadResult> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Interlocked.CompareExchange(ref reading, 1, 0) != 0)
        {
            throw new InvalidOperationException("Concurrent reads are not supported.");
        }

        try
        {
            if (ioFailed)
            {
                throw new InvalidOperationException("The reader cannot be reused after a failed stream read.");
            }
            if (terminalStatus is { } status)
            {
                return new StratumLineReadResult(status);
            }

            while (true)
            {
                var newline = Array.IndexOf(buffer, (byte)'\n', scan, end - scan);
                if (newline >= 0)
                {
                    var messageLength = newline - start;
                    if (messageLength > 0 && buffer[newline - 1] == (byte)'\r')
                    {
                        messageLength--;
                    }
                    if (messageLength > maxMessageBytes)
                    {
                        return Stop(StratumLineReadStatus.MessageTooLarge);
                    }
                    if (messageLength == 0)
                    {
                        return Stop(StratumLineReadStatus.EmptyMessage);
                    }

                    var message = new byte[messageLength];
                    Buffer.BlockCopy(buffer, start, message, 0, messageLength);
                    start = newline + 1;
                    scan = start;
                    if (start == end)
                    {
                        start = end = scan = 0;
                    }
                    return new StratumLineReadResult(StratumLineReadStatus.Message, message);
                }

                scan = end;
                var pending = end - start;
                if (pending > maxMessageBytes &&
                    (pending != maxMessageBytes + 1 || buffer[end - 1] != (byte)'\r'))
                {
                    return Stop(StratumLineReadStatus.MessageTooLarge);
                }

                if (start > 0)
                {
                    Buffer.BlockCopy(buffer, start, buffer, 0, pending);
                    scan -= start;
                    start = 0;
                    end = pending;
                }

                int bytesRead;
                var readCompleted = false;
                try
                {
                    bytesRead = await stream.ReadAsync(buffer.AsMemory(end), cancellationToken)
                        .ConfigureAwait(false);
                    readCompleted = true;
                }
                finally
                {
                    if (!readCompleted)
                    {
                        ioFailed = true;
                    }
                }

                if (bytesRead == 0)
                {
                    return Stop(pending == 0
                        ? StratumLineReadStatus.EndOfStream
                        : StratumLineReadStatus.IncompleteMessage);
                }
                end += bytesRead;
            }
        }
        finally
        {
            Volatile.Write(ref reading, 0);
        }
    }

    private StratumLineReadResult Stop(StratumLineReadStatus status)
    {
        terminalStatus = status;
        start = end = scan = 0;
        return new StratumLineReadResult(status);
    }
}
