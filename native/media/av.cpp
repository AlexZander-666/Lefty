#include "bridge.h"
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <winrt/base.h>
#include <algorithm>
#include <array>

#pragma comment(lib, "mfplat.lib")
#pragma comment(lib, "mfreadwrite.lib")
#pragma comment(lib, "mfuuid.lib")

namespace lefty::media::detail {
namespace {
using winrt::check_hresult;
using winrt::com_ptr;

// On Windows N the optional media pack can be absent. Keep the text editor
// available and report that condition only when audio recording is requested.
struct MediaRuntime {
    MediaRuntime() {
        for (const auto* library : { L"mfplat.dll", L"mfreadwrite.dll" }) {
            auto module = LoadLibraryExW(library, nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
            if (!module) winrt::throw_last_error();
            FreeLibrary(module);
        }
        check_hresult(MFStartup(MF_VERSION));
    }
    ~MediaRuntime() { MFShutdown(); }
};

com_ptr<IMFMediaType> format(GUID major, GUID subtype) {
    com_ptr<IMFMediaType> type;
    check_hresult(MFCreateMediaType(type.put()));
    check_hresult(type->SetGUID(MF_MT_MAJOR_TYPE, major));
    check_hresult(type->SetGUID(MF_MT_SUBTYPE, subtype));
    return type;
}

DWORD createVideo(IMFSinkWriter* writer, unsigned w, unsigned h, unsigned fps) {
    auto output = format(MFMediaType_Video, MFVideoFormat_H264);
    auto input = format(MFMediaType_Video, MFVideoFormat_RGB32);
    for (auto* type : { output.get(), input.get() }) {
        check_hresult(type->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive));
        check_hresult(MFSetAttributeSize(type, MF_MT_FRAME_SIZE, w, h));
        check_hresult(MFSetAttributeRatio(type, MF_MT_FRAME_RATE, fps, 1));
        check_hresult(MFSetAttributeRatio(type, MF_MT_PIXEL_ASPECT_RATIO, 1, 1));
    }
    check_hresult(output->SetUINT32(MF_MT_AVG_BITRATE, std::clamp(w * h * 5, 500000u, 40000000u)));
    check_hresult(input->SetUINT32(MF_MT_DEFAULT_STRIDE, w * 4));
    DWORD stream{};
    check_hresult(writer->AddStream(output.get(), &stream));
    check_hresult(writer->SetInputMediaType(stream, input.get(), nullptr));
    return stream;
}

DWORD createAudio(IMFSinkWriter* writer) {
    auto output = format(MFMediaType_Audio, MFAudioFormat_AAC);
    auto input = format(MFMediaType_Audio, MFAudioFormat_PCM);
    for (auto* type : { output.get(), input.get() }) {
        check_hresult(type->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, 2));
        check_hresult(type->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, 16));
        check_hresult(type->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, 48000));
    }
    check_hresult(output->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 16000));
    check_hresult(output->SetUINT32(MF_MT_AAC_PAYLOAD_TYPE, 0));
    check_hresult(input->SetUINT32(MF_MT_AUDIO_BLOCK_ALIGNMENT, 4));
    check_hresult(input->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 192000));
    DWORD stream{};
    check_hresult(writer->AddStream(output.get(), &stream));
    check_hresult(writer->SetInputMediaType(stream, input.get(), nullptr));
    return stream;
}

void write(IMFSinkWriter* writer, DWORD stream, const void* data, DWORD bytes,
           int64_t start, int64_t duration) {
    com_ptr<IMFMediaBuffer> buffer;
    check_hresult(MFCreateMemoryBuffer(bytes, buffer.put()));
    BYTE* dest{};
    check_hresult(buffer->Lock(&dest, nullptr, nullptr));
    memcpy(dest, data, bytes);
    check_hresult(buffer->Unlock());
    check_hresult(buffer->SetCurrentLength(bytes));
    com_ptr<IMFSample> sample;
    check_hresult(MFCreateSample(sample.put()));
    check_hresult(sample->AddBuffer(buffer.get()));
    check_hresult(sample->SetSampleTime(start));
    check_hresult(sample->SetSampleDuration(duration));
    check_hresult(writer->WriteSample(stream, sample.get()));
}

void run(IMFByteStream* file, int width, int height, unsigned fps,
         const SupplyFrame& next, const SupplyAudio& audio, std::stop_token stop) {
    com_ptr<IMFSinkWriter> writer;
    check_hresult(MFCreateSinkWriterFromURL(L"Lefty.mp4", file, nullptr, writer.put()));
    const DWORD video = createVideo(writer.get(), width, height, fps);
    const DWORD sound = createAudio(writer.get());
    check_hresult(writer->BeginWriting());
    std::vector<unsigned char> pixels(size_t(width) * height * 4);
    int64_t end{}, position{};
    std::array<short, 1920> block{}; // up to 20 ms of PCM
    for (;;) {
        if (stop.stop_requested()) throw winrt::hresult_error(cancelled);
        int64_t start{}, duration{};
        HRESULT hr = next(pixels, start, duration);
        check_hresult(hr);
        if (hr == S_OK) {
            if (start != end || duration <= 0 || duration > 10000000 || start > INT64_MAX / 48 - duration)
                throw winrt::hresult_invalid_argument();
            write(writer.get(), video, pixels.data(), DWORD(pixels.size()), start, duration);
            end = start + duration;
        } else if (hr != S_FALSE || !end) {
            throw winrt::hresult_error(E_FAIL);
        }
        // Keep audio slightly behind the latest image until the final drain.
        // Shared-mode WASAPI packets may arrive several milliseconds late.
        int64_t target = (hr == S_FALSE ? end : start - 600000) * 48 / 10000;
        while (position < target) {
            if (stop.stop_requested()) throw winrt::hresult_error(cancelled);
            int64_t count = std::min<int64_t>(960, target - position);
            auto out = std::span(block).first(size_t(count) * 2);
            check_hresult(audio(out, position));
            int64_t from = position * 10000 / 48;
            position += count;
            write(writer.get(), sound, block.data(), DWORD(out.size_bytes()), from, position * 10000 / 48 - from);
        }
        if (hr == S_FALSE) break;
    }
    check_hresult(writer->Finalize());
}
}

HRESULT encodeAv(const std::wstring& path, int width, int height, unsigned fps,
                 const SupplyFrame& next, const SupplyAudio& audio, std::stop_token stop) noexcept {
    if (stop.stop_requested()) return cancelled;
    if (path.empty() || path.find(L'\0') != path.npos || !fps || fps > 120 || width < 2 || height < 2 ||
        (width | height) & 1 || int64_t(width) * height > 9100000 || !next || !audio) return E_INVALIDARG;
    bool created{};
    try {
        MediaRuntime runtime;
        com_ptr<IMFByteStream> file;
        check_hresult(MFCreateFile(MF_ACCESSMODE_READWRITE, MF_OPENMODE_FAIL_IF_EXIST,
                                   MF_FILEFLAGS_NONE, path.c_str(), file.put()));
        created = true;
        run(file.get(), width, height, fps, next, audio, stop);
        // Finalize + sink writer release already close the file stream.
        file = nullptr;
        if (stop.stop_requested()) throw winrt::hresult_error(cancelled);
        return S_OK;
    } catch (...) {
        HRESULT hr = winrt::to_hresult();
        if (created && !DeleteFileW(path.c_str())) return HRESULT_FROM_WIN32(GetLastError());
        return hr;
    }
}
}
