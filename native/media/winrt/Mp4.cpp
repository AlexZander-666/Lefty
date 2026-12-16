#define NOMINMAX
#include <windows.h>
#include <shlwapi.h>
#include <shcore.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Media.Core.h>
#include <winrt/Windows.Media.Editing.h>
#include <winrt/Windows.Media.MediaProperties.h>
#include <winrt/Windows.Media.Transcoding.h>
#include <winrt/Windows.Storage.h>
#include <winrt/Windows.Storage.FileProperties.h>
#include <winrt/Windows.Storage.Streams.h>
#include <algorithm>
#include <memory>
#include <mutex>
#include <vector>

using namespace winrt::Windows::Foundation;
using namespace winrt::Windows::Media::Core;
using namespace winrt::Windows::Media::Editing;
using namespace winrt::Windows::Media::MediaProperties;
using namespace winrt::Windows::Media::Transcoding;
using namespace winrt::Windows::Storage::Streams;

namespace {
    struct Worker {
        Worker() { winrt::init_apartment(); }
        ~Worker() { winrt::uninit_apartment(); }
    };

    // Stop normally ends the source. Only the separate watchdog cancels WinRT.
    template<typename T>
    auto finish(T const& operation, HANDLE abort) {
        auto done = std::make_shared<winrt::handle>(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        if (!*done) winrt::throw_last_error();
        operation.Completed([done](auto const&, auto) { SetEvent(done->get()); });
        HANDLE events[] = { done->get(), abort };
        if (WaitForMultipleObjects(2, events, FALSE, INFINITE) != WAIT_OBJECT_0) {
            operation.Cancel();
            WaitForSingleObject(done->get(), INFINITE);
            throw winrt::hresult_canceled();
        }
        return operation.GetResults();
    }

    // Callback is valid only while EncodeMp4 is on the managed stack. A late
    // request can retain the gate but cannot reach the delegate after detach.
    using Supply = int (*)(uint8_t*, int, int64_t*, int64_t*);
    struct Frames {
        std::mutex gate, pool;
        Supply supply = nullptr;
        std::vector<Buffer> free;
        bool failed = false;
    };
    struct Detach {
        std::shared_ptr<Frames> state;
        ~Detach() {
            std::lock_guard lock(state->gate);
            state->supply = nullptr;
        }
    };

    void request(std::shared_ptr<Frames> const& state, uint32_t bytes,
                 MediaStreamSource const& source, MediaStreamSourceSampleRequestedEventArgs const& args) noexcept {
        try {
            Buffer pixels{ nullptr };
            {
                std::lock_guard lock(state->pool);
                if (!state->free.empty()) {
                    pixels = std::move(state->free.back());
                    state->free.pop_back();
                }
            }
            if (!pixels) pixels = Buffer(bytes);
            pixels.Length(bytes);
            int64_t start = 0, duration = 0;
            int result;
            {
                std::lock_guard lock(state->gate);
                result = state->supply && !state->failed ?
                    state->supply(pixels.data(), static_cast<int>(bytes), &start, &duration) : 0;
            }
            if (result < 0) throw winrt::hresult_error(E_FAIL);
            if (!result) { args.Request().Sample(nullptr); return; }
            auto sample = MediaStreamSample::CreateFromBuffer(pixels, TimeSpan{ start });
            sample.Duration(TimeSpan{ duration });
            sample.Processed([state, pixels](auto const&, auto const&) {
                std::lock_guard lock(state->pool);
                if (state->free.size() < 4) state->free.push_back(pixels);
            });
            args.Request().Sample(sample);
        } catch (...) {
            { std::lock_guard lock(state->gate); state->failed = true; }
            try { source.NotifyError(MediaStreamSourceErrorStatus::Other); } catch (...) {}
        }
    }
}

// The caller removes a failed staging file only if this call created it.
extern "C" __declspec(dllexport) int EncodeMp4(wchar_t const* path, uint32_t w, uint32_t h,
    uint32_t fps, Supply supply, HANDLE abort, int* created) noexcept {
    if (!created || !path || !supply || !abort || !fps || !w || !h || uint64_t(w)*h > 9100000) return E_INVALIDARG;
    *created = 0;
    try {
        Worker worker;
        winrt::com_ptr<IStream> file;
        winrt::check_hresult(SHCreateStreamOnFileEx(path, STGM_READWRITE | STGM_SHARE_EXCLUSIVE | STGM_FAILIFTHERE,
            FILE_ATTRIBUTE_NORMAL, TRUE, nullptr, file.put()));
        *created = 1;
        IRandomAccessStream stream{ nullptr };
        winrt::check_hresult(CreateRandomAccessStreamOverStream(file.get(), BSOS_DEFAULT,
            winrt::guid_of<IRandomAccessStream>(), winrt::put_abi(stream)));
        auto input = VideoEncodingProperties::CreateUncompressed(MediaEncodingSubtypes::Bgra8(), w, h);
        input.FrameRate().Numerator(fps);
        input.FrameRate().Denominator(1);
        MediaStreamSource source{ VideoStreamDescriptor{ input } };
        source.BufferTime(TimeSpan{});
        source.CanSeek(false);
        auto profile = MediaEncodingProfile::CreateMp4(VideoEncodingQuality::HD1080p);
        profile.Audio(nullptr);
        auto video = profile.Video();
        video.Width(w);
        video.Height(h);
        video.FrameRate().Numerator(fps);
        video.FrameRate().Denominator(1);
        video.Bitrate(std::clamp(w*h*5, 500000u, 40000000u));
        auto state = std::make_shared<Frames>();
        state->free.reserve(4);
        state->supply = supply;
        Detach detach{ state };
        source.Starting([](auto const&, auto const& args) { args.Request().SetActualStartPosition(TimeSpan{}); });
        source.SampleRequested([state, bytes = w*h*4](auto const& sender, auto const& args) {
            request(state, bytes, sender, args);
        });
        MediaTranscoder encoder;
        auto job = finish(encoder.PrepareMediaStreamSourceTranscodeAsync(source, stream, profile), abort);
        if (!job.CanTranscode()) return E_FAIL;
        finish(job.TranscodeAsync(), abort);
        auto length = stream.Size();
        stream.Close();
        std::lock_guard lock(state->gate);
        return !state->failed && length ? S_OK : E_FAIL;
    } catch (...) { return winrt::to_hresult(); }
}

// Synthetic self-tests use the same Windows decoder and nearest-frame thumbnails.
extern "C" __declspec(dllexport) int InspectMp4(wchar_t const* path, uint32_t* width,
    uint32_t* height, int64_t* duration, int64_t ticks, uint8_t* image, uint32_t capacity) noexcept {
    try {
        Worker worker;
        auto file = winrt::Windows::Storage::StorageFile::GetFileFromPathAsync(path).get();
        auto info = file.Properties().GetVideoPropertiesAsync().get();
        *width = info.Width();
        *height = info.Height();
        *duration = info.Duration().count();
        if (ticks == -2) *duration = MediaClip::CreateFromFileAsync(file).get().OriginalDuration().count();
        if (ticks < 0) return 0;
        MediaComposition movie;
        movie.Clips().Append(MediaClip::CreateFromFileAsync(file).get());
        auto frame = movie.GetThumbnailAsync(TimeSpan{ ticks }, 320, 180, VideoFramePrecision::NearestFrame).get();
        if (!image || !frame.Size() || frame.Size() > capacity) return E_FAIL;
        auto size = static_cast<uint32_t>(frame.Size());
        Buffer buffer(size);
        auto data = frame.ReadAsync(buffer, size, InputStreamOptions::None).get();
        if (data.Length() != size) return E_FAIL;
        memcpy(image, data.data(), size);
        frame.Close();
        movie.Clips().Clear();
        return static_cast<int>(size);
    } catch (...) { return winrt::to_hresult(); }
}
