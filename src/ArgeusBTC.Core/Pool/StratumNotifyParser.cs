using System.Text;
using System.Text.Json;

namespace ArgeusBTC.Core.Pool;

public sealed record StratumNotifyLimits(
    int MaxMessageBytes = StratumNotifyLimits.DefaultMaxMessageBytes,
    int MaxJsonDepth = 16,
    int MaxJobIdBytes = 128,
    int MaxCoinbaseBytes = 24 * 1024,
    int MaxMerkleBranches = 32)
{
    internal const int DefaultMaxMessageBytes = 64 * 1024;
    internal const int AbsoluteMaxMessageBytes = 1024 * 1024;
}

/// <summary>Hex fields retain their Stratum text order; no byte-order conversion is applied.</summary>
public sealed record StratumNotify(
    string JobId,
    string PreviousBlockHashHex,
    string CoinbasePrefixHex,
    string CoinbaseSuffixHex,
    IReadOnlyList<string> MerkleBranchHex,
    uint Version,
    uint CompactBits,
    uint Timestamp,
    bool CleanJobs);

public enum StratumNotifyParseError
{
    None,
    InvalidLimits,
    MessageTooLarge,
    InvalidJson,
    InvalidShape,
    DuplicateProperty,
    UnexpectedProperty,
    UnsupportedMethod,
    InvalidParameters,
    InvalidJobId,
    JobIdTooLarge,
    InvalidHex,
    CoinbaseTooLarge,
    TooManyMerkleBranches,
    InvalidInteger,
    InvalidCleanJobs,
}

public sealed record StratumNotifyParseResult(StratumNotify? Value, StratumNotifyParseError Error)
{
    public bool HasValue => Value is not null && Error == StratumNotifyParseError.None;
}

public static class StratumNotifyParser
{
    private const int AbsoluteMaxJsonDepth = 64;
    private const int AbsoluteMaxJobIdBytes = 4096;
    private const int AbsoluteMaxCoinbaseBytes = 1024 * 1024;
    private const int AbsoluteMaxMerkleBranches = 4096;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static StratumNotifyParseResult Parse(
        ReadOnlyMemory<byte> utf8Json,
        StratumNotifyLimits? limits = null)
    {
        limits ??= new StratumNotifyLimits();
        if (!AreValid(limits))
        {
            return Failure(StratumNotifyParseError.InvalidLimits);
        }
        try
        {
            var envelopeError = StratumJsonNotificationEnvelope.TryOpen(
                utf8Json,
                limits.MaxMessageBytes,
                limits.MaxJsonDepth,
                "mining.notify",
                out var document,
                out var parameters);
            if (envelopeError != StratumNotificationEnvelopeError.None)
            {
                return Failure(MapEnvelopeError(envelopeError));
            }

            using (document!)
            {
                if (parameters.GetArrayLength() != 9)
                {
                    return Failure(StratumNotifyParseError.InvalidParameters);
                }

                var jobIdElement = parameters[0];
                var previousHashElement = parameters[1];
                var coinbasePrefixElement = parameters[2];
                var coinbaseSuffixElement = parameters[3];
                var merkleBranchesElement = parameters[4];
                var versionElement = parameters[5];
                var compactBitsElement = parameters[6];
                var timestampElement = parameters[7];
                var cleanJobsElement = parameters[8];

                if (!StratumJsonNotificationEnvelope.TryGetString(jobIdElement, out var jobId) ||
                    jobId.Length == 0)
                {
                    return Failure(StratumNotifyParseError.InvalidJobId);
                }

                int jobIdByteCount;
                try
                {
                    jobIdByteCount = StrictUtf8.GetByteCount(jobId);
                }
                catch (EncoderFallbackException)
                {
                    return Failure(StratumNotifyParseError.InvalidJobId);
                }
                if (jobIdByteCount > limits.MaxJobIdBytes)
                {
                    return Failure(StratumNotifyParseError.JobIdTooLarge);
                }

                if (!StratumJsonNotificationEnvelope.TryGetString(previousHashElement, out var previousHash) ||
                    !StratumJsonNotificationEnvelope.IsHex(previousHash, 64) ||
                    !StratumJsonNotificationEnvelope.TryGetString(coinbasePrefixElement, out var coinbasePrefix) ||
                    !StratumJsonNotificationEnvelope.IsHex(coinbasePrefix) ||
                    !StratumJsonNotificationEnvelope.TryGetString(coinbaseSuffixElement, out var coinbaseSuffix) ||
                    !StratumJsonNotificationEnvelope.IsHex(coinbaseSuffix))
                {
                    return Failure(StratumNotifyParseError.InvalidHex);
                }

                var prefixBytes = coinbasePrefix.Length / 2;
                var suffixBytes = coinbaseSuffix.Length / 2;
                if (prefixBytes > limits.MaxCoinbaseBytes ||
                    suffixBytes > limits.MaxCoinbaseBytes - prefixBytes)
                {
                    return Failure(StratumNotifyParseError.CoinbaseTooLarge);
                }

                if (merkleBranchesElement.ValueKind != JsonValueKind.Array)
                {
                    return Failure(StratumNotifyParseError.InvalidParameters);
                }
                var branchCount = merkleBranchesElement.GetArrayLength();
                if (branchCount > limits.MaxMerkleBranches)
                {
                    return Failure(StratumNotifyParseError.TooManyMerkleBranches);
                }

                var branches = new List<string>(branchCount);
                foreach (var branchElement in merkleBranchesElement.EnumerateArray())
                {
                    if (!StratumJsonNotificationEnvelope.TryGetString(branchElement, out var branch) ||
                        !StratumJsonNotificationEnvelope.IsHex(branch, 64))
                    {
                        return Failure(StratumNotifyParseError.InvalidHex);
                    }
                    branches.Add(branch);
                }

                if (!StratumJsonNotificationEnvelope.TryParseUInt32(versionElement, out var version) ||
                    !StratumJsonNotificationEnvelope.TryParseUInt32(compactBitsElement, out var compactBits) ||
                    !StratumJsonNotificationEnvelope.TryParseUInt32(timestampElement, out var timestamp))
                {
                    return Failure(StratumNotifyParseError.InvalidInteger);
                }
                if (cleanJobsElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    return Failure(StratumNotifyParseError.InvalidCleanJobs);
                }

                var notification = new StratumNotify(
                    jobId,
                    previousHash,
                    coinbasePrefix,
                    coinbaseSuffix,
                    branches.AsReadOnly(),
                    version,
                    compactBits,
                    timestamp,
                    cleanJobsElement.GetBoolean());

                return new StratumNotifyParseResult(notification, StratumNotifyParseError.None);
            }
        }
        catch (JsonException)
        {
            return Failure(StratumNotifyParseError.InvalidJson);
        }
    }

    private static bool AreValid(StratumNotifyLimits limits) =>
        limits.MaxMessageBytes is > 0 and <= StratumNotifyLimits.AbsoluteMaxMessageBytes &&
        limits.MaxJsonDepth is > 0 and <= AbsoluteMaxJsonDepth &&
        limits.MaxJobIdBytes is > 0 and <= AbsoluteMaxJobIdBytes &&
        limits.MaxCoinbaseBytes is >= 0 and <= AbsoluteMaxCoinbaseBytes &&
        limits.MaxMerkleBranches is >= 0 and <= AbsoluteMaxMerkleBranches;

    private static StratumNotifyParseError MapEnvelopeError(StratumNotificationEnvelopeError error) =>
        error switch
        {
            StratumNotificationEnvelopeError.None => StratumNotifyParseError.None,
            StratumNotificationEnvelopeError.MessageTooLarge => StratumNotifyParseError.MessageTooLarge,
            StratumNotificationEnvelopeError.InvalidJson => StratumNotifyParseError.InvalidJson,
            StratumNotificationEnvelopeError.InvalidShape => StratumNotifyParseError.InvalidShape,
            StratumNotificationEnvelopeError.DuplicateProperty => StratumNotifyParseError.DuplicateProperty,
            StratumNotificationEnvelopeError.UnexpectedProperty => StratumNotifyParseError.UnexpectedProperty,
            StratumNotificationEnvelopeError.UnsupportedMethod => StratumNotifyParseError.UnsupportedMethod,
            _ => throw new ArgumentOutOfRangeException(nameof(error)),
        };

    private static StratumNotifyParseResult Failure(StratumNotifyParseError error) =>
        new(null, error);
}
