#pragma once

#include "media.h"
#include <functional>
#include <span>

namespace lefty::media::detail {
inline constexpr HRESULT cancelled = HRESULT_FROM_WIN32(ERROR_CANCELLED);
// Return S_OK for a frame, S_FALSE for EOF or a failure HRESULT.
using SupplyFrame = std::function<HRESULT(std::span<unsigned char>, int64_t&, int64_t&)>;
HRESULT encode(const std::wstring& path, int width, int height, unsigned fps,
               const SupplyFrame& next, std::stop_token stop) noexcept;
HRESULT animate(const std::wstring& path, int width, int height,
                const SupplyFrame& next, std::stop_token stop) noexcept;

// 48 kHz, stereo, 16-bit interleaved PCM. Position is in stereo sample frames.
using SupplyAudio = std::function<HRESULT(std::span<short>, int64_t)>;
HRESULT encodeAv(const std::wstring& path, int width, int height, unsigned fps,
                 const SupplyFrame& next, const SupplyAudio& audio, std::stop_token stop) noexcept;
using SuspendAudio = std::function<void(bool, int64_t)>;
using LiveFrame = std::function<HRESULT(std::span<unsigned char>, int64_t&, int64_t&, const SuspendAudio&)>;
HRESULT recordAv(const std::wstring& path, int width, int height, unsigned fps,
                 const LiveFrame& next, Audio audio, std::stop_token stop, const Recording& settings) noexcept;
}
