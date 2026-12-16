#include "../bridge.h"
#include "../pcm.h"
#include "../clock.h"
#include "../table.h"
#include "../framecopy.h"
#include "../imageload.h"
#include "../imageops.h"
#include <cstdio>
#include <filesystem>
#include <limits>
#include <winrt/base.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <wincodec.h>
#include <d3d11.h>
#include <cmath>

#pragma comment(lib, "mfplat.lib")
#pragma comment(lib, "mfreadwrite.lib")
#pragma comment(lib, "mfuuid.lib")
#pragma comment(lib, "windowscodecs.lib")

extern "C" int InspectMp4(wchar_t const*, uint32_t*, uint32_t*, int64_t*, int64_t,
                         uint8_t*, uint32_t) noexcept;

using namespace lefty::media;
namespace lefty::media { bool checkPinLayout(); }
#define REQUIRE(x) do { if (!(x)) { std::printf("FAILED line %d\n", __LINE__); return 1; } } while (false)

// Never connects to a monitor. WARP gives us a real D3D11 texture, staging
// pitch and GPU crop with bright sentinel pixels immediately outside the box.
bool warpCheck() {
    winrt::com_ptr<ID3D11Device> device;
    winrt::com_ptr<ID3D11DeviceContext> context;
    winrt::check_hresult(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr,
        D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION, device.put(), nullptr, context.put()));
    for (unsigned width : {9u, 1279u, 3441u, 5119u, 7679u}) {
        const UINT h = 91;
        const UINT stride = 4 * (width + 2);
        D3D11_TEXTURE2D_DESC desc{};
        desc.Width = width + 2;
        desc.Height = h + 2;
        desc.ArraySize = desc.MipLevels = desc.SampleDesc.Count = 1;
        desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        desc.Usage = D3D11_USAGE_DEFAULT;
        winrt::com_ptr<ID3D11Texture2D> src, stage;
        winrt::check_hresult(device->CreateTexture2D(&desc, nullptr, src.put()));
        desc.Width = width;
        desc.Height = h;
        desc.Usage = D3D11_USAGE_STAGING;
        desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        winrt::check_hresult(device->CreateTexture2D(&desc, nullptr, stage.put()));
        std::vector<unsigned char> full(size_t(stride) * (h + 2), 255);
        Frame dest{std::vector<unsigned char>(width * h * 4), int(width), int(h)};
        for (unsigned i : {1u, 2u, 2u, 9u, 20u}) {
            for (UINT y = 0; y < h; ++y)
                memset(full.data() + (y + 1) * stride + 4, int(y + i), width * 4);
            context->UpdateSubresource(src.get(), 0, nullptr, full.data(), stride, 0);
            D3D11_BOX region{1, 1, 0, width + 1, h + 1, 1};
            context->CopySubresourceRegion(stage.get(), 0, 0, 0, 0, src.get(), 0, &region);
            D3D11_MAPPED_SUBRESOURCE mapped{};
            winrt::check_hresult(context->Map(stage.get(), 0, D3D11_MAP_READ, 0, &mapped));
            const bool changed = dest.bgra[0] != i;
            HRESULT hr = detail::copyRows(dest, mapped.pData, mapped.RowPitch, true);
            context->Unmap(stage.get(), 0);
            if (hr != (changed ? S_OK : S_FALSE)) return false;
            for (UINT y = 0; y < h; ++y)
                if (memcmp(full.data() + (y + 1) * stride + 4,
                           dest.bgra.data() + y * width * 4, width * 4)) return false;
        }
    }
    return true;
}

// Synthetic version-2 QR matrix for mixed UTF-8 text, generated once with
// Python qrcode. Rotate and invert in memory; no samples are read from disk.
Frame qrFixture(bool inverted, bool rotate, bool wide) {
    constexpr unsigned rows[] = {
        0x1fcab7f,0x1042341,0x1749a5d,0x175c15d,0x174c25d,0x1053c41,0x1fd557f,
        0x8300,0x1a426ed,0x1863a5,0x402d5a,0xe309be,0x1d1d061,0x1a2dab6,0xd529ca,
        0x1084d05,0x17f5754,0x11c300,0x195657f,0x116f41,0x1f665d,0x1b8855d,0x86475d,0x247c41,0x1ee8b7f
    };
    Frame image{{}, wide ? 5120 : 256, 256};
    image.bgra.assign(size_t(image.width) * image.height * 4, inverted ? 0 : 255);
    for (int y = 0; y < 150; ++y) {
        for (int x = 0; x < 150; ++x) {
            bool dark = (rows[rotate ? 24 - x / 6 : y / 6] >> (rotate ? y / 6 : x / 6)) & 1;
            size_t offset = size_t((y + 48) * image.width + image.width - 192 + x) * 4;
            memset(image.bgra.data() + offset, dark != inverted ? 0 : 255, 4);
        }
    }
    return image;
}

bool upright(unsigned char* image, DWORD count) {
    winrt::com_ptr<IWICImagingFactory> factory;
    winrt::com_ptr<IWICStream> stream;
    winrt::com_ptr<IWICBitmapDecoder> decoder;
    winrt::com_ptr<IWICBitmapFrameDecode> frame;
    winrt::com_ptr<IWICBitmapSource> gray;
    winrt::check_hresult(CoCreateInstance(CLSID_WICImagingFactory, nullptr, CLSCTX_INPROC_SERVER,
                                          IID_PPV_ARGS(factory.put())));
    winrt::check_hresult(factory->CreateStream(stream.put()));
    winrt::check_hresult(stream->InitializeFromMemory(image, count));
    winrt::check_hresult(factory->CreateDecoderFromStream(stream.get(), nullptr,
                                                          WICDecodeMetadataCacheOnLoad, decoder.put()));
    winrt::check_hresult(decoder->GetFrame(0, frame.put()));
    winrt::check_hresult(WICConvertBitmapSource(GUID_WICPixelFormat8bppGray, frame.get(), gray.put()));
    UINT width{}, height{};
    winrt::check_hresult(gray->GetSize(&width, &height));
    if (!width || height < 8 || width > 4096 || height > 4096) return false;
    std::vector<unsigned char> values(size_t(width) * height);
    winrt::check_hresult(gray->CopyPixels(nullptr, width, UINT(values.size()), values.data()));
    const UINT x = width / 2;
    const auto top = values[(height * 2 / 5) * width + x];
    const auto bottom = values[(height * 3 / 5) * width + x];
    std::printf("Frame top %u bottom %u\n", unsigned(top), unsigned(bottom));
    return top - bottom > 80;
}

// Simulated monitor with a saturated blue guard on every edge. This runs the
// same source box validation, GPU copy, row-pitch handling and encoder packing
// used in production. No screen or input device is opened.
Frame guardedSelection() {
    constexpr UINT width = 384, height = 224;
    constexpr RECT chosen{29, 17, 348, 198};
    D3D11_BOX area{};
    if (!detail::regionBox(chosen, width, height, true, area)) return {};
    std::vector<BYTE> monitor(width * height * 4);
    for (LONG y = 0; y < LONG(height); ++y) for (LONG x = 0; x < LONG(width); ++x) {
        auto px = &monitor[4 * (y * width + x)];
        bool inside = PtInRect(&chosen, {x,y}) != FALSE;
        px[0] = inside ? 20 : 255;
        px[1] = 0;
        px[2] = inside ? (y < chosen.top + 90 ? 224 : 26) : 255;
        px[3] = 255;
    }
    winrt::com_ptr<ID3D11Device> gpu;
    winrt::com_ptr<ID3D11DeviceContext> context;
    winrt::check_hresult(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr,
        D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION, gpu.put(), nullptr, context.put()));
    D3D11_TEXTURE2D_DESC desc{};
    desc.Width = width; desc.Height = height;
    desc.ArraySize = desc.MipLevels = desc.SampleDesc.Count = 1;
    desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    desc.Usage = D3D11_USAGE_DEFAULT;
    winrt::com_ptr<ID3D11Texture2D> scene, staging;
    D3D11_SUBRESOURCE_DATA initial{monitor.data(), width * 4, 0};
    winrt::check_hresult(gpu->CreateTexture2D(&desc, &initial, scene.put()));
    desc.Width = area.right - area.left;
    desc.Height = area.bottom - area.top;
    desc.Usage = D3D11_USAGE_STAGING;
    desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    winrt::check_hresult(gpu->CreateTexture2D(&desc, nullptr, staging.put()));
    context->CopySubresourceRegion(staging.get(), 0, 0, 0, 0, scene.get(), 0, &area);
    Frame result{std::vector<BYTE>(desc.Width * desc.Height * 4), int(desc.Width), int(desc.Height)};
    D3D11_MAPPED_SUBRESOURCE map{};
    winrt::check_hresult(context->Map(staging.get(), 0, D3D11_MAP_READ, 0, &map));
    auto hr = detail::copyRows(result, map.pData, map.RowPitch, false);
    context->Unmap(staging.get(), 0);
    winrt::check_hresult(hr);
    return result;
}

bool videoGuard(const std::wstring& file) {
    winrt::com_ptr<IMFAttributes> attributes;
    winrt::check_hresult(MFCreateAttributes(attributes.put(), 1));
    winrt::check_hresult(attributes->SetUINT32(MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, TRUE));
    winrt::com_ptr<IMFSourceReader> reader;
    winrt::check_hresult(MFCreateSourceReaderFromURL(file.c_str(), attributes.get(), reader.put()));
    winrt::com_ptr<IMFMediaType> type;
    winrt::check_hresult(MFCreateMediaType(type.put()));
    winrt::check_hresult(type->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video));
    winrt::check_hresult(type->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_RGB32));
    const DWORD stream = DWORD(MF_SOURCE_READER_FIRST_VIDEO_STREAM);
    winrt::check_hresult(reader->SetCurrentMediaType(stream, nullptr, type.get()));
    type = nullptr;
    winrt::check_hresult(reader->GetCurrentMediaType(stream, type.put()));
    UINT32 w{},h{};
    winrt::check_hresult(MFGetAttributeSize(type.get(),MF_MT_FRAME_SIZE,&w,&h));
    if (w != 320 || h != 182) { std::printf("Unexpected decoded dimensions %ux%u\n",w,h);return false; }
    int seen{};
    unsigned maxBlue{};
    for (;;) {
        DWORD flags{};
        winrt::com_ptr<IMFSample> frame;
        winrt::check_hresult(reader->ReadSample(stream, 0, nullptr, &flags, nullptr, frame.put()));
        if (flags & MF_SOURCE_READERF_ENDOFSTREAM) break;
        if (!frame) {std::printf("Missing frame %d flags %lu\n",seen,flags);return false;}
        winrt::com_ptr<IMFMediaBuffer> buffer;
        winrt::check_hresult(frame->ConvertToContiguousBuffer(buffer.put()));
        BYTE* bytes{};
        // H.264 may allocate a 192-row coded surface for an image whose
        // visible height is 182. Use the decoded aperture and signed stride.
        auto surface=buffer.try_as<IMF2DBuffer>();
        LONG stride{};
        DWORD count{};
        if (surface) winrt::check_hresult(surface->Lock2D(&bytes,&stride));
        else {
            winrt::check_hresult(buffer->Lock(&bytes,nullptr,&count));
            UINT32 pitch{};
            stride=LONG(type->GetUINT32(MF_MT_DEFAULT_STRIDE,&pitch)==S_OK?pitch:w*4);
            if (stride == LONG_MIN || uint64_t(abs(stride))*h>count) {buffer->Unlock();return false;}
            if (stride<0) bytes+=size_t(-stride)*(h-1);
        }
        bool ok=bytes && abs(stride)>=LONG(w*4);
        if (ok) for (UINT y=0;y<h;++y) {
            auto row=bytes+ptrdiff_t(stride)*y;
            for (UINT x=0;x<w;++x) maxBlue=std::max(maxBlue,unsigned(row[x*4]));
        }
        if (surface) winrt::check_hresult(surface->Unlock2D());
        else winrt::check_hresult(buffer->Unlock());
        if (!ok) return false;
        ++seen;
    }
    std::printf("MP4 guarded crop %ux%u decoded %d frames, maximum blue %u/255\n",w,h,seen,maxBlue);
    return seen == 12 && maxBlue < 110;
}

bool audioCheck(const wchar_t* path) {
    winrt::com_ptr<IMFSourceReader> reader;
    winrt::check_hresult(MFCreateSourceReaderFromURL(path, nullptr, reader.put()));
    winrt::com_ptr<IMFMediaType> format;
    winrt::check_hresult(MFCreateMediaType(format.put()));
    winrt::check_hresult(format->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio));
    winrt::check_hresult(format->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_PCM));
    const DWORD stream = DWORD(MF_SOURCE_READER_FIRST_AUDIO_STREAM);
    winrt::check_hresult(reader->SetCurrentMediaType(stream, nullptr, format.get()));
    size_t samples{};
    int peak{};
    for (;;) {
        DWORD flags{};
        winrt::com_ptr<IMFSample> chunk;
        winrt::check_hresult(reader->ReadSample(stream, 0, nullptr, &flags, nullptr, chunk.put()));
        if (flags & MF_SOURCE_READERF_ENDOFSTREAM) break;
        if (!chunk) return false;
        winrt::com_ptr<IMFMediaBuffer> buffer;
        winrt::check_hresult(chunk->ConvertToContiguousBuffer(buffer.put()));
        BYTE* data{};
        DWORD count{};
        winrt::check_hresult(buffer->Lock(&data, nullptr, &count));
        for (DWORD i = 0; i < count / 2; ++i)
            peak = (std::max)(peak, std::abs(reinterpret_cast<const short*>(data)[i]));
        samples += count / 4;
        winrt::check_hresult(buffer->Unlock());
    }
    std::printf("Decoded AAC stereo frames %zu peak %d\n", samples, peak);
    return samples >= 47000 && samples < 51000 && peak > 1000;
}

int wmain(int argc, wchar_t** argv) {
    winrt::init_apartment();
    REQUIRE(checkPinLayout());
    std::puts("Bilingual pin rendering, hit targets, zoom, thumbnail and negative work area passed");
    REQUIRE(warpCheck());
    Frame odd{{1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255}, 3, 1};
    std::vector<BYTE> even(32);
    REQUIRE(detail::pack(odd, 4, 2, even) == S_OK);
    REQUIRE(!memcmp(even.data(), odd.bgra.data(), 12) && !memcmp(even.data()+12, odd.bgra.data()+8, 4));
    REQUIRE(!memcmp(even.data(), even.data()+16, 16));
    REQUIRE(detail::pack(odd, 5, 2, even) == E_INVALIDARG);
    Frame rotated = odd;
    REQUIRE(detail::transform(rotated, 1) == S_OK && rotated.width == 1 && rotated.height == 3);
    REQUIRE(detail::transform(rotated, 3) == S_OK && rotated.bgra[0] == 7);
    REQUIRE(detail::transform(rotated, 1) == S_OK && rotated.bgra == odd.bgra);
    REQUIRE(detail::transform(rotated, 2) == S_OK && rotated.bgra[0] == 7);
    REQUIRE(detail::transform(rotated, 2) == S_OK && rotated.bgra == odd.bgra);
    BITMAPINFOHEADER dib{};
    dib.biSize = sizeof(dib);
    dib.biWidth = 3;
    dib.biHeight = 2;
    dib.biBitCount = 24;
    dib.biPlanes = 1;
    std::vector<BYTE> packetDib(sizeof(dib) + 24, 255);
    memcpy(packetDib.data(), &dib, sizeof(dib));
    packetDib[sizeof(dib)] = 1;
    packetDib[sizeof(dib)+12] = 2;
    Frame loaded;
    REQUIRE(detail::decodeDib(packetDib, loaded) == S_OK && loaded.bgra[0] == 2 && loaded.bgra[12] == 1);
    packetDib.pop_back();
    REQUIRE(FAILED(detail::decodeDib(packetDib, loaded)) && loaded.bgra.empty());
    dib.biHeight = LONG_MIN;
    memcpy(packetDib.data(), &dib, sizeof(dib));
    REQUIRE(FAILED(detail::decodeDib(packetDib, loaded)));
    BITMAPV5HEADER alpha{};
    alpha.bV5Size = sizeof(alpha);
    alpha.bV5Width = 2;
    alpha.bV5Height = -1;
    alpha.bV5Planes = 1;
    alpha.bV5BitCount = 32;
    alpha.bV5Compression = BI_BITFIELDS;
    alpha.bV5RedMask = 0xff0000;
    alpha.bV5GreenMask = 0xff00;
    alpha.bV5BlueMask = 0xff;
    alpha.bV5AlphaMask = 0xff000000;
    std::vector<BYTE> v5(sizeof(alpha) + 8, 10);
    memcpy(v5.data(), &alpha, sizeof(alpha));
    v5[sizeof(alpha) + 3] = 0;
    v5[sizeof(alpha) + 7] = 255;
    REQUIRE(detail::decodeDib(v5, loaded) == S_OK);
    REQUIRE(loaded.bgra == std::vector<BYTE>({255,255,255,255,10,10,10,255}));
    auto imagePath = std::filesystem::absolute(L"image-" + std::to_wstring(GetCurrentProcessId()) + L".png").wstring();
    REQUIRE(savePng(odd, imagePath) == S_OK);
    REQUIRE(FAILED(savePng(odd, imagePath)));
    REQUIRE(loadImage(imagePath, loaded) == S_OK && loaded.bgra == odd.bgra);
    REQUIRE(DeleteFileW(imagePath.c_str()));
    REQUIRE(FAILED(loadImage(L"not-absolute.png", loaded)) && loaded.bgra.empty());
    std::puts("D3D11 WARP crop, pitch, duplicate frames, final pixels passed");
    REQUIRE(detail::mayDuplicate(DXGI_ERROR_UNSUPPORTED, true, false));
    REQUIRE(!detail::mayDuplicate(DXGI_ERROR_UNSUPPORTED, false, false));
    REQUIRE(!detail::mayDuplicate(DXGI_ERROR_UNSUPPORTED, true, true));
    for (HRESULT denied : { E_ACCESSDENIED, DXGI_ERROR_ACCESS_DENIED, DXGI_ERROR_ACCESS_LOST,
            HRESULT_FROM_WIN32(ERROR_TIMEOUT), E_FAIL, RO_E_CLOSED, HRESULT_FROM_WIN32(ERROR_CANCELLED) })
        REQUIRE(!detail::mayDuplicate(denied, true, false));
    for (int dpi : {96, 120, 144, 192}) {
        const int widthPx = MulDiv(5120, dpi, 96);
        RECT monitor{-widthPx, -240, 0, 1200};
        REQUIRE(detail::physical(monitor, widthPx, 1440));
        REQUIRE(!detail::physical(monitor, widthPx - 1, 1440));
        // Canary bytes at the end of each GPU row must never become a bright
        // right edge. Odd sizes exercise non-aligned staging pitches.
        const int w = widthPx - 3, h = 37;
        const size_t bytes = size_t(w) * 4, pitch = bytes + 12;
        std::vector<unsigned char> mapped(pitch * h, 255);
        for (int row = 0; row < h; ++row)
            memset(mapped.data() + pitch * row, row, bytes);
        Frame dest{std::vector<unsigned char>(bytes * h), w, h};
        REQUIRE(detail::copyRows(dest, mapped.data(), pitch, false) == S_OK);
        REQUIRE(detail::copyRows(dest, mapped.data(), pitch, true) == S_FALSE);
        REQUIRE(dest.bgra.back() == h - 1 && dest.bgra[bytes - 1] == 0);
        mapped[(h - 1) * pitch + bytes - 1] = 77;
        REQUIRE(detail::copyRows(dest, mapped.data(), pitch, true) == S_OK && dest.bgra.back() == 77);
        REQUIRE(detail::copyRows(dest, mapped.data(), bytes - 1, true) == E_INVALIDARG);
        REQUIRE(detail::copyRows(dest, nullptr, pitch, true) == E_INVALIDARG);
    }
    std::wstring text = L"stale";
    for (bool inverted : {false, true}) for (bool rotate : {false, true}) {
        REQUIRE(qr(qrFixture(inverted, rotate, rotate), text, {}) == S_OK);
        REQUIRE(text == L"Lefty 左助 2026");
    }
    REQUIRE(qr(Frame{std::vector<unsigned char>(40000),100,100}, text, {}) == S_FALSE && text.empty());
    REQUIRE(qr({}, text, {}) == E_INVALIDARG && text.empty());
    REQUIRE(ocr({}, INT_MAX, INT_MAX, text, {}) == E_INVALIDARG && text.empty());
    REQUIRE(ocr({0,1,2}, 1, 1, text, {}) == E_INVALIDARG);
    REQUIRE(ocr({}, -1, 10, text, {}) == E_INVALIDARG);
    std::stop_source abort;
    abort.request_stop();
    REQUIRE(qr(qrFixture(false, false, false), text, abort.get_token()) == detail::cancelled);
    REQUIRE(ocr({0,0,0,255}, 1, 1, text, abort.get_token()) == detail::cancelled);
    Frame frame;
    REQUIRE(capture({}, frame, {}) == E_INVALIDARG);
    REQUIRE(capture({}, frame, abort.get_token()) == detail::cancelled);
    const auto invalidFrame = [](Frame&&) { std::abort(); };
    REQUIRE(scroll({}, invalidFrame, abort.get_token()) == detail::cancelled);
    REQUIRE(scroll({}, invalidFrame, {}) == E_INVALIDARG);
    REQUIRE(scroll({}, {}, {}) == E_INVALIDARG);
    std::atomic_bool done{};
    std::vector<short> voice{1};
    REQUIRE(microphone(voice, done, abort.get_token()) == detail::cancelled && voice.empty());
    REQUIRE(microphone(voice, done, {}, 0) == E_INVALIDARG);
    REQUIRE(microphone(voice, done, {}, 601) == E_INVALIDARG);
    const short packet[]{ -32768, 32767, -200, 100 };
    detail::appendVoice(voice, nullptr, 2, 5);
    detail::appendVoice(voice, packet, 4, 5);
    REQUIRE(voice == std::vector<short>({0, 0, -32768, 32767, -200}));
    detail::Timeline system, mic;
    REQUIRE(system.push(1, packet, 2));
    REQUIRE(!system.push(96000, packet, 2));
    REQUIRE(mic.push(2, packet, 2));
    std::vector<short> block(8);
    system.read(block, false);
    mic.read(block, true);
    REQUIRE(block == std::vector<short>({0, 0, -16384, 16383, -16484, 16433, -100, 50}));
    REQUIRE(mic.push(2, packet, 2)); // late packet cannot retroactively fill the gap
    mic.read(block, false);
    REQUIRE(block == std::vector<short>(8));
    REQUIRE(mic.push(8, packet, 2));
    mic.discardFrom(9);
    mic.read(block, false);
    REQUIRE(block == std::vector<short>({-32768,32767,0,0,0,0,0,0}));
    REQUIRE(record({}, L"unused.mp4", 24, done, abort.get_token(), Audio::Both) == detail::cancelled);
    detail::FrameClock timer(24);
    int64_t t{}, dt{};
    std::atomic_bool paused{};
    int transitions{};
    auto change = [&](bool off, int64_t) {
        ++transitions;
        if (off) paused = false;
    };
    REQUIRE(timer.wait(done, &paused, {}, t, dt, change) == S_OK);
    REQUIRE(t == 0 && dt == 416666);
    paused = true;
    REQUIRE(timer.wait(done, &paused, {}, t, dt, change) == S_OK);
    REQUIRE(t == 416666 && dt == 416667 && transitions == 2);
    paused = true;
    REQUIRE(timer.wait(done, &paused, {}, t, dt, [&](bool, int64_t) { done = true; }) == S_FALSE);

    constexpr int width = 640, height = 180;
    BITMAPINFO info{};
    info.bmiHeader = { sizeof(BITMAPINFOHEADER), width, -height, 1, 32, BI_RGB };
    HDC dc = CreateCompatibleDC(nullptr);
    unsigned char* pixels = nullptr;
    auto image = CreateDIBSection(dc, &info, DIB_RGB_COLORS, reinterpret_cast<void**>(&pixels), nullptr, 0);
    auto font = CreateFontW(-66, 0, 0, 0, FW_BOLD, 0, 0, 0, DEFAULT_CHARSET, 0, 0,
                           ANTIALIASED_QUALITY, 0, L"Segoe UI");
    REQUIRE(dc && image && font);
    auto old = SelectObject(dc, image);
    auto oldFont = SelectObject(dc, font);
    PatBlt(dc, 0, 0, width, height, WHITENESS);
    TextOutW(dc, 25, 35, L"LEFTY 2026", 10);
    GdiFlush();
    std::vector<unsigned char> input(pixels, pixels + width * height * 4);
    auto gridFont = CreateFontW(-46, 0, 0, 0, FW_NORMAL, 0, 0, 0, DEFAULT_CHARSET, 0, 0,
                               ANTIALIASED_QUALITY, 0, L"Arial");
    SelectObject(dc, gridFont);
    PatBlt(dc, 0, 0, width, height, WHITENESS);
    TextOutW(dc, 20, 20, L"Project", 7);
    TextOutW(dc, 390, 20, L"Status", 6);
    TextOutW(dc, 20, 100, L"Lefty", 5);
    TextOutW(dc, 390, 100, L"Ready", 5);
    GdiFlush();
    std::vector<unsigned char> grid(pixels, pixels + width * height * 4);
    auto cnFont = CreateFontW(-58, 0, 0, 0, FW_NORMAL, 0, 0, 0, DEFAULT_CHARSET, 0, 0,
                             ANTIALIASED_QUALITY, 0, L"Microsoft YaHei");
    REQUIRE(cnFont);
    SelectObject(dc, cnFont);
    PatBlt(dc, 0, 0, width, height, WHITENESS);
    TextOutW(dc, 38, 18, L"重庆国际博览中心", 8);
    GdiFlush();
    std::vector<unsigned char> chinese(pixels, pixels + width * height * 4);
    SelectObject(dc, oldFont);
    SelectObject(dc, old);
    DeleteObject(font);
    DeleteObject(gridFont);
    DeleteObject(cnFont);
    DeleteObject(image);
    DeleteDC(dc);
    HRESULT hr = ocr(input, width, height, text, {}, true);
    std::printf("OCR %08lX\n", hr);
    REQUIRE(hr == S_OK && text.find(L"2026") != std::wstring::npos);
    std::vector<BYTE> tall(size_t(width)*4180*4,255);
    memcpy(tall.data()+size_t(width)*4000*4,input.data(),input.size());
    REQUIRE(ocr(tall,width,4180,text,{},true)==S_OK && text.find(L"2026")!=text.npos);
    REQUIRE(ocr(chinese, width, height, text, {}) == S_OK);
    std::erase_if(text, [](wchar_t ch) { return iswspace(ch) != 0; });
    REQUIRE(text == L"重庆国际博览中心");
    REQUIRE(ocr(std::vector<unsigned char>(301 * 101 * 4), 301, 101, text, {}) == S_OK && text.empty());
    REQUIRE(table(grid, width, height, text, {}, true) == S_OK);
    REQUIRE(text == L"| Project | Status |\r\n| --- | --- |\r\n| Lefty | Ready |");
    grid.resize(size_t(width) * 80 * 4);
    REQUIRE(table(grid, width, 80, text, {}, true) == S_FALSE && text.empty());
    REQUIRE(detail::markdown(L"not-a-grid").empty());
    REQUIRE(detail::markdown(
        L"1\t1\t10\t10\tA|B\n80\t1\t10\t10\t<C>\n1\t30\t10\t10\tD\n80\t30\t10\t10\tE\n")
        == L"| A\\|B | &lt;C&gt; |\r\n| --- | --- |\r\n| D | E |");
    std::puts("English and Chinese OCR, blank frame, regular table and partial row checks passed");
    const auto path = std::filesystem::absolute(L"probe-" + std::to_wstring(GetCurrentProcessId()) + L".mp4").wstring();
    int index = 0;
    auto supply = [&](std::span<unsigned char> dst, int64_t& start, int64_t& duration) {
        if (index == 20) return S_FALSE;
        std::fill_n(dst.begin(), dst.size() / 2, static_cast<unsigned char>(180 + index));
        std::fill_n(dst.begin() + dst.size() / 2, dst.size() / 2, static_cast<unsigned char>(index));
        start = 500000LL * index++;
        duration = 500000;
        return S_OK;
    };
    REQUIRE(detail::encode(path, width, height, 0, supply, {}) == E_INVALIDARG);
    REQUIRE(detail::encode(path, INT_MAX, INT_MAX, 20, supply, {}) == E_INVALIDARG);
    REQUIRE(detail::encode(path, width, height, 20, supply, abort.get_token()) == detail::cancelled);
    hr = detail::encode(path, width, height, 20, supply, {});
    std::printf("MP4 %08lX, supplied %d frames\n", hr, index);
    REQUIRE(hr == S_OK && index == 20);
    REQUIRE(FAILED(detail::encode(path, width, height, 20, supply, {})));
    uint32_t w{}, h{};
    int64_t duration{};
    std::vector<unsigned char> thumb(1024 * 1024);
    auto bytes = InspectMp4(path.c_str(), &w, &h, &duration, 5000000, thumb.data(), static_cast<uint32_t>(thumb.size()));
    std::printf("Readback %ux%u duration %lld thumbnail %d\n", w, h, duration, bytes);
    REQUIRE(w == width && h == height && duration >= 9500000 && duration <= 10500000 && bytes > 0);
    REQUIRE(upright(thumb.data(), DWORD(bytes)));
    REQUIRE(DeleteFileW(path.c_str()));
    index = 0;
    auto tone = [](std::span<short> output, int64_t position) {
        for (size_t i = 0; i < output.size(); ++i)
            output[i] = short(6000 * std::sin(double(position + i / 2) * 0.057595865));
        return S_OK;
    };
    hr = detail::encodeAv(path, width, height, 20, supply, tone, {});
    std::printf("AV %08lX, supplied %d frames\n", hr, index);
    REQUIRE(hr == S_OK && index == 20);
    REQUIRE(FAILED(detail::encodeAv(path, width, height, 20, supply, tone, {})));
    REQUIRE(SUCCEEDED(MFStartup(MF_VERSION)));
    REQUIRE(audioCheck(path.c_str()));
    REQUIRE(SUCCEEDED(MFShutdown()));
    bytes = InspectMp4(path.c_str(), &w, &h, &duration, 5000000, thumb.data(), static_cast<uint32_t>(thumb.size()));
    std::printf("AV readback %ux%u duration %lld thumbnail %d\n", w, h, duration, bytes);
    REQUIRE(w == width && h == height && duration >= 9500000 && duration <= 11000000 && bytes > 0);
    REQUIRE(upright(thumb.data(), DWORD(bytes)));
    REQUIRE(DeleteFileW(path.c_str()));
    auto cancelEncoding = [&](bool withAudio) {
        index = 0;
        std::stop_source stop;
        auto cancel = [&](std::span<unsigned char> dst, int64_t& start, int64_t& duration) {
            auto status = supply(dst, start, duration);
            if (index == 5) stop.request_stop();
            return status;
        };
        hr = withAudio ? detail::encodeAv(path, width, height, 20, cancel, tone, stop.get_token())
                       : detail::encode(path, width, height, 20, cancel, stop.get_token());
        std::printf("Cancelled with audio=%d status %08lX\n", int(withAudio), hr);
        return hr == detail::cancelled && !std::filesystem::exists(path);
    };
    REQUIRE(cancelEncoding(true));
    REQUIRE(cancelEncoding(false));
    D3D11_BOX box{};
    REQUIRE(!detail::regionBox({}, 1920, 1080, true, box));
    REQUIRE(!detail::regionBox({-1,0,42,42}, 1920, 1080, true, box));
    REQUIRE(!detail::regionBox({0,0,1921,1080}, 1920, 1080, true, box));
    REQUIRE(detail::regionBox({}, 1920, 1080, false, box) && box.right == 1920 && box.bottom == 1080);
    auto guarded = guardedSelection();
    REQUIRE(guarded.width == 319 && guarded.height == 181);
    for (size_t i=0;i<guarded.bgra.size();i+=4) REQUIRE(guarded.bgra[i] == 20);
    for (bool sound:{false,true}) {
        index=0;
        auto region=[&](std::span<BYTE> dst,int64_t& start,int64_t& ticks){
            if (index==12) return S_FALSE;
            for (size_t i=1;i<guarded.bgra.size();i+=4) guarded.bgra[i]=BYTE(index*20);
            start=index*10000000LL/24;
            ticks=(++index)*10000000LL/24-start;
            return detail::pack(guarded,320,182,dst);
        };
        hr=sound?detail::encodeAv(path,320,182,24,region,tone,{}):detail::encode(path,320,182,24,region,{});
        REQUIRE(SUCCEEDED(hr));
        REQUIRE(SUCCEEDED(MFStartup(MF_VERSION)));
        REQUIRE(videoGuard(path));
        REQUIRE(SUCCEEDED(MFShutdown()));
        REQUIRE(DeleteFileW(path.c_str()));
    }
    bool exportSamples = argc == 2 && !wcscmp(argv[1], L"--fixtures");
    for (auto suffix : { L".gif", L".apng", L".webp" }) {
        index = 0;
        auto next = [&](std::span<unsigned char> dst, int64_t& start, int64_t& ticks) {
            if (index == 12) return S_FALSE;
            for (size_t j=1;j<guarded.bgra.size();j+=4) guarded.bgra[j]=BYTE(index*20);
            if (FAILED(detail::pack(guarded,319,181,dst))) return E_FAIL;
            start = index * 10000000LL / 12;
            ticks = (++index) * 10000000LL / 12 - start;
            return S_OK;
        };
        auto file = std::filesystem::absolute(L"sample-" + std::to_wstring(GetCurrentProcessId()) + suffix).wstring();
        hr = detail::animate(file, 319, 181, next, {});
        if (!wcscmp(suffix, L".webp") && !std::filesystem::exists(L"WebP/LeftyWebP.dll")) {
            REQUIRE(hr == HRESULT_FROM_WIN32(ERROR_MOD_NOT_FOUND) && !std::filesystem::exists(file));
            continue;
        }
        std::printf("%ls %08lX %d frames\n", suffix, hr, index);
        REQUIRE(hr == S_OK && index == 12 && std::filesystem::file_size(file) > 100);
        REQUIRE(FAILED(detail::animate(file, 319, 181, next, {})));
        if (!exportSamples) REQUIRE(DeleteFileW(file.c_str()));
        std::stop_source abortNow;
        index = 0;
        auto cancel = [&](std::span<unsigned char> dst, int64_t& start, int64_t& ticks) {
            HRESULT status = next(dst, start, ticks);
            if (index == 3) abortNow.request_stop();
            return status;
        };
        REQUIRE(detail::animate(file + suffix, 319, 181, cancel, abortNow.get_token()) == detail::cancelled);
        REQUIRE(!std::filesystem::exists(file + suffix));
    }
    winrt::uninit_apartment();
    return 0;
}
