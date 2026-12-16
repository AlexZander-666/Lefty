#pragma once

#include <windows.h>
#include <atomic>
#include <functional>
#include <stop_token>
#include <string>
#include <vector>

namespace lefty::media {
// Call on an MTA worker. Pixels are tightly packed, top-down BGRA8.
struct Frame {
    std::vector<unsigned char> bgra;
    int width{}, height{};
};

struct Source {
    HMONITOR monitor{};
    HWND window{};
    RECT crop{}; // Physical pixels relative to the capture source. All zeros = full.
};

HRESULT ocr(const std::vector<unsigned char>& bgra, int width, int height,
            std::wstring& result, std::stop_token stop) noexcept;
HRESULT ocr(const std::vector<unsigned char>& bgra, int width, int height,
            std::wstring& result, std::stop_token stop, bool english) noexcept;
HRESULT table(const std::vector<unsigned char>& bgra, int width, int height,
              std::wstring& result, std::stop_token stop, bool english) noexcept;
HRESULT qr(const Frame& image, std::wstring& result, std::stop_token stop) noexcept;
HRESULT capture(Source source, Frame& out, std::stop_token stop) noexcept;
// A single free-threaded capture session. The UI feeds back queue
// pressure and stitching cost without blocking the capture thread.
HRESULT scroll(Source source, const std::function<void(Frame&&)>& onFrame,
               std::stop_token stop,const std::atomic_uint* cadenceMs=nullptr) noexcept;

enum class Audio { Silent, System, Microphone, Both };
struct Device { std::wstring id, label; };
struct Recording {
    std::wstring systemId, microphoneId;
    unsigned maxSeconds{}; // Zero = 600 for MP4, 30 for animations.
};
// system=true lists playback endpoints for loopback, false lists microphones.
HRESULT devices(bool system, std::vector<Device>& out) noexcept;
// 16 kHz mono PCM16. The microphone opens only upon an explicit request.
HRESULT microphone(std::vector<short>& pcm, const std::atomic_bool& finish,
                   std::stop_token stop, unsigned maxSeconds = 60,
                   const std::wstring& deviceId = {}) noexcept;

// Never overwrite a file. Setting finish saves, requesting stop discards.
// MP4 uses H.264 with even dimensions. GIF/APNG/WebP are silent at 12 fps.
HRESULT record(Source source, const std::wstring& newPath, unsigned fps,
               const std::atomic_bool& finish, std::stop_token stop, Audio audio = Audio::Silent,
               const std::atomic_bool* paused = nullptr, const Recording* settings = nullptr) noexcept;
}
