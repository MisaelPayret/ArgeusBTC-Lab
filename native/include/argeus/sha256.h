#pragma once

#include <array>
#include <cstddef>
#include <cstdint>

namespace argeus::crypto {

using Digest256 = std::array<std::uint8_t, 32>;

// Digest bytes use the standard SHA-256 output order, not Bitcoin display order.
Digest256 sha256(const std::uint8_t* data, std::size_t size);
Digest256 sha256d(const std::uint8_t* data, std::size_t size);

} // namespace argeus::crypto
