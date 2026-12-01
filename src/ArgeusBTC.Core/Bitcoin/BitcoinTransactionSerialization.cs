using System.Buffers.Binary;

namespace ArgeusBTC.Core.Bitcoin;

public sealed record BitcoinTransactionSerializationLimits(
    int MaxTransactionBytes = 4_000_000,
    int MaxInputs = 100_000,
    int MaxOutputs = 100_000,
    int MaxScriptBytes = 10_000);

public enum BitcoinTransactionSerializationError
{
    None,
    InvalidLimits,
    TransactionTooLarge,
    Truncated,
    NonCanonicalCompactSize,
    InputCountOutOfRange,
    OutputCountOutOfRange,
    ScriptTooLarge,
    TrailingBytes,
    NotCoinbase,
    CoinbaseScriptSizeOutOfRange,
    CoinbaseHeightNotApplicable,
    InvalidCoinbaseHeightEncoding,
    CoinbaseHeightMismatch,
}

public sealed record BitcoinTransactionSerializationResult(
    BitcoinTransactionSerializationError Error,
    int InputCount = 0,
    int OutputCount = 0)
{
    public bool IsValid => Error == BitcoinTransactionSerializationError.None;
}

public static class BitcoinTransactionSerialization
{
    private const int AbsoluteMaxBytes = 4_000_000;
    private const int AbsoluteMaxEntries = 100_000;

    /// <summary>
    /// Checks non-witness framing, the coinbase outpoint and script length; does not validate consensus.
    /// </summary>
    public static BitcoinTransactionSerializationResult ValidateCoinbase(
        ReadOnlySpan<byte> transaction,
        BitcoinTransactionSerializationLimits? limits = null)
    {
        var result = Validate(transaction, limits);
        if (!result.IsValid)
        {
            return result;
        }
        if (result.InputCount != 1)
        {
            return Failure(BitcoinTransactionSerializationError.NotCoinbase);
        }

        // A canonical count of one occupies one byte, so the first outpoint starts at offset 5.
        foreach (var value in transaction.Slice(5, 32))
        {
            if (value != 0)
            {
                return Failure(BitcoinTransactionSerializationError.NotCoinbase);
            }
        }
        if (BinaryPrimitives.ReadUInt32LittleEndian(transaction.Slice(37, 4)) != uint.MaxValue)
        {
            return Failure(BitcoinTransactionSerializationError.NotCoinbase);
        }
        if (transaction[41] is < 2 or > 100)
        {
            return Failure(BitcoinTransactionSerializationError.CoinbaseScriptSizeOutOfRange);
        }
        return result;
    }

    /// <summary>
    /// Validates the BIP 34 height item. Call only when that rule is active for the supplied block height.
    /// </summary>
    public static BitcoinTransactionSerializationResult ValidateCoinbaseHeight(
        ReadOnlySpan<byte> transaction,
        uint expectedHeight,
        BitcoinTransactionSerializationLimits? limits = null)
    {
        var result = ValidateCoinbase(transaction, limits);
        if (!result.IsValid)
        {
            return result;
        }
        if (expectedHeight == 0)
        {
            return Failure(BitcoinTransactionSerializationError.CoinbaseHeightNotApplicable);
        }

        var script = transaction.Slice(42, transaction[41]);
        if (expectedHeight <= 16)
        {
            var expectedOpcode = (byte)(0x50 + expectedHeight);
            return script[0] == expectedOpcode
                ? result
                : Failure(BitcoinTransactionSerializationError.InvalidCoinbaseHeightEncoding);
        }

        Span<byte> expectedNumber = stackalloc byte[5];
        var remainingHeight = expectedHeight;
        var numberLength = 0;
        while (remainingHeight != 0)
        {
            expectedNumber[numberLength++] = (byte)remainingHeight;
            remainingHeight >>= 8;
        }
        if ((expectedNumber[numberLength - 1] & 0x80) != 0)
        {
            expectedNumber[numberLength++] = 0;
        }

        if (script[0] != numberLength || script.Length < numberLength + 1)
        {
            return Failure(BitcoinTransactionSerializationError.InvalidCoinbaseHeightEncoding);
        }
        if (!script.Slice(1, numberLength).SequenceEqual(expectedNumber[..numberLength]))
        {
            return Failure(BitcoinTransactionSerializationError.CoinbaseHeightMismatch);
        }

        return result;
    }

    /// <summary>
    /// Checks non-witness transaction framing and limits, not scripts, amounts or consensus validity.
    /// </summary>
    public static BitcoinTransactionSerializationResult Validate(
        ReadOnlySpan<byte> transaction,
        BitcoinTransactionSerializationLimits? limits = null)
    {
        limits ??= new BitcoinTransactionSerializationLimits();
        if (limits.MaxTransactionBytes is <= 0 or > AbsoluteMaxBytes ||
            limits.MaxInputs is < 0 or > AbsoluteMaxEntries ||
            limits.MaxOutputs is < 0 or > AbsoluteMaxEntries ||
            limits.MaxScriptBytes is < 0 or > AbsoluteMaxBytes)
        {
            return Failure(BitcoinTransactionSerializationError.InvalidLimits);
        }
        if (transaction.Length > limits.MaxTransactionBytes)
        {
            return Failure(BitcoinTransactionSerializationError.TransactionTooLarge);
        }

        var reader = new Reader(transaction);
        if (!reader.Skip(4))
        {
            return Failure(BitcoinTransactionSerializationError.Truncated);
        }
        var error = reader.ReadCompactSize(out var inputCount);
        if (error != BitcoinTransactionSerializationError.None)
        {
            return Failure(error);
        }
        if (inputCount == 0 || inputCount > (ulong)limits.MaxInputs)
        {
            return Failure(BitcoinTransactionSerializationError.InputCountOutOfRange);
        }

        for (ulong i = 0; i < inputCount; i++)
        {
            if (!reader.Skip(36))
            {
                return Failure(BitcoinTransactionSerializationError.Truncated);
            }
            error = ReadScript(ref reader, limits.MaxScriptBytes);
            if (error != BitcoinTransactionSerializationError.None)
            {
                return Failure(error);
            }
            if (!reader.Skip(4))
            {
                return Failure(BitcoinTransactionSerializationError.Truncated);
            }
        }

        error = reader.ReadCompactSize(out var outputCount);
        if (error != BitcoinTransactionSerializationError.None)
        {
            return Failure(error);
        }
        if (outputCount == 0 || outputCount > (ulong)limits.MaxOutputs)
        {
            return Failure(BitcoinTransactionSerializationError.OutputCountOutOfRange);
        }
        for (ulong i = 0; i < outputCount; i++)
        {
            if (!reader.Skip(8))
            {
                return Failure(BitcoinTransactionSerializationError.Truncated);
            }
            error = ReadScript(ref reader, limits.MaxScriptBytes);
            if (error != BitcoinTransactionSerializationError.None)
            {
                return Failure(error);
            }
        }

        if (!reader.Skip(4))
        {
            return Failure(BitcoinTransactionSerializationError.Truncated);
        }
        if (!reader.IsComplete)
        {
            return Failure(BitcoinTransactionSerializationError.TrailingBytes);
        }
        return new BitcoinTransactionSerializationResult(
            BitcoinTransactionSerializationError.None,
            (int)inputCount,
            (int)outputCount);
    }

    private static BitcoinTransactionSerializationError ReadScript(ref Reader reader, int maxBytes)
    {
        var error = reader.ReadCompactSize(out var length);
        if (error != BitcoinTransactionSerializationError.None)
        {
            return error;
        }
        if (length > (ulong)maxBytes)
        {
            return BitcoinTransactionSerializationError.ScriptTooLarge;
        }
        return reader.Skip((int)length)
            ? BitcoinTransactionSerializationError.None
            : BitcoinTransactionSerializationError.Truncated;
    }

    private static BitcoinTransactionSerializationResult Failure(BitcoinTransactionSerializationError error) =>
        new(error);

    private ref struct Reader(ReadOnlySpan<byte> bytes)
    {
        private readonly ReadOnlySpan<byte> _bytes = bytes;
        private int _offset;

        public readonly bool IsComplete => _offset == _bytes.Length;

        public bool Skip(int length)
        {
            if (length > _bytes.Length - _offset)
            {
                return false;
            }
            _offset += length;
            return true;
        }

        public BitcoinTransactionSerializationError ReadCompactSize(out ulong value)
        {
            value = 0;
            if (!Skip(1))
            {
                return BitcoinTransactionSerializationError.Truncated;
            }
            var prefix = _bytes[_offset - 1];
            if (prefix < 0xfd)
            {
                value = prefix;
                return BitcoinTransactionSerializationError.None;
            }

            var length = prefix switch { 0xfd => 2, 0xfe => 4, _ => 8 };
            if (!Skip(length))
            {
                return BitcoinTransactionSerializationError.Truncated;
            }
            var data = _bytes.Slice(_offset - length, length);
            value = length switch
            {
                2 => BinaryPrimitives.ReadUInt16LittleEndian(data),
                4 => BinaryPrimitives.ReadUInt32LittleEndian(data),
                _ => BinaryPrimitives.ReadUInt64LittleEndian(data),
            };
            var minimum = length switch { 2 => 0xfdUL, 4 => 0x10000UL, _ => 0x100000000UL };
            return value >= minimum
                ? BitcoinTransactionSerializationError.None
                : BitcoinTransactionSerializationError.NonCanonicalCompactSize;
        }
    }
}
