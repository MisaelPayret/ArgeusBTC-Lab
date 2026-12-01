using ArgeusBTC.Core.Bitcoin;

namespace ArgeusBTC.Core.Pool;

public sealed record StratumCoinbaseBuildLimits(
    int MaxCoinbaseBytes = 24 * 1024,
    int MaxExtranonce1Bytes = 32,
    int MaxExtranonce2Bytes = 32);

public enum StratumCoinbaseBuildError
{
    None,
    InvalidLimits,
    InvalidJob,
    InvalidExtranonce,
    Extranonce2SizeMismatch,
    ExtranonceTooLarge,
    CoinbaseTooLarge,
    InvalidCoinbase,
}

public sealed record StratumCoinbaseBuildResult(
    ReadOnlyMemory<byte> Coinbase,
    StratumCoinbaseBuildError Error,
    BitcoinTransactionSerializationError TransactionError)
{
    public bool HasValue => !Coinbase.IsEmpty && Error == StratumCoinbaseBuildError.None;
}

public static class StratumCoinbaseBuilder
{
    private const int AbsoluteMaxCoinbaseBytes = 4_000_000;
    private const int AbsoluteMaxExtranonceBytes = 4096;

    /// <summary>
    /// Assembles a non-witness coinbase from a parsed notify and negotiated extranonces, then checks its framing.
    /// </summary>
    public static StratumCoinbaseBuildResult Build(
        StratumNotify? job,
        StratumExtranonceUpdate? extranonce,
        string? extranonce2Hex,
        StratumCoinbaseBuildLimits? limits = null) =>
        BuildCore(job, extranonce, extranonce2Hex, null, limits);

    /// <summary>
    /// Also validates the BIP 34 height item. Call only when that rule is active for this job's chain and height.
    /// </summary>
    public static StratumCoinbaseBuildResult BuildWithBip34Height(
        StratumNotify? job,
        StratumExtranonceUpdate? extranonce,
        string? extranonce2Hex,
        uint expectedHeight,
        StratumCoinbaseBuildLimits? limits = null) =>
        BuildCore(job, extranonce, extranonce2Hex, expectedHeight, limits);

    private static StratumCoinbaseBuildResult BuildCore(
        StratumNotify? job,
        StratumExtranonceUpdate? extranonce,
        string? extranonce2Hex,
        uint? expectedHeight,
        StratumCoinbaseBuildLimits? limits)
    {
        limits ??= new StratumCoinbaseBuildLimits();
        if (!AreValid(limits))
        {
            return Failure(StratumCoinbaseBuildError.InvalidLimits);
        }
        if (job is null || extranonce is null || string.IsNullOrEmpty(job.JobId) ||
            job.CoinbasePrefixHex is null || job.CoinbaseSuffixHex is null)
        {
            return Failure(StratumCoinbaseBuildError.InvalidJob);
        }
        if (job.CoinbasePrefixHex.Length % 2 != 0 || job.CoinbaseSuffixHex.Length % 2 != 0)
        {
            return Failure(StratumCoinbaseBuildError.InvalidJob);
        }
        if (job.CoinbasePrefixHex.Length > limits.MaxCoinbaseBytes * 2 ||
            job.CoinbaseSuffixHex.Length > limits.MaxCoinbaseBytes * 2)
        {
            return Failure(StratumCoinbaseBuildError.CoinbaseTooLarge);
        }
        if (extranonce.Extranonce1Hex is null ||
            extranonce.Extranonce1Hex.Length % 2 != 0 ||
            extranonce.Extranonce2Size is < 0 or > AbsoluteMaxExtranonceBytes)
        {
            return Failure(StratumCoinbaseBuildError.InvalidExtranonce);
        }
        if (extranonce.Extranonce1Hex.Length > limits.MaxExtranonce1Bytes * 2)
        {
            return Failure(StratumCoinbaseBuildError.ExtranonceTooLarge);
        }
        if (extranonce2Hex is null || extranonce2Hex.Length % 2 != 0)
        {
            return Failure(StratumCoinbaseBuildError.InvalidExtranonce);
        }
        if (extranonce2Hex.Length > limits.MaxExtranonce2Bytes * 2)
        {
            return Failure(StratumCoinbaseBuildError.ExtranonceTooLarge);
        }
        if (!StratumJsonNotificationEnvelope.IsHex(job.CoinbasePrefixHex) ||
            !StratumJsonNotificationEnvelope.IsHex(job.CoinbaseSuffixHex))
        {
            return Failure(StratumCoinbaseBuildError.InvalidJob);
        }
        if (!StratumJsonNotificationEnvelope.IsHex(extranonce.Extranonce1Hex) ||
            !StratumJsonNotificationEnvelope.IsHex(extranonce2Hex))
        {
            return Failure(StratumCoinbaseBuildError.InvalidExtranonce);
        }
        if (extranonce2Hex.Length / 2 != extranonce.Extranonce2Size)
        {
            return Failure(StratumCoinbaseBuildError.Extranonce2SizeMismatch);
        }

        var prefixBytes = job.CoinbasePrefixHex.Length / 2;
        var suffixBytes = job.CoinbaseSuffixHex.Length / 2;
        var extranonce1Bytes = extranonce.Extranonce1Hex.Length / 2;
        var extranonce2Bytes = extranonce2Hex.Length / 2;
        if (extranonce1Bytes > limits.MaxExtranonce1Bytes ||
            extranonce2Bytes > limits.MaxExtranonce2Bytes)
        {
            return Failure(StratumCoinbaseBuildError.ExtranonceTooLarge);
        }

        var totalBytes = (long)prefixBytes + suffixBytes + extranonce1Bytes + extranonce2Bytes;
        if (totalBytes > limits.MaxCoinbaseBytes)
        {
            return Failure(StratumCoinbaseBuildError.CoinbaseTooLarge);
        }

        var prefix = Convert.FromHexString(job.CoinbasePrefixHex);
        var extranonce1 = Convert.FromHexString(extranonce.Extranonce1Hex);
        var extranonce2 = Convert.FromHexString(extranonce2Hex);
        var suffix = Convert.FromHexString(job.CoinbaseSuffixHex);
        var coinbase = new byte[(int)totalBytes];
        var offset = 0;
        Copy(prefix, coinbase, ref offset);
        Copy(extranonce1, coinbase, ref offset);
        Copy(extranonce2, coinbase, ref offset);
        Copy(suffix, coinbase, ref offset);

        var transactionLimits = new BitcoinTransactionSerializationLimits(
            MaxTransactionBytes: limits.MaxCoinbaseBytes);
        var transactionResult = expectedHeight is uint height
            ? BitcoinTransactionSerialization.ValidateCoinbaseHeight(coinbase, height, transactionLimits)
            : BitcoinTransactionSerialization.ValidateCoinbase(coinbase, transactionLimits);
        if (!transactionResult.IsValid)
        {
            return new StratumCoinbaseBuildResult(
                ReadOnlyMemory<byte>.Empty,
                StratumCoinbaseBuildError.InvalidCoinbase,
                transactionResult.Error);
        }

        return new StratumCoinbaseBuildResult(
            coinbase,
            StratumCoinbaseBuildError.None,
            BitcoinTransactionSerializationError.None);
    }

    private static bool AreValid(StratumCoinbaseBuildLimits limits) =>
        limits.MaxCoinbaseBytes is > 0 and <= AbsoluteMaxCoinbaseBytes &&
        limits.MaxExtranonce1Bytes is >= 0 and <= AbsoluteMaxExtranonceBytes &&
        limits.MaxExtranonce2Bytes is >= 0 and <= AbsoluteMaxExtranonceBytes;

    private static void Copy(byte[] source, byte[] destination, ref int offset)
    {
        source.CopyTo(destination, offset);
        offset += source.Length;
    }

    private static StratumCoinbaseBuildResult Failure(StratumCoinbaseBuildError error) =>
        new(ReadOnlyMemory<byte>.Empty, error, BitcoinTransactionSerializationError.None);
}
