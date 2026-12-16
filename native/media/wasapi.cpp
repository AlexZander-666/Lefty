#include "bridge.h"
#include "pcm.h"
#include <mmdeviceapi.h>
#include <initguid.h>
#include <functiondiscoverykeys_devpkey.h>
#include <audioclient.h>
#include <winrt/base.h>
#include <chrono>
#include <memory>
#include <thread>

#pragma comment(lib, "ole32.lib")

namespace lefty::media {
namespace {
using winrt::check_hresult;
using namespace std::chrono_literals;

// WASAPI packet timestamps are QPC time converted to 100-nanosecond units.
int64_t nowTicks() noexcept {
    LARGE_INTEGER counter{}, frequency{};
    QueryPerformanceCounter(&counter);
    QueryPerformanceFrequency(&frequency);
    auto seconds = counter.QuadPart / frequency.QuadPart;
    auto ticks = counter.QuadPart % frequency.QuadPart;
    return seconds * 10000000 + ticks * 10000000 / frequency.QuadPart;
}

class Endpoint {
    winrt::com_ptr<IAudioClient> client;
    winrt::com_ptr<IAudioCaptureClient> captureClient;
    bool running{};

public:
    Endpoint(bool loopback, WORD channels, DWORD rate, const std::wstring& requested) {
        winrt::com_ptr<IMMDeviceEnumerator> devices;
        check_hresult(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr,
                                        CLSCTX_INPROC_SERVER, IID_PPV_ARGS(devices.put())));
        winrt::com_ptr<IMMDevice> device;
        const auto direction = loopback ? eRender : eCapture;
        if (requested.empty()) {
            check_hresult(devices->GetDefaultAudioEndpoint(direction, eConsole, device.put()));
        } else {
            // An explicitly selected endpoint must never silently fall back.
            if (requested.find(L'\0') != requested.npos) throw winrt::hresult_invalid_argument();
            check_hresult(devices->GetDevice(requested.c_str(), device.put()));
            EDataFlow actual{};
            check_hresult(device.as<IMMEndpoint>()->GetDataFlow(&actual));
            if (actual != direction) throw winrt::hresult_invalid_argument();
        }
        check_hresult(device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, client.put_void()));
        WAVEFORMATEX format{};
        format.wFormatTag = WAVE_FORMAT_PCM;
        format.nChannels = channels;
        format.nSamplesPerSec = rate;
        format.wBitsPerSample = 16;
        format.nBlockAlign = WORD(channels * 2);
        format.nAvgBytesPerSec = format.nBlockAlign * rate;
        DWORD flags = AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
        if (loopback) flags |= AUDCLNT_STREAMFLAGS_LOOPBACK;
        check_hresult(client->Initialize(AUDCLNT_SHAREMODE_SHARED, flags, 20000000, 0, &format, nullptr));
        check_hresult(client->GetService(IID_PPV_ARGS(captureClient.put())));
    }
    ~Endpoint() { stop(); }
    void start() {
        check_hresult(client->Start());
        running = true;
    }
    void stop() noexcept {
        if (running) client->Stop();
        running = false;
    }
    void reset() { check_hresult(client->Reset()); }
    template<class Fn>
    void drain(Fn&& consume) {
        for (;;) {
            UINT32 count{};
            check_hresult(captureClient->GetNextPacketSize(&count));
            if (!count) break;
            BYTE* bytes{};
            DWORD flags{};
            UINT64 stamp{};
            HRESULT hr = captureClient->GetBuffer(&bytes, &count, &flags, nullptr, &stamp);
            if (hr == AUDCLNT_S_BUFFER_EMPTY) break;
            check_hresult(hr);
            try {
                if (flags & AUDCLNT_BUFFERFLAGS_SILENT) bytes = nullptr;
                if (flags & AUDCLNT_BUFFERFLAGS_TIMESTAMP_ERROR) stamp = 0;
                consume(reinterpret_cast<const short*>(bytes), count, int64_t(stamp));
            } catch (...) {
                captureClient->ReleaseBuffer(count);
                throw;
            }
            check_hresult(captureClient->ReleaseBuffer(count));
        }
    }
};

struct Track {
    Endpoint endpoint;
    detail::Timeline samples;
    Track(bool loopback, const std::wstring& id) : endpoint(loopback, 2, 48000, id) {}

    void drain(int64_t origin) {
        endpoint.drain([&](const short* data, unsigned count, int64_t stamp) {
            int64_t start = stamp ? (stamp - origin) * 48 / 10000 :
                (nowTicks() - origin) * 48 / 10000 - count;
            if (!samples.push(start, data, count))
                throw winrt::hresult_error(HRESULT_FROM_WIN32(ERROR_BUFFER_OVERFLOW));
        });
    }
    void pause(int64_t origin, int64_t end) {
        endpoint.stop();
        drain(origin);
        endpoint.reset();
        samples.discardFrom(end * 48 / 10000);
    }
    void fill(int64_t origin, std::span<short> output, bool mix) {
        drain(origin);
        samples.read(output, mix);
    }
};
}

HRESULT devices(bool system, std::vector<Device>& out) noexcept {
    out.clear();
    try {
        winrt::com_ptr<IMMDeviceEnumerator> enumerator;
        check_hresult(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr,
                                        CLSCTX_INPROC_SERVER, IID_PPV_ARGS(enumerator.put())));
        winrt::com_ptr<IMMDeviceCollection> items;
        check_hresult(enumerator->EnumAudioEndpoints(system ? eRender : eCapture, DEVICE_STATE_ACTIVE, items.put()));
        UINT count{};
        check_hresult(items->GetCount(&count));
        std::vector<Device> choices;
        for (UINT i = 0; i < count; ++i) {
            winrt::com_ptr<IMMDevice> item;
            winrt::com_ptr<IPropertyStore> properties;
            if (FAILED(items->Item(i, item.put())) || FAILED(item->OpenPropertyStore(STGM_READ, properties.put()))) continue;
            LPWSTR name{};
            if (FAILED(item->GetId(&name)) || !name) continue;
            std::unique_ptr<wchar_t, decltype(&CoTaskMemFree)> id(name, CoTaskMemFree);
            struct Label {
                PROPVARIANT value{};
                ~Label() { PropVariantClear(&value); }
            } label;
            if (SUCCEEDED(properties->GetValue(PKEY_Device_FriendlyName, &label.value)) &&
                label.value.vt == VT_LPWSTR && label.value.pwszVal)
                choices.push_back({id.get(), label.value.pwszVal});
        }
        out = std::move(choices);
        return out.empty() ? S_FALSE : S_OK;
    } catch (...) { return winrt::to_hresult(); }
}

HRESULT microphone(std::vector<short>& pcm, const std::atomic_bool& finish,
                   std::stop_token stop, unsigned maxSeconds, const std::wstring& deviceId) noexcept {
    pcm.clear();
    if (stop.stop_requested() || finish.load()) return detail::cancelled;
    if (!maxSeconds || maxSeconds > 600) return E_INVALIDARG;
    try {
        using Clock = std::chrono::steady_clock;
        const unsigned limit = 16000 * maxSeconds;
        std::vector<short> buffer;
        buffer.reserve(limit);
        Endpoint mic(false, 1, 16000, deviceId);
        if (stop.stop_requested() || finish.load()) return detail::cancelled;
        mic.start();
        const auto deadline = Clock::now() + std::chrono::seconds(maxSeconds);
        while (!stop.stop_requested()) {
            bool ending = finish.load() || Clock::now() >= deadline;
            if (ending) mic.stop();
            mic.drain([&](const short* data, unsigned count, int64_t) {
                detail::appendVoice(buffer, data, count, limit);
            });
            if (ending || buffer.size() >= limit) break;
            std::this_thread::sleep_for(10ms);
        }
        if (stop.stop_requested()) return detail::cancelled;
        if (buffer.empty()) return HRESULT_FROM_WIN32(ERROR_NO_DATA);
        pcm = std::move(buffer);
        return S_OK;
    } catch (...) { return winrt::to_hresult(); }
}

HRESULT detail::recordAv(const std::wstring& path, int width, int height, unsigned fps,
                         const LiveFrame& next, Audio audio, std::stop_token stop,
                         const Recording& settings) noexcept {
    if (stop.stop_requested()) return cancelled;
    try {
        std::unique_ptr<Track> system, mic;
        int64_t origin{};
        SuspendAudio suspend = [&](bool pause, int64_t nextFrame) {
            if (pause) {
                if (system) system->pause(origin, nextFrame);
                if (mic) mic->pause(origin, nextFrame);
            } else {
                if (system) system->endpoint.start();
                if (mic) mic->endpoint.start();
                origin = nowTicks() - nextFrame;
            }
        };
        auto video = [&](std::span<unsigned char> dst, int64_t& start, int64_t& duration) {
            if (!origin) {
                if (audio == Audio::System || audio == Audio::Both)
                    system = std::make_unique<Track>(true, settings.systemId);
                if (audio == Audio::Microphone || audio == Audio::Both)
                    mic = std::make_unique<Track>(false, settings.microphoneId);
                if (!system && !mic) return E_INVALIDARG;
                if (stop.stop_requested()) return cancelled;
                if (system) system->endpoint.start();
                if (mic) mic->endpoint.start();
                origin = nowTicks();
            }
            HRESULT hr = next(dst, start, duration, suspend);
            if (hr != S_OK) {
                if (system) system->endpoint.stop();
                if (mic) mic->endpoint.stop();
            }
            return hr;
        };
        auto samples = [&](std::span<short> output, int64_t) {
            if (system) system->fill(origin, output, false);
            if (mic) mic->fill(origin, output, bool(system));
            return S_OK;
        };
        return encodeAv(path, width, height, fps, video, samples, stop);
    } catch (...) { return winrt::to_hresult(); }
}
}
