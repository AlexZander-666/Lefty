#pragma once
#include <algorithm>
#include <cstdint>
#include <span>
#include <vector>

namespace lefty::media::detail {
inline void appendVoice(std::vector<short>& pcm, const short* packet, unsigned frames, size_t limit) {
    if (pcm.size() >= limit) return;
    const size_t count = std::min<size_t>(frames, limit - pcm.size());
    if (packet) pcm.insert(pcm.end(), packet, packet + count);
    else pcm.insert(pcm.end(), count, short{});
}

// A bounded timeline for one endpoint. System loopback often sends nothing at
// all while idle. Leave gaps silent instead of shifting later audio forward.
class Timeline {
    static constexpr int64_t capacity = 48000 * 2;
    std::vector<short> data = std::vector<short>(size_t(capacity * 2));
    int64_t cursor{};

public:
    bool push(int64_t start, const short* pcm, unsigned frames) {
        if (start >= cursor + capacity || frames > capacity || start + frames > cursor + capacity)
            return false;
        for (unsigned i = 0; i < frames; ++i) {
            if (start + i < cursor) continue;
            const size_t offset = size_t((start + i) % capacity) * 2;
            data[offset] = pcm ? pcm[i * 2] : 0;
            data[offset + 1] = pcm ? pcm[i * 2 + 1] : 0;
        }
        return true;
    }

    void read(std::span<short> output, bool mix) {
        for (size_t i = 0; i < output.size(); ++i) {
            short& value = data[(size_t(cursor * 2) + i) % data.size()];
            output[i] = mix ? short((int(output[i]) + value) / 2) : value;
            value = 0;
        }
        cursor += int64_t(output.size() / 2);
    }

    void discardFrom(int64_t end) {
        for (int64_t i = std::max(cursor, end); i < cursor + capacity; ++i) {
            const size_t offset = size_t(i % capacity) * 2;
            data[offset] = data[offset + 1] = 0;
        }
    }
};
}
