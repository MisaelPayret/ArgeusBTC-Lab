using System.Buffers.Binary;

namespace ArgeusBTC.Desktop.Services;

internal static class WorkerHeartbeatProtocol
{
    public const int FrameLength = 12;

    private static ReadOnlySpan<byte> Magic => "ARGH"u8;

    public static void Write(Span<byte> frame, ulong sequence)
    {
        if (frame.Length != FrameLength)
        {
            throw new ArgumentException($"Heartbeat frames must be exactly {FrameLength} bytes.", nameof(frame));
        }
        if (sequence == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sequence), "Heartbeat sequence starts at one.");
        }

        Magic.CopyTo(frame);
        BinaryPrimitives.WriteUInt64LittleEndian(frame[Magic.Length..], sequence);
    }

    public static bool TryRead(ReadOnlySpan<byte> frame, out ulong sequence)
    {
        sequence = 0;
        if (frame.Length != FrameLength || !frame[..Magic.Length].SequenceEqual(Magic))
        {
            return false;
        }

        sequence = BinaryPrimitives.ReadUInt64LittleEndian(frame[Magic.Length..]);
        return sequence != 0;
    }
}
