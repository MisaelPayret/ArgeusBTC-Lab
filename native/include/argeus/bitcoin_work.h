#pragma once

#include "argeus/sha256.h"

#include <array>
#include <atomic>
#include <cstddef>
#include <cstdint>
#include <mutex>
#include <optional>
#include <string>
#include <vector>

namespace argeus::bitcoin {

// Target bytes are a big-endian unsigned integer.
using Target256 = std::array<std::uint8_t, 32>;
using SerializedHeader = std::array<std::uint8_t, 80>;

struct BlockHeader {
    std::uint32_t version;
    crypto::Digest256 previousBlockHash;
    crypto::Digest256 merkleRoot;
    std::uint32_t timestamp;
    std::uint32_t compactBits;
    std::uint32_t nonce;
};

enum class VersionRollingError {
    None,
    VersionBitsOutsideMask,
};

struct VersionRollingResult {
    std::uint32_t version{};
    VersionRollingError error{VersionRollingError::VersionBitsOutsideMask};

    [[nodiscard]] bool hasValue() const noexcept { return error == VersionRollingError::None; }
};

enum class CompactTargetError {
    None,
    Zero,
    Negative,
    Overflow,
};

struct CompactTargetResult {
    Target256 value{};
    CompactTargetError error{CompactTargetError::Zero};

    [[nodiscard]] bool hasValue() const noexcept { return error == CompactTargetError::None; }
};

enum class NetworkTargetError {
    None,
    InvalidCompact,
    InvalidProofOfWorkLimit,
    AboveProofOfWorkLimit,
};

struct NetworkTargetResult {
    Target256 value{};
    NetworkTargetError error{NetworkTargetError::InvalidCompact};

    [[nodiscard]] bool hasValue() const noexcept { return error == NetworkTargetError::None; }
};

inline constexpr std::uint64_t NonceSpaceSize = std::uint64_t{1} << 32;

struct NonceRange {
    std::uint32_t firstInclusive;
    std::uint64_t endExclusive;
};

struct NonceCandidate {
    std::uint32_t nonce;
    crypto::Digest256 hash;
};

struct NonceSearchResult {
    std::uint64_t hashesComputed{};
    std::uint64_t nextNonce{};
    std::optional<NonceCandidate> candidate;
    bool rangeExhausted{};
    bool cancelled{};
};

inline constexpr std::uint64_t MaxNonceSearchBatchSize = 4096;

struct NonceWorkerJob {
    std::uint64_t generationId{};
    BlockHeader header{};
    NonceRange nonceRange{};
    Target256 target{};
    std::uint64_t maxHashes{};
};

struct NonceWorkerResult {
    std::uint64_t generationId{};
    NonceRange assignedRange{};
    NonceSearchResult search{};
};

enum class NonceWorkerResultError {
    None,
    InvalidJob,
    GenerationMismatch,
    RangeMismatch,
    InvalidHashCount,
    InvalidCursor,
    ExhaustionMismatch,
    InvalidCancellation,
    IncompleteBatch,
    CandidatePositionMismatch,
    CandidateHashMismatch,
    CandidateDoesNotMeetTarget,
};

[[nodiscard]] NonceWorkerResult executeNonceWorkerJob(
    const NonceWorkerJob& job,
    const std::atomic_bool& cancellation);
[[nodiscard]] NonceWorkerResultError validateNonceWorkerResult(
    const NonceWorkerJob& job,
    const NonceWorkerResult& result);

struct StratumJobTemplate {
    std::string jobId;
    std::uint32_t version{};
    crypto::Digest256 previousBlockHash{};
    std::vector<std::uint8_t> coinbasePrefix;
    std::vector<std::uint8_t> extranonce1;
    std::size_t extranonce2Size{};
    std::vector<std::uint8_t> coinbaseSuffix;
    std::vector<crypto::Digest256> merkleBranches;
    std::uint32_t timestamp{};
    std::uint32_t compactBits{};
    Target256 shareTarget{};
    bool cleanJobs{};
};

struct JobValidationLimits {
    std::size_t maxJobIdBytes;
    std::size_t maxCoinbaseBytes;
    std::size_t maxMerkleBranches;
    std::size_t maxExtranonce1Bytes;
    std::size_t maxExtranonce2Bytes;
};

enum class JobValidationError {
    None,
    InvalidLimits,
    EmptyJobId,
    JobIdTooLarge,
    CoinbaseTooLarge,
    EmptyCoinbase,
    TooManyMerkleBranches,
    Extranonce1TooLarge,
    Extranonce2TooLarge,
    InvalidNetworkTarget,
    ZeroShareTarget,
};

struct JobValidationResult {
    Target256 networkTarget{};
    JobValidationError error{JobValidationError::InvalidLimits};

    [[nodiscard]] bool hasValue() const noexcept { return error == JobValidationError::None; }
};

class NonceRangeAllocator {
public:
    explicit NonceRangeAllocator(
        std::uint64_t firstInclusive = 0,
        std::uint64_t endExclusive = NonceSpaceSize);

    [[nodiscard]] std::optional<NonceRange> allocate(std::uint64_t count);

private:
    std::mutex mutex_;
    std::uint64_t next_;
    std::uint64_t end_;
};

// Searches a bounded portion of a validated immutable header snapshot.
[[nodiscard]] NonceSearchResult searchNonceRange(
    const BlockHeader& header,
    const NonceRange& range,
    const Target256& target,
    std::uint64_t maxHashes,
    const std::atomic_bool& cancellation);

// Hash fields are supplied in their serialized header byte order; integers are serialized little-endian.
SerializedHeader serializeHeader(const BlockHeader& header);
crypto::Digest256 hashHeader(const BlockHeader& header);

// Applies BIP 310 version bits; callers must supply the latest successfully negotiated server mask.
[[nodiscard]] VersionRollingResult applyVersionRolling(
    std::uint32_t jobVersion,
    std::uint32_t versionBits,
    std::uint32_t serverMask) noexcept;

// Assemble raw transaction bytes; callers must supply non-witness serialization for a txid.
std::vector<std::uint8_t> assembleCoinbase(
    const std::vector<std::uint8_t>& prefix,
    const std::vector<std::uint8_t>& extranonce1,
    const std::vector<std::uint8_t>& extranonce2,
    const std::vector<std::uint8_t>& suffix);

// Txid and siblings are raw SHA-256d bytes in header/wire order, not display hex order.
crypto::Digest256 foldCoinbaseMerkle(
    const crypto::Digest256& coinbaseTxid,
    const std::vector<crypto::Digest256>& siblings);

// Decodes the compact unsigned target, but does not apply a chain-specific proof-of-work limit.
[[nodiscard]] CompactTargetResult decodeCompactTarget(std::uint32_t compact) noexcept;
[[nodiscard]] NetworkTargetResult validateNetworkTarget(
    std::uint32_t compact,
    const Target256& proofOfWorkLimit) noexcept;
[[nodiscard]] JobValidationResult validateJobTemplate(
    const StratumJobTemplate& job,
    const Target256& proofOfWorkLimit,
    const JobValidationLimits& limits) noexcept;
bool meetsTarget(const crypto::Digest256& digest, const Target256& target) noexcept;

} // namespace argeus::bitcoin
