#pragma once
#include "../media/media.h"
#include <cstddef>

namespace lefty::core {
enum class Stitch { Added, Same, Retry, Limit };
// Per capture, never shared. Retain only geometry and a fingerprint of the
// discarded overlap, without keeping a second BGRA viewport alive.
struct StitchState {
    double fraction = 0;
    int width{}, height{}, total{}, seam{}, contentTop{};
    std::size_t prefix{};
    bool tracked{};
};
Stitch stitch(media::Frame& full, const media::Frame& next, StitchState& state) noexcept;
Stitch stitch(media::Frame& full, const media::Frame& next) noexcept;
}
