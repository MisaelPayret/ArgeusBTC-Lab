#include "argeus/bitcoin_work.h"

#include <algorithm>
#include <stdexcept>

namespace argeus::bitcoin {
namespace {

void writeLittleEndian32(std::uint32_t value, std::uint8_t* bytes)
{
    bytes[0] = static_cast<std::uint8_t>(value);
    bytes[1] = static_cast<std::uint8_t>(value >> 8);
    bytes[2] = static_cast<std::uint8_t>(value >> 16);
    bytes[3] = static_cast<std::uint8_t>(value >> 24);
}

bool isValidNonceWorkerJob(const NonceWorkerJob& job)
{
    return job.generationId != 0 &&
           static_cast<std::uint64_t>(job.nonceRange.firstInclusive) < job.nonceRange.endExclusive &&
           job.nonceRange.endExclusive <= NonceSpaceSize &&
           job.maxHashes > 0 &&
           job.maxHashes <= MaxNonceSearchBatchSize &&
           !std::all_of(job.target.begin(), job.target.end(), [](std::uint8_t byte) { return byte == 0; });
}

} // namespace

SerializedHeader serializeHeader(const BlockHeader& header)
{
    SerializedHeader bytes{};
    writeLittleEndian32(header.version, bytes.data());
    std::copy(header.previousBlockHash.begin(), header.previousBlockHash.end(), bytes.begin() + 4);
    std::copy(header.merkleRoot.begin(), header.merkleRoot.end(), bytes.begin() + 36);
    writeLittleEndian32(header.timestamp, bytes.data() + 68);
    writeLittleEndian32(header.compactBits, bytes.data() + 72);
    writeLittleEndian32(header.nonce, bytes.data() + 76);
    return bytes;
}

crypto::Digest256 hashHeader(const BlockHeader& header)
{
    const auto bytes = serializeHeader(header);
    return crypto::sha256d(bytes.data(), bytes.size());
}

VersionRollingResult applyVersionRolling(
    std::uint32_t jobVersion,
    std::uint32_t versionBits,
    std::uint32_t serverMask) noexcept
{
    if ((versionBits & ~serverMask) != 0)
    {
        return {0, VersionRollingError::VersionBitsOutsideMask};
    }

    const auto version = (jobVersion & ~serverMask) | (versionBits & serverMask);
    return {version, VersionRollingError::None};
}

std::vector<std::uint8_t> assembleCoinbase(
    const std::vector<std::uint8_t>& prefix,
    const std::vector<std::uint8_t>& extranonce1,
    const std::vector<std::uint8_t>& extranonce2,
    const std::vector<std::uint8_t>& suffix)
{
    auto result = prefix;
    result.insert(result.end(), extranonce1.begin(), extranonce1.end());
    result.insert(result.end(), extranonce2.begin(), extranonce2.end());
    result.insert(result.end(), suffix.begin(), suffix.end());
    return result;
}

crypto::Digest256 foldCoinbaseMerkle(
    const crypto::Digest256& coinbaseTxid,
    const std::vector<crypto::Digest256>& siblings)
{
    auto current = coinbaseTxid;
    std::array<std::uint8_t, 64> pair{};
    for (const auto& sibling : siblings)
    {
        std::copy(current.begin(), current.end(), pair.begin());
        std::copy(sibling.begin(), sibling.end(), pair.begin() + current.size());
        current = crypto::sha256d(pair.data(), pair.size());
    }
    return current;
}

NonceRangeAllocator::NonceRangeAllocator(std::uint64_t firstInclusive, std::uint64_t endExclusive)
    : next_(firstInclusive), end_(endExclusive)
{
    if (firstInclusive > endExclusive || endExclusive > NonceSpaceSize)
    {
        throw std::invalid_argument("Nonce range bounds must fit the 32-bit nonce space");
    }
}

std::optional<NonceRange> NonceRangeAllocator::allocate(std::uint64_t count)
{
    if (count == 0)
    {
        throw std::invalid_argument("Nonce range size must be greater than zero");
    }

    std::lock_guard<std::mutex> lock(mutex_);
    if (next_ == end_)
    {
        return std::nullopt;
    }

    const auto allocated = std::min(count, end_ - next_);
    const NonceRange range{static_cast<std::uint32_t>(next_), next_ + allocated};
    next_ += allocated;
    return range;
}

NonceSearchResult searchNonceRange(
    const BlockHeader& header,
    const NonceRange& range,
    const Target256& target,
    std::uint64_t maxHashes,
    const std::atomic_bool& cancellation)
{
    const auto first = static_cast<std::uint64_t>(range.firstInclusive);
    if (range.endExclusive > NonceSpaceSize || first > range.endExclusive)
    {
        throw std::invalid_argument("Nonce search range must fit the 32-bit nonce space");
    }
    if (maxHashes == 0 || maxHashes > MaxNonceSearchBatchSize)
    {
        throw std::invalid_argument("Nonce search batch must be between 1 and the configured maximum");
    }
    if (std::all_of(target.begin(), target.end(), [](std::uint8_t byte) { return byte == 0; }))
    {
        throw std::invalid_argument("Nonce search target must be non-zero");
    }

    NonceSearchResult result{};
    result.nextNonce = first;
    const auto batchEnd = std::min(range.endExclusive, first + maxHashes);
    auto candidateHeader = header;
    while (result.nextNonce < batchEnd)
    {
        if (cancellation.load(std::memory_order_relaxed))
        {
            result.cancelled = true;
            break;
        }

        candidateHeader.nonce = static_cast<std::uint32_t>(result.nextNonce);
        const auto hash = hashHeader(candidateHeader);
        ++result.hashesComputed;
        ++result.nextNonce;
        if (meetsTarget(hash, target))
        {
            result.candidate = NonceCandidate{candidateHeader.nonce, hash};
            break;
        }
    }

    result.rangeExhausted = result.nextNonce == range.endExclusive;
    return result;
}

NonceWorkerResult executeNonceWorkerJob(
    const NonceWorkerJob& job,
    const std::atomic_bool& cancellation)
{
    if (!isValidNonceWorkerJob(job))
    {
        throw std::invalid_argument("Nonce worker job is invalid or exceeds configured bounds");
    }

    return {
        job.generationId,
        job.nonceRange,
        searchNonceRange(job.header, job.nonceRange, job.target, job.maxHashes, cancellation),
    };
}

NonceWorkerResultError validateNonceWorkerResult(
    const NonceWorkerJob& job,
    const NonceWorkerResult& result)
{
    if (!isValidNonceWorkerJob(job))
    {
        return NonceWorkerResultError::InvalidJob;
    }

    if (result.generationId != job.generationId)
    {
        return NonceWorkerResultError::GenerationMismatch;
    }

    if (result.assignedRange.firstInclusive != job.nonceRange.firstInclusive ||
        result.assignedRange.endExclusive != job.nonceRange.endExclusive)
    {
        return NonceWorkerResultError::RangeMismatch;
    }

    const auto first = static_cast<std::uint64_t>(job.nonceRange.firstInclusive);
    const auto rangeLength = job.nonceRange.endExclusive - first;
    const auto batchEnd = std::min(job.nonceRange.endExclusive, first + job.maxHashes);
    if (result.search.hashesComputed > job.maxHashes ||
        result.search.hashesComputed > rangeLength)
    {
        return NonceWorkerResultError::InvalidHashCount;
    }

    if (result.search.nextNonce < first ||
        result.search.nextNonce > batchEnd ||
        result.search.nextNonce - first != result.search.hashesComputed)
    {
        return NonceWorkerResultError::InvalidCursor;
    }

    if (result.search.rangeExhausted !=
        (result.search.nextNonce == job.nonceRange.endExclusive))
    {
        return NonceWorkerResultError::ExhaustionMismatch;
    }

    if (result.search.cancelled &&
        (result.search.candidate || result.search.nextNonce == batchEnd))
    {
        return NonceWorkerResultError::InvalidCancellation;
    }

    if (!result.search.candidate &&
        !result.search.cancelled &&
        result.search.nextNonce != batchEnd)
    {
        return NonceWorkerResultError::IncompleteBatch;
    }

    if (result.search.candidate)
    {
        const auto& candidate = *result.search.candidate;
        if (result.search.hashesComputed == 0 ||
            candidate.nonce < job.nonceRange.firstInclusive ||
            static_cast<std::uint64_t>(candidate.nonce) + 1 != result.search.nextNonce)
        {
            return NonceWorkerResultError::CandidatePositionMismatch;
        }

        auto candidateHeader = job.header;
        candidateHeader.nonce = candidate.nonce;
        if (hashHeader(candidateHeader) != candidate.hash)
        {
            return NonceWorkerResultError::CandidateHashMismatch;
        }

        if (!meetsTarget(candidate.hash, job.target))
        {
            return NonceWorkerResultError::CandidateDoesNotMeetTarget;
        }
    }

    return NonceWorkerResultError::None;
}

CompactTargetResult decodeCompactTarget(std::uint32_t compact) noexcept
{
    const auto exponent = static_cast<unsigned int>(compact >> 24);
    const auto mantissa = compact & 0x007fffff;
    const auto negative = (compact & 0x00800000) != 0;

    if (mantissa == 0)
    {
        return {{}, CompactTargetError::Zero};
    }

    if (negative)
    {
        return {{}, CompactTargetError::Negative};
    }

    const auto overflow = exponent > 34 ||
                          (mantissa > 0xff && exponent > 33) ||
                          (mantissa > 0xffff && exponent > 32);
    if (overflow)
    {
        return {{}, CompactTargetError::Overflow};
    }

    Target256 target{};
    if (exponent <= 3)
    {
        const auto value = mantissa >> (8 * (3 - exponent));
        for (unsigned int i = 0; i < exponent; ++i)
        {
            target[target.size() - i - 1] = static_cast<std::uint8_t>(value >> (i * 8));
        }
    }
    else
    {
        const auto shiftBytes = exponent - 3;
        for (unsigned int i = 0; i < 3; ++i)
        {
            const auto byte = static_cast<std::uint8_t>(mantissa >> (i * 8));
            if (byte == 0)
            {
                continue;
            }

            const auto index = static_cast<int>(target.size()) - 1 -
                               static_cast<int>(shiftBytes) - static_cast<int>(i);
            if (index < 0)
            {
                return {{}, CompactTargetError::Overflow};
            }
            target[static_cast<std::size_t>(index)] = byte;
        }
    }

    if (std::all_of(target.begin(), target.end(), [](std::uint8_t byte) { return byte == 0; }))
    {
        return {{}, CompactTargetError::Zero};
    }

    return {target, CompactTargetError::None};
}

NetworkTargetResult validateNetworkTarget(
    std::uint32_t compact,
    const Target256& proofOfWorkLimit) noexcept
{
    if (std::all_of(proofOfWorkLimit.begin(), proofOfWorkLimit.end(),
                    [](std::uint8_t byte) { return byte == 0; }))
    {
        return {{}, NetworkTargetError::InvalidProofOfWorkLimit};
    }

    const auto decoded = decodeCompactTarget(compact);
    if (!decoded.hasValue())
    {
        return {{}, NetworkTargetError::InvalidCompact};
    }

    for (std::size_t i = 0; i < decoded.value.size(); ++i)
    {
        if (decoded.value[i] > proofOfWorkLimit[i])
        {
            return {{}, NetworkTargetError::AboveProofOfWorkLimit};
        }
        if (decoded.value[i] < proofOfWorkLimit[i])
        {
            break;
        }
    }

    return {decoded.value, NetworkTargetError::None};
}

JobValidationResult validateJobTemplate(
    const StratumJobTemplate& job,
    const Target256& proofOfWorkLimit,
    const JobValidationLimits& limits) noexcept
{
    if (limits.maxJobIdBytes == 0 || limits.maxCoinbaseBytes == 0)
    {
        return {{}, JobValidationError::InvalidLimits};
    }

    if (job.jobId.empty())
    {
        return {{}, JobValidationError::EmptyJobId};
    }
    if (job.jobId.size() > limits.maxJobIdBytes)
    {
        return {{}, JobValidationError::JobIdTooLarge};
    }
    if (job.extranonce1.size() > limits.maxExtranonce1Bytes)
    {
        return {{}, JobValidationError::Extranonce1TooLarge};
    }
    if (job.extranonce2Size > limits.maxExtranonce2Bytes)
    {
        return {{}, JobValidationError::Extranonce2TooLarge};
    }
    if (job.merkleBranches.size() > limits.maxMerkleBranches)
    {
        return {{}, JobValidationError::TooManyMerkleBranches};
    }

    auto coinbaseSize = job.coinbasePrefix.size();
    if (coinbaseSize > limits.maxCoinbaseBytes)
    {
        return {{}, JobValidationError::CoinbaseTooLarge};
    }

    const auto addCoinbasePart = [&coinbaseSize, &limits](std::size_t partSize)
    {
        if (partSize > limits.maxCoinbaseBytes - coinbaseSize)
        {
            return false;
        }
        coinbaseSize += partSize;
        return true;
    };

    if (!addCoinbasePart(job.extranonce1.size()) ||
        !addCoinbasePart(job.extranonce2Size) ||
        !addCoinbasePart(job.coinbaseSuffix.size()))
    {
        return {{}, JobValidationError::CoinbaseTooLarge};
    }
    if (coinbaseSize == 0)
    {
        return {{}, JobValidationError::EmptyCoinbase};
    }

    const auto networkTarget = validateNetworkTarget(job.compactBits, proofOfWorkLimit);
    if (!networkTarget.hasValue())
    {
        return {{}, JobValidationError::InvalidNetworkTarget};
    }

    if (std::all_of(job.shareTarget.begin(), job.shareTarget.end(),
                    [](std::uint8_t byte) { return byte == 0; }))
    {
        return {{}, JobValidationError::ZeroShareTarget};
    }

    return {networkTarget.value, JobValidationError::None};
}

bool meetsTarget(const crypto::Digest256& digest, const Target256& target) noexcept
{
    for (std::size_t i = 0; i < target.size(); ++i)
    {
        const auto hashByte = digest[digest.size() - i - 1];
        if (hashByte < target[i])
        {
            return true;
        }
        if (hashByte > target[i])
        {
            return false;
        }
    }
    return true;
}

} // namespace argeus::bitcoin
