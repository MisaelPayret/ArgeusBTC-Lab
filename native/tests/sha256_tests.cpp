#include "argeus/bitcoin_work.h"
#include "argeus/sha256.h"

#include <algorithm>
#include <atomic>
#include <cstdint>
#include <iostream>
#include <mutex>
#include <stdexcept>
#include <string>
#include <thread>
#include <utility>
#include <vector>

namespace {

using argeus::crypto::Digest256;
using argeus::bitcoin::BlockHeader;
using argeus::bitcoin::CompactTargetError;
using argeus::bitcoin::JobValidationError;
using argeus::bitcoin::JobValidationLimits;
using argeus::bitcoin::NetworkTargetError;
using argeus::bitcoin::NonceRange;
using argeus::bitcoin::NonceRangeAllocator;
using argeus::bitcoin::MaxNonceSearchBatchSize;
using argeus::bitcoin::NonceWorkerJob;
using argeus::bitcoin::NonceWorkerResultError;
using argeus::bitcoin::StratumJobTemplate;
using argeus::bitcoin::Target256;

std::vector<std::uint8_t> fromHex(const std::string& value)
{
    std::vector<std::uint8_t> bytes;
    bytes.reserve(value.size() / 2);
    for (std::size_t i = 0; i < value.size(); i += 2)
    {
        bytes.push_back(static_cast<std::uint8_t>(std::stoul(value.substr(i, 2), nullptr, 16)));
    }
    return bytes;
}

Digest256 digestFromHex(const std::string& value)
{
    const auto bytes = fromHex(value);
    if (bytes.size() != Digest256{}.size())
    {
        throw std::runtime_error("Digest fixture must contain 32 bytes");
    }

    Digest256 digest{};
    std::copy(bytes.begin(), bytes.end(), digest.begin());
    return digest;
}

Target256 targetFromDigest(const Digest256& digest)
{
    Target256 target{};
    std::reverse_copy(digest.begin(), digest.end(), target.begin());
    return target;
}

void decrementTarget(Target256& target)
{
    for (auto byte = target.rbegin(); byte != target.rend(); ++byte)
    {
        if (*byte != 0)
        {
            --*byte;
            return;
        }
        *byte = 0xff;
    }
}

std::string toHex(const std::uint8_t* data, std::size_t size, bool reverse = false)
{
    static constexpr char digits[] = "0123456789abcdef";
    std::string result;
    result.reserve(size * 2);
    for (std::size_t i = 0; i < size; ++i)
    {
        const auto index = reverse ? size - i - 1 : i;
        result.push_back(digits[data[index] >> 4]);
        result.push_back(digits[data[index] & 0x0f]);
    }
    return result;
}

std::string toHex(const Digest256& digest, bool reverse = false)
{
    return toHex(digest.data(), digest.size(), reverse);
}

int failures = 0;

void expectEqual(const std::string& name, const std::string& actual, const std::string& expected)
{
    if (actual != expected)
    {
        std::cerr << "FAIL " << name << "\n  expected: " << expected << "\n  actual:   " << actual << '\n';
        ++failures;
    }
}

void expectTrue(const std::string& name, bool actual)
{
    if (!actual)
    {
        std::cerr << "FAIL " << name << '\n';
        ++failures;
    }
}

void testNistKnownAnswers()
{
    const std::vector<std::pair<std::string, std::string>> vectors{
        {"", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"},
        {"abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"},
        {"abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq",
         "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1"},
    };

    for (const auto& test : vectors)
    {
        const auto* data = reinterpret_cast<const std::uint8_t*>(test.first.data());
        expectEqual("SHA-256 NIST vector", toHex(argeus::crypto::sha256(data, test.first.size())), test.second);
    }
}

void testPaddingAndBlockBoundaries()
{
    const std::vector<std::pair<std::size_t, std::string>> vectors{
        {0, "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"},
        {1, "6e340b9cffb37a989ca544e6bb780a2c78901d3fb33738768511a30617afa01d"},
        {55, "463eb28e72f82e0a96c0a4cc53690c571281131f672aa229e0d45ae59b598b59"},
        {56, "da2ae4d6b36748f2a318f23e7ab1dfdf45acdc9d049bd80e59de82a60895f562"},
        {63, "29af2686fd53374a36b0846694cc342177e428d1647515f078784d69cdb9e488"},
        {64, "fdeab9acf3710362bd2658cdc9a29e8f9c757fcf9811603a8c447cd1d9151108"},
        {65, "4bfd2c8b6f1eec7a2afeb48b934ee4b2694182027e6d0fc075074f2fabb31781"},
        {119, "da18797ed7c3a777f0847f429724a2d8cd5138e6ed2895c3fa1a6d39d18f7ec6"},
        {120, "f52b23db1fbb6ded89ef42a23ce0c8922c45f25c50b568a93bf1c075420bbb7c"},
        {128, "471fb943aa23c511f6f72f8d1652d9c880cfa392ad80503120547703e56a2be5"},
    };

    for (const auto& test : vectors)
    {
        std::vector<std::uint8_t> input(test.first);
        for (std::size_t i = 0; i < input.size(); ++i)
        {
            input[i] = static_cast<std::uint8_t>(i);
        }
        expectEqual("SHA-256 padding boundary " + std::to_string(test.first),
                    toHex(argeus::crypto::sha256(input.data(), input.size())), test.second);
    }
}

void testDoubleHash()
{
    const std::string input = "abc";
    const auto* data = reinterpret_cast<const std::uint8_t*>(input.data());
    expectEqual("SHA-256d abc",
                toHex(argeus::crypto::sha256d(data, input.size())),
                "4f8b42c22dd3729b519ba6f68d2da7cc5b2d606d05daed5ad5128cc03e6c6358");
}

void testBitcoinGenesisHeader()
{
    const auto header = fromHex(
        "01000000"
        "0000000000000000000000000000000000000000000000000000000000000000"
        "3ba3edfd7a7b12b27ac72c3e67768f617fc81bc3888a51323a9fb8aa4b1e5e4a"
        "29ab5f49"
        "ffff001d"
        "1dac2b7c");

    expectEqual("Bitcoin genesis header length", std::to_string(header.size()), "80");
    const auto digest = argeus::crypto::sha256d(header.data(), header.size());
    expectEqual("Bitcoin genesis displayed block hash", toHex(digest, true),
                "000000000019d6689c085ae165831e934ff763ae46a2a6c172b3f1b60a8ce26f");
}

void testBitcoinHeaderSerialization()
{
    const BlockHeader header{
        0x01020304,
        digestFromHex("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f"),
        digestFromHex("202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f"),
        0x11223344,
        0x55667788,
        0x99aabbcc,
    };

    const auto bytes = argeus::bitcoin::serializeHeader(header);
    expectEqual("header integer fields serialize little-endian",
                toHex(bytes.data(), bytes.size()),
                "04030201"
                "000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f"
                "202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f"
                "44332211"
                "88776655"
                "ccbbaa99");
}

void testVersionRollingAppliesOnlyNegotiatedMask()
{
    const auto applied = argeus::bitcoin::applyVersionRolling(0xa000f00f, 0x00005000, 0x0000f000);
    expectTrue("version rolling accepts valid version bits", applied.hasValue());
    expectTrue("version rolling preserves fixed job bits", applied.version == 0xa000500f);

    const auto clears = argeus::bitcoin::applyVersionRolling(0xa000f00f, 0, 0x0000f000);
    expectTrue("version rolling can clear negotiated bits", clears.hasValue());
    expectTrue("version rolling clears only masked bits", clears.version == 0xa000000f);

    const auto fullMask = argeus::bitcoin::applyVersionRolling(0x12345678, 0x87654321, 0xffffffff);
    expectTrue("full version mask accepts all version bits", fullMask.hasValue());
    expectTrue("full version mask replaces the full version", fullMask.version == 0x87654321);

    const auto disallowed = argeus::bitcoin::applyVersionRolling(0xa000000f, 0x00015000, 0x0000f000);
    expectTrue("version rolling rejects bits outside the negotiated mask",
               disallowed.error == argeus::bitcoin::VersionRollingError::VersionBitsOutsideMask);
}

void testCoinbaseAssemblyAndMerkleBranches()
{
    const auto coinbase = argeus::bitcoin::assembleCoinbase(
        fromHex("01020304"), fromHex("aabb"), fromHex("ccddeeff"), fromHex("10203040"));
    expectEqual("coinbase fields concatenated in protocol order",
                toHex(coinbase.data(), coinbase.size()), "01020304aabbccddeeff10203040");
    const auto emptyFields = argeus::bitcoin::assembleCoinbase(
        fromHex("00ff"), {}, {}, fromHex("0080"));
    expectEqual("empty extranonces preserve surrounding binary bytes",
                toHex(emptyFields.data(), emptyFields.size()), "00ff0080");

    const auto txid = argeus::crypto::sha256d(coinbase.data(), coinbase.size());
    expectEqual("coinbase hash raw bytes", toHex(txid),
                "0ccd0547abe1ca9f9cb1e9feaa1188afee777128d8cc07ffdc644a55651b201a");

    const auto first = digestFromHex("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f");
    const auto second = digestFromHex("202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f");
    expectEqual("zero branches preserves the coinbase txid",
                toHex(argeus::bitcoin::foldCoinbaseMerkle(txid, {})), toHex(txid));
    expectEqual("one Merkle sibling is appended to the coinbase hash",
                toHex(argeus::bitcoin::foldCoinbaseMerkle(txid, {first})),
                "bd4887661fd956f699722c2da509be552e77ae552006e2841d697b35eba0aa62");
    expectEqual("Merkle siblings are folded in order",
                toHex(argeus::bitcoin::foldCoinbaseMerkle(txid, {first, second})),
                "00541ea2dd6e84381d4d669371f2b43d76b2e2e5b4651246e01e6fe3db5c3f30");
    expectTrue("reversing Merkle siblings changes the root",
               argeus::bitcoin::foldCoinbaseMerkle(txid, {second, first}) !=
               argeus::bitcoin::foldCoinbaseMerkle(txid, {first, second}));

    const auto changed = argeus::bitcoin::assembleCoinbase(
        fromHex("01020304"), fromHex("aabb"), fromHex("ccddeefe"), fromHex("10203040"));
    const auto changedTxid = argeus::crypto::sha256d(changed.data(), changed.size());
    expectTrue("a different extranonce changes the Merkle root",
               argeus::bitcoin::foldCoinbaseMerkle(changedTxid, {first, second}) !=
               argeus::bitcoin::foldCoinbaseMerkle(txid, {first, second}));
}

void testGenesisCoinbaseBuildsGenesisHeader()
{
    const auto coinbase = argeus::bitcoin::assembleCoinbase(
        fromHex("01000000"),
        fromHex("01"),
        fromHex("0000000000000000000000000000000000000000000000000000000000000000"),
        fromHex(
            "ffffffff4d04ffff001d0104455468652054696d65732030332f4a616e2f3230303920"
            "4368616e63656c6c6f72206f6e206272696e6b206f66207365636f6e64206261696c"
            "6f757420666f722062616e6b73ffffffff0100f2052a01000000434104678afdb0"
            "fe5548271967f1a67130b7105cd6a828e03909a67962e0ea1f61deb649f6bc3f4"
            "cef38c4f35504e51ec112de5c384df7ba0b8d578a4c702b6bf11d5fac00000000"));
    expectEqual("genesis coinbase length", std::to_string(coinbase.size()), "204");

    const auto txid = argeus::crypto::sha256d(coinbase.data(), coinbase.size());
    const auto root = argeus::bitcoin::foldCoinbaseMerkle(txid, {});
    expectEqual("genesis Merkle root is the coinbase txid", toHex(root),
                "3ba3edfd7a7b12b27ac72c3e67768f617fc81bc3888a51323a9fb8aa4b1e5e4a");
    const BlockHeader genesis{1, {}, root, 0x495fab29, 0x1d00ffff, 0x7c2bac1d};
    expectEqual("header built from genesis coinbase matches known block hash",
                toHex(argeus::bitcoin::hashHeader(genesis), true),
                "000000000019d6689c085ae165831e934ff763ae46a2a6c172b3f1b60a8ce26f");
}

void testGenesisHeaderSerializationAndTarget()
{
    const BlockHeader genesis{
        1,
        {},
        digestFromHex("3ba3edfd7a7b12b27ac72c3e67768f617fc81bc3888a51323a9fb8aa4b1e5e4a"),
        0x495fab29,
        0x1d00ffff,
        0x7c2bac1d,
    };

    const auto bytes = argeus::bitcoin::serializeHeader(genesis);
    expectEqual("genesis header serialization",
                toHex(bytes.data(), bytes.size()),
                "01000000"
                "0000000000000000000000000000000000000000000000000000000000000000"
                "3ba3edfd7a7b12b27ac72c3e67768f617fc81bc3888a51323a9fb8aa4b1e5e4a"
                "29ab5f49"
                "ffff001d"
                "1dac2b7c");

    const auto digest = argeus::bitcoin::hashHeader(genesis);
    expectEqual("genesis header hash", toHex(digest, true),
                "000000000019d6689c085ae165831e934ff763ae46a2a6c172b3f1b60a8ce26f");

    const auto decoded = argeus::bitcoin::decodeCompactTarget(genesis.compactBits);
    expectTrue("genesis compact target decodes", decoded.hasValue());
    expectEqual("genesis target byte order", toHex(decoded.value.data(), decoded.value.size()),
                "00000000ffff0000000000000000000000000000000000000000000000000000");
    expectTrue("genesis hash meets decoded target", argeus::bitcoin::meetsTarget(digest, decoded.value));
}

void testCompactTargetRejectsZeroNegativeAndOverflow()
{
    expectTrue("zero target rejected",
               argeus::bitcoin::decodeCompactTarget(0).error == CompactTargetError::Zero);
    expectTrue("negative target rejected",
               argeus::bitcoin::decodeCompactTarget(0x1d80ffff).error == CompactTargetError::Negative);
    expectTrue("oversized exponent rejected",
               argeus::bitcoin::decodeCompactTarget(0x23010000).error == CompactTargetError::Overflow);
    expectTrue("significant mantissa overflow rejected",
               argeus::bitcoin::decodeCompactTarget(0x21010000).error == CompactTargetError::Overflow);
    expectTrue("overflow just past the 256-bit boundary rejected",
               argeus::bitcoin::decodeCompactTarget(0x22000100).error == CompactTargetError::Overflow);

    const auto largest = argeus::bitcoin::decodeCompactTarget(0x220000ff);
    expectTrue("largest one-byte 256-bit target is accepted", largest.hasValue());
    expectEqual("largest one-byte target decodes at the high end",
                toHex(largest.value.data(), largest.value.size()),
                "ff" + std::string(62, '0'));

    const auto smallExponent = argeus::bitcoin::decodeCompactTarget(0x02008000);
    expectTrue("small compact exponent is accepted", smallExponent.hasValue());
    expectEqual("small compact exponent shifts the mantissa",
                toHex(smallExponent.value.data(), smallExponent.value.size()),
                std::string(62, '0') + "80");
}

void testHashTargetComparisonUsesBitcoinIntegerOrder()
{
    const auto displayHash = digestFromHex("000000000019d6689c085ae165831e934ff763ae46a2a6c172b3f1b60a8ce26f");
    Digest256 digest{};
    std::reverse_copy(displayHash.begin(), displayHash.end(), digest.begin());
    const Target256 equalTarget = displayHash;
    expectTrue("equal digest meets target",
               argeus::bitcoin::meetsTarget(digest, equalTarget));

    auto smallerTarget = equalTarget;
    for (auto i = smallerTarget.size(); i > 0; --i)
    {
        if (smallerTarget[i - 1]-- != 0)
        {
            break;
        }
    }
    expectTrue("digest above target is rejected",
               !argeus::bitcoin::meetsTarget(digest, smallerTarget));
}

void testNetworkTargetIsBoundedBySuppliedProofOfWorkLimit()
{
    const auto mainnetLimit = argeus::bitcoin::decodeCompactTarget(0x1d00ffff).value;
    const auto equal = argeus::bitcoin::validateNetworkTarget(0x1d00ffff, mainnetLimit);
    const auto easier = argeus::bitcoin::validateNetworkTarget(0x1c00ffff, mainnetLimit);
    const auto harderThanLimit = argeus::bitcoin::validateNetworkTarget(0x1d010000, mainnetLimit);

    expectTrue("target equal to network limit is accepted", equal.hasValue());
    expectTrue("easier target is within network limit", easier.hasValue());
    expectTrue("target above network limit is rejected",
               harderThanLimit.error == NetworkTargetError::AboveProofOfWorkLimit);
    expectTrue("malformed compact target is rejected",
               argeus::bitcoin::validateNetworkTarget(0x1d80ffff, mainnetLimit).error ==
               NetworkTargetError::InvalidCompact);
    expectTrue("zero proof-of-work limit is rejected",
               argeus::bitcoin::validateNetworkTarget(0x1d00ffff, {}).error ==
               NetworkTargetError::InvalidProofOfWorkLimit);
}

void testNonceRangesExhaustWithoutWrappingOrOverlap()
{
    NonceRangeAllocator allocator(5, 10);
    const auto first = allocator.allocate(4);
    const auto last = allocator.allocate(4);
    const auto exhausted = allocator.allocate(1);

    expectTrue("first nonce range starts at configured lower bound",
               first && first->firstInclusive == 5 && first->endExclusive == 9);
    expectTrue("last nonce range is clipped to configured upper bound",
               last && last->firstInclusive == 9 && last->endExclusive == 10);
    expectTrue("allocator reports exhaustion instead of wrapping", !exhausted);
}

void testNonceAllocatorIncludesFinal32BitNonceOnce()
{
    NonceRangeAllocator allocator(argeus::bitcoin::NonceSpaceSize - 1,
                                  argeus::bitcoin::NonceSpaceSize);
    const auto finalNonce = allocator.allocate(2);
    const auto exhausted = allocator.allocate(1);

    expectTrue("final nonce is represented without truncating the exclusive end",
               finalNonce && finalNonce->firstInclusive == 0xffffffffu &&
               finalNonce->endExclusive == argeus::bitcoin::NonceSpaceSize);
    expectTrue("nonce space does not wrap after 0xffffffff", !exhausted);
}

void testNonceRangeAllocatorRejectsInvalidRequests()
{
    bool zeroCountRejected = false;
    try
    {
        NonceRangeAllocator allocator;
        (void)allocator.allocate(0);
    }
    catch (const std::invalid_argument&)
    {
        zeroCountRejected = true;
    }
    expectTrue("zero-sized nonce range rejected", zeroCountRejected);

    bool invalidBoundsRejected = false;
    try
    {
        NonceRangeAllocator allocator(10, 5);
        (void)allocator;
    }
    catch (const std::invalid_argument&)
    {
        invalidBoundsRejected = true;
    }
    expectTrue("reversed nonce bounds rejected", invalidBoundsRejected);

    bool oversizedBoundsRejected = false;
    try
    {
        NonceRangeAllocator allocator(0, argeus::bitcoin::NonceSpaceSize + 1);
        (void)allocator;
    }
    catch (const std::invalid_argument&)
    {
        oversizedBoundsRejected = true;
    }
    expectTrue("bounds past the 32-bit nonce space rejected", oversizedBoundsRejected);
}

void testConcurrentNonceAllocationsAreDisjoint()
{
    NonceRangeAllocator allocator(0, 4000);
    std::mutex rangesMutex;
    std::vector<argeus::bitcoin::NonceRange> ranges;
    std::vector<std::thread> workers;
    for (int worker = 0; worker < 4; ++worker)
    {
        workers.emplace_back([&]
        {
            std::vector<argeus::bitcoin::NonceRange> local;
            for (int i = 0; i < 100; ++i)
            {
                if (auto range = allocator.allocate(10))
                {
                    local.push_back(*range);
                }
            }

            std::lock_guard<std::mutex> lock(rangesMutex);
            ranges.insert(ranges.end(), local.begin(), local.end());
        });
    }
    for (auto& worker : workers)
    {
        worker.join();
    }

    std::sort(ranges.begin(), ranges.end(), [](const auto& left, const auto& right)
    {
        return left.firstInclusive < right.firstInclusive;
    });

    bool contiguous = ranges.size() == 400;
    for (std::size_t i = 0; contiguous && i < ranges.size(); ++i)
    {
        contiguous = ranges[i].firstInclusive == i * 10 &&
                     ranges[i].endExclusive == (i + 1) * 10;
    }
    expectTrue("concurrent allocations cover disjoint nonce ranges", contiguous);
}

void testNonceSearchFindsCandidateAgainstExactTarget()
{
    BlockHeader header{
        1,
        {},
        digestFromHex("3ba3edfd7a7b12b27ac72c3e67768f617fc81bc3888a51323a9fb8aa4b1e5e4a"),
        1231006505,
        0x1d00ffff,
        0,
    };
    header.nonce = 2083236893;
    const auto expectedHash = argeus::bitcoin::hashHeader(header);
    const auto target = targetFromDigest(expectedHash);
    std::atomic_bool cancellation{false};

    const auto result = argeus::bitcoin::searchNonceRange(
        header,
        NonceRange{2083236893, 2083236894},
        target,
        1,
        cancellation);

    expectTrue("nonce search computes one hash", result.hashesComputed == 1);
    expectTrue("nonce search returns exact-target candidate",
               result.candidate && result.candidate->nonce == 2083236893 &&
               result.candidate->hash == expectedHash);
    expectTrue("nonce search reports exhausted single-item range", result.rangeExhausted);
    expectTrue("known genesis candidate remains correct", result.candidate &&
               toHex(result.candidate->hash, true) ==
               "000000000019d6689c085ae165831e934ff763ae46a2a6c172b3f1b60a8ce26f");
}

void testNonceSearchIsBoundedAndResumable()
{
    const BlockHeader header{
        1,
        {},
        digestFromHex("3ba3edfd7a7b12b27ac72c3e67768f617fc81bc3888a51323a9fb8aa4b1e5e4a"),
        1231006505,
        0x1d00ffff,
        0,
    };
    auto target = targetFromDigest(argeus::bitcoin::hashHeader(header));
    decrementTarget(target);
    std::atomic_bool cancellation{false};

    const auto result = argeus::bitcoin::searchNonceRange(
        header,
        NonceRange{0, 10},
        target,
        1,
        cancellation);

    expectTrue("nonce search does not exceed requested batch", result.hashesComputed == 1);
    expectTrue("nonce search returns the next untested nonce", result.nextNonce == 1);
    expectTrue("nonce search reports remaining range", !result.rangeExhausted);
    expectTrue("nonce below its hash target does not produce a candidate", !result.candidate);
}

void testNonceSearchContinuesAcrossBatchesWithoutSkippingGenesis()
{
    const BlockHeader header{
        1,
        {},
        digestFromHex("3ba3edfd7a7b12b27ac72c3e67768f617fc81bc3888a51323a9fb8aa4b1e5e4a"),
        1231006505,
        0x1d00ffff,
        42,
    };
    const auto target = digestFromHex("000000000019d6689c085ae165831e934ff763ae46a2a6c172b3f1b60a8ce26f");
    std::atomic_bool cancellation{false};

    const auto first = argeus::bitcoin::searchNonceRange(
        header, NonceRange{2083236891, 2083236894}, target, 2, cancellation);
    expectTrue("first batch stops before genesis and reports its cursor",
               first.hashesComputed == 2 && first.nextNonce == 2083236893 &&
               !first.candidate && !first.rangeExhausted);

    const auto second = argeus::bitcoin::searchNonceRange(
        header, NonceRange{static_cast<std::uint32_t>(first.nextNonce), 2083236894},
        target, 2, cancellation);
    expectTrue("continuation finds genesis exactly once and exhausts range",
               second.hashesComputed == 1 && second.nextNonce == 2083236894 &&
               second.rangeExhausted && second.candidate &&
               second.candidate->nonce == 2083236893 &&
               toHex(second.candidate->hash, true) ==
                   "000000000019d6689c085ae165831e934ff763ae46a2a6c172b3f1b60a8ce26f");
}

void testNonceSearchIncludesLastNonceWithoutWrapping()
{
    const BlockHeader header{
        1,
        {},
        digestFromHex("3ba3edfd7a7b12b27ac72c3e67768f617fc81bc3888a51323a9fb8aa4b1e5e4a"),
        1231006505,
        0x1d00ffff,
        0,
    };
    Target256 target{};
    target.fill(0xff);
    std::atomic_bool cancellation{false};

    const auto result = argeus::bitcoin::searchNonceRange(
        header, NonceRange{0xffffffffu, argeus::bitcoin::NonceSpaceSize}, target, 2, cancellation);
    expectTrue("last nonce is hashed once and cursor does not wrap",
               result.hashesComputed == 1 && result.nextNonce == argeus::bitcoin::NonceSpaceSize &&
               result.rangeExhausted && result.candidate && result.candidate->nonce == 0xffffffffu &&
               toHex(result.candidate->hash, true) ==
                   "3229b625f91af61e746485bf7ed64dc6a77b1b3439e6e147c0af1ca6ef03e942");
}

void testNonceSearchHonorsCancellationAndRejectsInvalidInputs()
{
    const BlockHeader header{};
    Target256 target{};
    target.fill(0xff);
    std::atomic_bool cancellation{true};
    const auto cancelled = argeus::bitcoin::searchNonceRange(
        header,
        NonceRange{0, 10},
        target,
        10,
        cancellation);
    expectTrue("pre-cancelled nonce search performs no work",
               cancelled.hashesComputed == 0 && cancelled.cancelled && cancelled.nextNonce == 0);

    const auto rejects = [&header](const NonceRange& range, std::uint64_t maxHashes, const Target256& searchTarget)
    {
        std::atomic_bool notCancelled{false};
        try
        {
            (void)argeus::bitcoin::searchNonceRange(header, range, searchTarget, maxHashes, notCancelled);
            return false;
        }
        catch (const std::invalid_argument&)
        {
            return true;
        }
    };

    expectTrue("nonce search rejects zero-sized batch", rejects(NonceRange{0, 1}, 0, target));
    expectTrue("nonce search rejects batches over the hard maximum",
               rejects(NonceRange{0, MaxNonceSearchBatchSize + 1}, MaxNonceSearchBatchSize + 1, target));
    expectTrue("nonce search rejects reversed ranges", rejects(NonceRange{1, 0}, 1, target));
    expectTrue("nonce search rejects out-of-space ranges",
               rejects(NonceRange{0, argeus::bitcoin::NonceSpaceSize + 1}, 1, target));
    expectTrue("nonce search rejects zero target", rejects(NonceRange{0, 1}, 1, Target256{}));
}

void testNonceWorkerJobContractBindsAndVerifiesResults()
{
    BlockHeader header{
        1,
        {},
        digestFromHex("3ba3edfd7a7b12b27ac72c3e67768f617fc81bc3888a51323a9fb8aa4b1e5e4a"),
        1231006505,
        0x1d00ffff,
        0,
    };
    header.nonce = 2083236893;
    const auto expectedHash = argeus::bitcoin::hashHeader(header);
    NonceWorkerJob job{
        42,
        header,
        NonceRange{2083236893, 2083236894},
        targetFromDigest(expectedHash),
        1,
    };
    std::atomic_bool cancellation{false};

    const auto result = argeus::bitcoin::executeNonceWorkerJob(job, cancellation);
    expectTrue("worker result preserves the job generation and assigned range",
               result.generationId == job.generationId &&
               result.assignedRange.firstInclusive == job.nonceRange.firstInclusive &&
               result.assignedRange.endExclusive == job.nonceRange.endExclusive);
    expectTrue("worker result carries a verifiable candidate",
               result.search.candidate && result.search.candidate->nonce == 2083236893 &&
               result.search.candidate->hash == expectedHash &&
               argeus::bitcoin::validateNonceWorkerResult(job, result) ==
                   NonceWorkerResultError::None);

    auto wrongGeneration = result;
    ++wrongGeneration.generationId;
    expectTrue("worker result for a stale generation is rejected",
               argeus::bitcoin::validateNonceWorkerResult(job, wrongGeneration) ==
                   NonceWorkerResultError::GenerationMismatch);

    auto wrongRange = result;
    ++wrongRange.assignedRange.endExclusive;
    expectTrue("worker result for a different nonce range is rejected",
               argeus::bitcoin::validateNonceWorkerResult(job, wrongRange) ==
                   NonceWorkerResultError::RangeMismatch);

    auto forgedCandidate = result;
    forgedCandidate.search.candidate->hash[0] ^= 0x01;
    expectTrue("worker result with a forged candidate digest is rejected",
               argeus::bitcoin::validateNonceWorkerResult(job, forgedCandidate) ==
                   NonceWorkerResultError::CandidateHashMismatch);

    auto candidateOutsideTarget = job;
    decrementTarget(candidateOutsideTarget.target);
    expectTrue("worker result candidate must meet the assigned target",
               argeus::bitcoin::validateNonceWorkerResult(job, result) ==
                   NonceWorkerResultError::None &&
               argeus::bitcoin::validateNonceWorkerResult(candidateOutsideTarget, result) ==
                   NonceWorkerResultError::CandidateDoesNotMeetTarget);

    auto wrongCandidatePosition = result;
    --wrongCandidatePosition.search.candidate->nonce;
    expectTrue("worker result candidate must match its reported cursor",
               argeus::bitcoin::validateNonceWorkerResult(job, wrongCandidatePosition) ==
                   NonceWorkerResultError::CandidatePositionMismatch);

    auto invalidCursor = result;
    --invalidCursor.search.nextNonce;
    expectTrue("worker result with a cursor inconsistent with its count is rejected",
               argeus::bitcoin::validateNonceWorkerResult(job, invalidCursor) ==
                   NonceWorkerResultError::InvalidCursor);

    auto incompleteResult = result;
    incompleteResult.search.candidate.reset();
    incompleteResult.search.hashesComputed = 0;
    incompleteResult.search.nextNonce = job.nonceRange.firstInclusive;
    incompleteResult.search.rangeExhausted = false;
    expectTrue("worker result cannot silently stop before completing its batch",
               argeus::bitcoin::validateNonceWorkerResult(job, incompleteResult) ==
                   NonceWorkerResultError::IncompleteBatch);

    BlockHeader noCandidateHeader = header;
    noCandidateHeader.nonce = 0;
    auto lastNoCandidateHeader = noCandidateHeader;
    lastNoCandidateHeader.nonce = 1;
    const auto firstNoCandidateHash = argeus::bitcoin::hashHeader(noCandidateHeader);
    const auto lastNoCandidateHash = argeus::bitcoin::hashHeader(lastNoCandidateHeader);
    auto noCandidateTarget = targetFromDigest(firstNoCandidateHash);
    const auto lastCandidateTarget = targetFromDigest(lastNoCandidateHash);
    if (std::lexicographical_compare(
            lastCandidateTarget.begin(), lastCandidateTarget.end(),
            noCandidateTarget.begin(), noCandidateTarget.end()))
    {
        noCandidateTarget = lastCandidateTarget;
    }
    decrementTarget(noCandidateTarget);
    auto noCandidateJob = job;
    noCandidateJob.header = noCandidateHeader;
    noCandidateJob.nonceRange = NonceRange{0, 2};
    noCandidateJob.target = noCandidateTarget;
    noCandidateJob.maxHashes = 2;
    const auto completeBatch = argeus::bitcoin::executeNonceWorkerJob(noCandidateJob, cancellation);
    expectTrue("worker returns no candidate below both tested hashes",
               !completeBatch.search.candidate);
    expectTrue("worker completes the requested no-candidate batch",
               completeBatch.search.hashesComputed == 2 &&
               completeBatch.search.nextNonce == 2 &&
               completeBatch.search.rangeExhausted);
    expectTrue("complete no-candidate batch passes contract validation",
               argeus::bitcoin::validateNonceWorkerResult(noCandidateJob, completeBatch) ==
                   NonceWorkerResultError::None);

    std::atomic_bool preCancelled{true};
    const auto cancelledBatch = argeus::bitcoin::executeNonceWorkerJob(noCandidateJob, preCancelled);
    expectTrue("cancelled batch returns a consistent partial cursor",
               cancelledBatch.search.cancelled &&
               cancelledBatch.search.hashesComputed == 0 &&
               argeus::bitcoin::validateNonceWorkerResult(noCandidateJob, cancelledBatch) ==
                   NonceWorkerResultError::None);

    auto invalidGeneration = job;
    invalidGeneration.generationId = 0;
    expectTrue("worker rejects jobs without a generation",
               argeus::bitcoin::validateNonceWorkerResult(invalidGeneration, result) ==
                   NonceWorkerResultError::InvalidJob);

    auto unboundedJob = job;
    unboundedJob.maxHashes = MaxNonceSearchBatchSize + 1;
    bool rejected = false;
    try
    {
        (void)argeus::bitcoin::executeNonceWorkerJob(unboundedJob, cancellation);
    }
    catch (const std::invalid_argument&)
    {
        rejected = true;
    }
    expectTrue("worker contract rejects an unbounded batch", rejected);
}

StratumJobTemplate validJobTemplate()
{
    StratumJobTemplate job;
    job.jobId = "job-1";
    job.version = 0x20000000;
    job.coinbasePrefix = {0x01, 0x02};
    job.extranonce1 = {0xaa, 0xbb};
    job.extranonce2Size = 4;
    job.coinbaseSuffix = {0xff};
    job.merkleBranches = {
        digestFromHex("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f"),
    };
    job.timestamp = 0x65000000;
    job.compactBits = 0x1d00ffff;
    job.shareTarget = argeus::bitcoin::decodeCompactTarget(0x1d00ffff).value;
    job.cleanJobs = true;
    return job;
}

JobValidationLimits validJobLimits()
{
    return {256, 1024, 32, 32, 32};
}

void testJobTemplateValidationAcceptsBoundedSnapshot()
{
    const auto proofOfWorkLimit = argeus::bitcoin::decodeCompactTarget(0x1d00ffff).value;
    const auto result = argeus::bitcoin::validateJobTemplate(
        validJobTemplate(), proofOfWorkLimit, validJobLimits());

    expectTrue("bounded job snapshot is accepted", result.hasValue());
    expectEqual("validated job retains its network target",
                toHex(result.networkTarget.data(), result.networkTarget.size()),
                toHex(proofOfWorkLimit.data(), proofOfWorkLimit.size()));
}

void testJobTemplateValidationRejectsInvalidFieldsAndResourceLimits()
{
    const auto proofOfWorkLimit = argeus::bitcoin::decodeCompactTarget(0x1d00ffff).value;
    const auto limits = validJobLimits();

    auto emptyJobId = validJobTemplate();
    emptyJobId.jobId.clear();
    expectTrue("empty job ID rejected",
               argeus::bitcoin::validateJobTemplate(emptyJobId, proofOfWorkLimit, limits).error ==
               JobValidationError::EmptyJobId);

    auto longJobId = validJobTemplate();
    auto shortIdLimit = limits;
    shortIdLimit.maxJobIdBytes = 2;
    expectTrue("oversized job ID rejected",
               argeus::bitcoin::validateJobTemplate(longJobId, proofOfWorkLimit, shortIdLimit).error ==
               JobValidationError::JobIdTooLarge);

    auto largeExtranonce1 = validJobTemplate();
    largeExtranonce1.extranonce1.resize(33);
    expectTrue("oversized extranonce1 rejected",
               argeus::bitcoin::validateJobTemplate(largeExtranonce1, proofOfWorkLimit, limits).error ==
               JobValidationError::Extranonce1TooLarge);

    auto largeExtranonce2 = validJobTemplate();
    largeExtranonce2.extranonce2Size = 33;
    expectTrue("oversized extranonce2 rejected",
               argeus::bitcoin::validateJobTemplate(largeExtranonce2, proofOfWorkLimit, limits).error ==
               JobValidationError::Extranonce2TooLarge);

    auto tooManyBranches = validJobTemplate();
    auto noBranchesLimit = limits;
    noBranchesLimit.maxMerkleBranches = 0;
    expectTrue("too many Merkle branches rejected",
               argeus::bitcoin::validateJobTemplate(tooManyBranches, proofOfWorkLimit, noBranchesLimit).error ==
               JobValidationError::TooManyMerkleBranches);

    auto oversizedCoinbase = validJobTemplate();
    auto smallCoinbaseLimit = limits;
    smallCoinbaseLimit.maxCoinbaseBytes = 8;
    expectTrue("aggregate coinbase size rejected",
               argeus::bitcoin::validateJobTemplate(oversizedCoinbase, proofOfWorkLimit, smallCoinbaseLimit).error ==
               JobValidationError::CoinbaseTooLarge);

    auto invalidBits = validJobTemplate();
    invalidBits.compactBits = 0x1d80ffff;
    expectTrue("invalid network target rejected",
               argeus::bitcoin::validateJobTemplate(invalidBits, proofOfWorkLimit, limits).error ==
               JobValidationError::InvalidNetworkTarget);

    auto zeroShareTarget = validJobTemplate();
    zeroShareTarget.shareTarget = {};
    expectTrue("zero share target rejected",
               argeus::bitcoin::validateJobTemplate(zeroShareTarget, proofOfWorkLimit, limits).error ==
               JobValidationError::ZeroShareTarget);

    auto invalidLimits = limits;
    invalidLimits.maxJobIdBytes = 0;
    expectTrue("invalid validation policy rejected",
               argeus::bitcoin::validateJobTemplate(validJobTemplate(), proofOfWorkLimit, invalidLimits).error ==
               JobValidationError::InvalidLimits);
}

void testRejectsNullNonEmptyInput()
{
    try
    {
        (void)argeus::crypto::sha256(nullptr, 1);
        std::cerr << "FAIL null input should throw\n";
        ++failures;
    }
    catch (const std::invalid_argument&)
    {
    }
}

} // namespace

int main()
{
    testNistKnownAnswers();
    testPaddingAndBlockBoundaries();
    testDoubleHash();
    testBitcoinGenesisHeader();
    testBitcoinHeaderSerialization();
    testVersionRollingAppliesOnlyNegotiatedMask();
    testCoinbaseAssemblyAndMerkleBranches();
    testGenesisCoinbaseBuildsGenesisHeader();
    testGenesisHeaderSerializationAndTarget();
    testCompactTargetRejectsZeroNegativeAndOverflow();
    testHashTargetComparisonUsesBitcoinIntegerOrder();
    testNetworkTargetIsBoundedBySuppliedProofOfWorkLimit();
    testNonceRangesExhaustWithoutWrappingOrOverlap();
    testNonceAllocatorIncludesFinal32BitNonceOnce();
    testNonceRangeAllocatorRejectsInvalidRequests();
    testConcurrentNonceAllocationsAreDisjoint();
    testNonceSearchFindsCandidateAgainstExactTarget();
    testNonceSearchIsBoundedAndResumable();
    testNonceSearchContinuesAcrossBatchesWithoutSkippingGenesis();
    testNonceSearchIncludesLastNonceWithoutWrapping();
    testNonceSearchHonorsCancellationAndRejectsInvalidInputs();
    testNonceWorkerJobContractBindsAndVerifiesResults();
    testJobTemplateValidationAcceptsBoundedSnapshot();
    testJobTemplateValidationRejectsInvalidFieldsAndResourceLimits();
    testRejectsNullNonEmptyInput();

    if (failures != 0)
    {
        std::cerr << failures << " test assertion(s) failed\n";
        return 1;
    }

    std::cout << "All native core tests passed\n";
    return 0;
}
