#pragma once
#include "bridge.h"
#include <chrono>
#include <thread>

namespace lefty::media::detail {
// Both encoders use the same frame clock. Pause duration is excluded from
// the video timeline and audio resumes at the next video sample boundary.
class FrameClock {
    using Clock = std::chrono::steady_clock;
    using Tick = std::chrono::duration<int64_t, std::ratio<1, 10000000>>;
    Clock::time_point origin{};
    int64_t index{};
    const unsigned fps;
    const unsigned maxSeconds;

public:
    explicit FrameClock(unsigned rate, unsigned limit = 600) : fps(rate), maxSeconds(limit) {}

    template<class Suspend>
    HRESULT wait(const std::atomic_bool& finish, const std::atomic_bool* paused,
                 std::stop_token stop, int64_t& start, int64_t& duration, Suspend suspend) {
        using namespace std::chrono_literals;
        if (!index) origin = Clock::now();
        start = index * 10000000 / fps;
        duration = (index + 1) * 10000000 / fps - start;
        for (;;) {
            if (stop.stop_requested()) return cancelled;
            if (finish.load() || index >= int64_t(maxSeconds) * fps ||
                Clock::now() - origin >= std::chrono::seconds(maxSeconds)) return S_FALSE;
            if (paused && paused->load()) {
                suspend(true, start);
                while (paused->load()) {
                    if (stop.stop_requested()) return cancelled;
                    if (finish.load()) return S_FALSE;
                    std::this_thread::sleep_for(10ms);
                }
                if (stop.stop_requested()) return cancelled;
                if (finish.load()) return S_FALSE;
                suspend(false, start);
                origin = Clock::now() - Tick(start);
                continue;
            }
            const auto due = origin + Tick(start);
            if (Clock::now() >= due) break;
            std::this_thread::sleep_until((std::min)(due, Clock::now() + 10ms));
        }
        ++index;
        return S_OK;
    }
};
}
