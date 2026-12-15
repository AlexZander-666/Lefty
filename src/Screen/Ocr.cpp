#define NOMINMAX
#include <windows.h>
#include <memorybuffer.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Globalization.h>
#include <winrt/Windows.Graphics.Imaging.h>
#include <winrt/Windows.Media.Ocr.h>
#include <winrt/Windows.Storage.Streams.h>
#include <winrt/Windows.UI.ViewManagement.h>
#include <algorithm>
#include <vector>

using namespace winrt::Windows::Graphics::Imaging;
using namespace winrt::Windows::Storage::Streams;
using winrt::Windows::Globalization::Language;
using winrt::Windows::Media::Ocr::OcrEngine;

namespace {
    struct Apartment {
        explicit Apartment(winrt::apartment_type type = winrt::apartment_type::multi_threaded) { winrt::init_apartment(type); }
        ~Apartment() { winrt::uninit_apartment(); }
    };

    OcrEngine createEngine(bool english) {
        std::vector<std::pair<int, Language>> languages;
        for (auto const& lang : OcrEngine::AvailableRecognizerLanguages()) {
            auto tag = lang.LanguageTag();
            auto starts = [&](wchar_t const* prefix) { return _wcsnicmp(tag.c_str(), prefix, wcslen(prefix)) == 0; };
            int rank = starts(L"en") ? (english ? -1 : 2) : starts(L"zh-Hans") ? 0 : starts(L"zh") ? 1 : 3;
            languages.emplace_back(rank, lang);
        }
        std::stable_sort(languages.begin(), languages.end(), [](auto& a, auto& b) { return a.first < b.first; });
        for (auto const& item : languages)
            if (auto engine = OcrEngine::TryCreateFromLanguage(item.second)) return engine;
        return nullptr;
    }

    SoftwareBitmap grayscale(uint8_t const* pixels, int width, int height) {
        SoftwareBitmap image(BitmapPixelFormat::Gray8, width, height, BitmapAlphaMode::Ignore);
        auto lock = image.LockBuffer(BitmapBufferAccessMode::Write);
        auto plane = lock.GetPlaneDescription(0);
        auto reference = lock.CreateReference();
        uint8_t* dest = nullptr;
        uint32_t capacity = 0;
        winrt::check_hresult(reference.as<Windows::Foundation::IMemoryBufferByteAccess>()->GetBuffer(&dest, &capacity));
        if (!dest || plane.StartIndex < 0 || plane.Stride < width ||
            int64_t(plane.StartIndex) + int64_t(height - 1) * plane.Stride + width > capacity)
            throw winrt::hresult_invalid_argument();
        for (int y = 0; y < height; ++y)
            memcpy(dest + plane.StartIndex + size_t(y) * plane.Stride, pixels + size_t(y) * width, width);
        return image;
    }
}

// The shell checks the user's effects preference on its STA before showing the window.
extern "C" __declspec(dllexport) int AdvancedEffectsEnabled() noexcept {
    try {
        Apartment apartment(winrt::apartment_type::single_threaded);
        return winrt::Windows::UI::ViewManagement::UISettings().AdvancedEffectsEnabled();
    } catch (...) { return 0; }
}

// Only called on a worker thread. Both dimensions zero select encoded PNG.
// No WinRT objects or exceptions cross the ABI. The caller owns the output BSTR.
extern "C" __declspec(dllexport) int Recognize(uint8_t const* bytes, int count, int width,
    int height, int options, uint32_t* limit, BSTR* text) noexcept {
    enum Status { Ok, DecodeError, TooLarge, NoLanguage, Failed };
    if (!bytes || count <= 0 || !limit || !text) return Failed;
    *text = nullptr;
    auto failure = Failed;
    try {
        Apartment apartment;
        *limit = OcrEngine::MaxImageDimension();
        SoftwareBitmap image{nullptr};
        if (width == 0 && height == 0) {
            failure = DecodeError;
            InMemoryRandomAccessStream stream;
            DataWriter writer(stream);
            writer.WriteBytes({bytes, bytes + count});
            writer.StoreAsync().get();
            writer.DetachStream();
            stream.Seek(0);
            auto decoder = BitmapDecoder::CreateAsync(BitmapDecoder::PngDecoderId(), stream).get();
            if (decoder.PixelWidth() > *limit || decoder.PixelHeight() > *limit) return TooLarge;
            image = decoder.GetSoftwareBitmapAsync(BitmapPixelFormat::Bgra8, BitmapAlphaMode::Premultiplied).get();
            failure = Failed;
        } else {
            if (width <= 0 || height <= 0 || int64_t(width) * height != count) return Failed;
            if (uint32_t(width) > *limit || uint32_t(height) > *limit) return TooLarge;
            image = grayscale(bytes, width, height);
        }
        auto engine = createEngine((options & 1) != 0);
        if (!engine) return NoLanguage;
        auto result = engine.RecognizeAsync(image).get();
        std::wstring lines;
        for (auto const& line : result.Lines()) {
            if (options & 2) {
                for (auto const& word : line.Words()) {
                    auto const box = word.BoundingRect();
                    for (float value : {box.X, box.Y, box.Width, box.Height}) {
                        lines += std::to_wstring(static_cast<int>(value));
                        lines += L'\t';
                    }
                    for (auto ch : word.Text()) lines += ch < L' ' ? L' ' : ch;
                    lines += L'\n';
                }
                continue;
            }
            if (!lines.empty()) lines += L"\r\n";
            lines += line.Text();
        }
        *text = SysAllocStringLen(lines.data(), static_cast<UINT>(lines.size()));
        return *text ? Ok : Failed;
    } catch (...) { return failure; }
}
