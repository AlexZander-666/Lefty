#include "bridge.h"
#include "clock.h"
#include "framecopy.h"
#include "paths.h"
#include <d3d11.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <chrono>
#include <memory>
#include <thread>

#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "dxgi.lib")
#pragma comment(lib, "user32.lib")

namespace lefty::media {
namespace {
using namespace winrt::Windows::Graphics;
using namespace winrt::Windows::Graphics::Capture;
using Clock = std::chrono::steady_clock;
using namespace std::chrono_literals;

struct PhysicalCoordinates {
    DPI_AWARENESS_CONTEXT prior = SetThreadDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
    ~PhysicalCoordinates() { if (prior) SetThreadDpiAwarenessContext(prior); }
};

// A hybrid laptop's default adapter need not own the requested display.
winrt::com_ptr<IDXGIOutput> outputFor(HMONITOR monitor, winrt::com_ptr<IDXGIAdapter1>& adapter) {
    winrt::com_ptr<IDXGIFactory1> factory;
    winrt::check_hresult(CreateDXGIFactory1(IID_PPV_ARGS(factory.put())));
    for (UINT i = 0;; ++i) {
        winrt::com_ptr<IDXGIAdapter1> candidate;
        HRESULT hr = factory->EnumAdapters1(i, candidate.put());
        if (hr == DXGI_ERROR_NOT_FOUND) break;
        winrt::check_hresult(hr);
        for (UINT j = 0;; ++j) {
            winrt::com_ptr<IDXGIOutput> output;
            hr = candidate->EnumOutputs(j, output.put());
            if (hr == DXGI_ERROR_NOT_FOUND) break;
            winrt::check_hresult(hr);
            DXGI_OUTPUT_DESC desc{};
            winrt::check_hresult(output->GetDesc(&desc));
            if (desc.AttachedToDesktop && desc.Monitor == monitor) {
                adapter = std::move(candidate);
                return output;
            }
        }
    }
    return {};
}

class Grabber {
    PhysicalCoordinates coordinates;
    winrt::com_ptr<ID3D11Device> device;
    winrt::com_ptr<ID3D11DeviceContext> context;
    winrt::com_ptr<ID3D11Texture2D> staging;
    winrt::com_ptr<IDXGIOutputDuplication> duplicate;
    GraphicsCaptureItem item{ nullptr };
    Direct3D11CaptureFramePool pool{ nullptr };
    GraphicsCaptureSession session{ nullptr };
    std::shared_ptr<std::atomic_bool> closed = std::make_shared<std::atomic_bool>();
    std::shared_ptr<winrt::handle> signal = std::make_shared<winrt::handle>(CreateEventW(nullptr,FALSE,FALSE,nullptr));
    SizeInt32 size{};
    D3D11_BOX box{};
    HMONITOR fixedMonitor{};
    RECT fixedBounds{};

public:
    Frame pixels;
    HANDLE ready() const noexcept { return signal->get(); }
    ~Grabber() {
        try { if (session) session.Close(); } catch (...) {}
        try { if (pool) pool.Close(); } catch (...) {}
    }

    void open(Source source, bool video) {
        if (bool(source.monitor) == bool(source.window)) throw winrt::hresult_invalid_argument();
        if (!*signal) throw winrt::hresult_error(E_OUTOFMEMORY);
        if (!GraphicsCaptureSession::IsSupported())
            throw winrt::hresult_error(HRESULT_FROM_WIN32(ERROR_NOT_SUPPORTED));
        auto factory = winrt::get_activation_factory<GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
        constexpr auto id = winrt::guid_of<GraphicsCaptureItem>();
        winrt::check_hresult(source.monitor
            ? factory->CreateForMonitor(source.monitor, id, winrt::put_abi(item))
            : factory->CreateForWindow(source.window, id, winrt::put_abi(item)));
        item.Closed([flag = closed, event = signal](auto&&, auto&&) noexcept {
            flag->store(true);
            SetEvent(event->get());
        });
        size = item.Size();
        winrt::com_ptr<IDXGIAdapter1> adapter;
        winrt::com_ptr<IDXGIOutput> output;
        if (source.monitor) {
            MONITORINFO info{};
            info.cbSize = sizeof(info);
            if (!GetMonitorInfoW(source.monitor, &info) ||
                !detail::physical(info.rcMonitor, size.Width, size.Height))
                throw winrt::hresult_error(HRESULT_FROM_WIN32(ERROR_INVALID_STATE));
            output = outputFor(source.monitor, adapter);
            if (video) { fixedMonitor = source.monitor; fixedBounds = info.rcMonitor; }
        }
        if (!detail::regionBox(source.crop,size.Width,size.Height,video,box)) throw winrt::hresult_invalid_argument();
        if (int64_t(size.Width) * size.Height > 33554432)
            throw winrt::hresult_error(HRESULT_FROM_WIN32(ERROR_FILE_TOO_LARGE));
        pixels.width = int(box.right-box.left);
        pixels.height = int(box.bottom-box.top);
        pixels.bgra.resize(size_t(pixels.width) * pixels.height * 4);
        HRESULT created = D3D11CreateDevice(adapter.get(), adapter ? D3D_DRIVER_TYPE_UNKNOWN : D3D_DRIVER_TYPE_HARDWARE,
            nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION, device.put(), nullptr, context.put());
        if (created == DXGI_ERROR_UNSUPPORTED) {
            // Software rendering still goes through the original WGC item.
            output = nullptr;
            created = D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                nullptr, 0, D3D11_SDK_VERSION, device.put(), nullptr, context.put());
        }
        winrt::check_hresult(created);
        D3D11_TEXTURE2D_DESC desc{};
        desc.Width = UINT(pixels.width);
        desc.Height = UINT(pixels.height);
        desc.ArraySize = desc.MipLevels = desc.SampleDesc.Count = 1;
        desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        desc.Usage = D3D11_USAGE_STAGING;
        desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        winrt::check_hresult(device->CreateTexture2D(&desc, nullptr, staging.put()));
        try {
            start(video);
        } catch (const winrt::hresult_error& error) {
            if (!detail::mayDuplicate(error.code(), bool(output), video) || closed->load()) throw;
            if (session) session.Close();
            if (pool) pool.Close();
            session = nullptr;
            pool = nullptr;
            DXGI_OUTPUT_DESC checked{};
            winrt::check_hresult(output->GetDesc(&checked));
            if (!checked.AttachedToDesktop || checked.Monitor != source.monitor ||
                checked.Rotation != DXGI_MODE_ROTATION_IDENTITY ||
                !detail::physical(checked.DesktopCoordinates, size.Width, size.Height)) throw;
            winrt::check_hresult(output.as<IDXGIOutput1>()->DuplicateOutput(device.get(), duplicate.put()));
        }
    }

    void suspend() {
        session.Close();
        session = nullptr;
        pool.Close();
        pool = nullptr;
    }

    void start(bool video) {
        if (closed->load()) throw winrt::hresult_error(RO_E_CLOSED);
        winrt::Windows::Foundation::IInspectable inspectable{ nullptr };
        winrt::check_hresult(CreateDirect3D11DeviceFromDXGIDevice(device.as<IDXGIDevice>().get(),
            reinterpret_cast<IInspectable**>(winrt::put_abi(inspectable))));
        pool = Direct3D11CaptureFramePool::CreateFreeThreaded(
            inspectable.as<winrt::Windows::Graphics::DirectX::Direct3D11::IDirect3DDevice>(),
            winrt::Windows::Graphics::DirectX::DirectXPixelFormat::B8G8R8A8UIntNormalized, 2, size);
        pool.FrameArrived([event = signal](auto&&, auto&&) noexcept { SetEvent(event->get()); });
        session = pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled(video);
        session.StartCapture();
    }

    bool read(bool changesOnly = false) {
        if (closed->load()) throw winrt::hresult_error(RO_E_CLOSED);
        if (fixedMonitor) {
            MONITORINFO info{};
            info.cbSize = sizeof(info);
            if (!GetMonitorInfoW(fixedMonitor,&info) || !EqualRect(&info.rcMonitor,&fixedBounds))
                throw winrt::hresult_error(HRESULT_FROM_WIN32(ERROR_INVALID_STATE));
        }
        if (duplicate) {
            DXGI_OUTDUPL_FRAME_INFO info{};
            winrt::com_ptr<IDXGIResource> resource;
            HRESULT hr = duplicate->AcquireNextFrame(0, &info, resource.put());
            if (hr == DXGI_ERROR_WAIT_TIMEOUT) return false;
            winrt::check_hresult(hr);
            struct Lease {
                IDXGIOutputDuplication* owner;
                ~Lease() { owner->ReleaseFrame(); }
            } release{ duplicate.get() };
            if (info.ProtectedContentMaskedOut) throw winrt::hresult_error(E_ACCESSDENIED);
            if (!info.LastPresentTime.QuadPart) return false;
            return transfer(resource.as<ID3D11Texture2D>().get(), changesOnly);
        }
        auto frame = pool.TryGetNextFrame();
        if (!frame) {
            winrt::check_hresult(device->GetDeviceRemovedReason());
            return false;
        }
        // The two-slot pool may already contain a newer image after a slow
        // scroll callback. Consume the newest, never spin draining a live feed.
        if (changesOnly) {
            if (auto latest = pool.TryGetNextFrame()) {
                frame.Close();
                frame = std::move(latest);
            }
        }
        // Never read a stale part of the texture after resize or mode change.
        if (frame.ContentSize().Width != size.Width || frame.ContentSize().Height != size.Height)
            throw winrt::hresult_error(HRESULT_FROM_WIN32(ERROR_INVALID_STATE));
        auto access = frame.Surface().as<::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess>();
        winrt::com_ptr<ID3D11Texture2D> texture;
        winrt::check_hresult(access->GetInterface(IID_PPV_ARGS(texture.put())));
        bool changed = transfer(texture.get(), changesOnly);
        frame.Close();
        return changed;
    }

    bool transfer(ID3D11Texture2D* texture, bool changesOnly) {
        D3D11_TEXTURE2D_DESC desc{};
        texture->GetDesc(&desc);
        if (desc.Format != DXGI_FORMAT_B8G8R8A8_UNORM || desc.Width < box.right || desc.Height < box.bottom ||
            (duplicate && (desc.Width != UINT(size.Width) || desc.Height != UINT(size.Height))))
            throw winrt::hresult_error(HRESULT_FROM_WIN32(ERROR_INVALID_STATE));
        context->CopySubresourceRegion(staging.get(), 0, 0, 0, 0, texture, 0, &box);
        D3D11_MAPPED_SUBRESOURCE mapped{};
        winrt::check_hresult(context->Map(staging.get(), 0, D3D11_MAP_READ, 0, &mapped));
        HRESULT status = detail::copyRows(pixels, mapped.pData, mapped.RowPitch, changesOnly);
        context->Unmap(staging.get(), 0);
        winrt::check_hresult(status);
        return status == S_OK;
    }

    void first(std::stop_token stop) {
        const auto deadline = Clock::now() + 3s;
        while (!stop.stop_requested()) {
            if (read()) return;
            if (Clock::now() >= deadline) throw winrt::hresult_error(HRESULT_FROM_WIN32(ERROR_TIMEOUT));
            WaitForSingleObject(ready(), 10);
        }
        throw winrt::hresult_error(detail::cancelled);
    }
};
}

HRESULT capture(Source source, Frame& out, std::stop_token stop) noexcept {
    out = {};
    if (stop.stop_requested()) return detail::cancelled;
    try {
        Grabber grab;
        grab.open(source, false);
        grab.first(stop);
        if (stop.stop_requested()) return detail::cancelled;
        out = std::move(grab.pixels);
        return S_OK;
    } catch (...) { return winrt::to_hresult(); }
}

HRESULT scroll(Source source, const std::function<void(Frame&&)>& onFrame, std::stop_token stop,
               const std::atomic_uint* cadenceMs) noexcept {
    if (stop.stop_requested()) return detail::cancelled;
    if (!onFrame) return E_INVALIDARG;
    try {
        winrt::handle wake(CreateEventW(nullptr, TRUE, FALSE, nullptr));
        if (!wake) return HRESULT_FROM_WIN32(GetLastError());
        std::stop_callback cancel(stop, [&]() noexcept { SetEvent(wake.get()); });
        Grabber grab;
        grab.open(source, false);
        grab.first(stop);
        bool changed = true;
        unsigned quiet{};
        while (!stop.stop_requested()) {
            const auto start = Clock::now();
            if (changed) {
                Frame snapshot = grab.pixels;
                if (stop.stop_requested()) break;
                onFrame(std::move(snapshot));
            }
            if (stop.stop_requested()) break;
            const auto target = cadenceMs ? std::clamp(cadenceMs->load(),25u,100u) : 33u;
            const auto interval = quiet >= 6 ? 110ms : std::chrono::milliseconds(target);
            auto delay = std::chrono::ceil<std::chrono::milliseconds>(start + interval - Clock::now());
            // While quiet, wake immediately on the next WGC frame rather than
            // letting the first part of a new scroll burst fall out of the pool.
            HANDLE events[]{ wake.get(), grab.ready() };
            const DWORD wait = WaitForMultipleObjects(quiet >= 6 ? 2 : 1, events, FALSE, DWORD(std::max(delay, 1ms).count()));
            if (wait == WAIT_OBJECT_0) break;
            if (wait == WAIT_FAILED) return HRESULT_FROM_WIN32(GetLastError());
            if (stop.stop_requested()) break;
            changed = grab.read(true);
            quiet = changed ? 0u : (wait == WAIT_OBJECT_0 + 1 ? 0u : std::min(quiet + 1, 6u));
        }
        return detail::cancelled;
    } catch (...) { return winrt::to_hresult(); }
}

HRESULT record(Source source, const std::wstring& path, unsigned fps,
               const std::atomic_bool& finish, std::stop_token stop, Audio audio,
               const std::atomic_bool* paused, const Recording* settings) noexcept {
    if (stop.stop_requested() || finish.load()) return detail::cancelled;
    if (IsRectEmpty(&source.crop) || source.crop.left<0 || source.crop.top<0) return E_INVALIDARG;
    if (path.empty() || path.find(L'\0') != path.npos || fps == 0 || fps > 120) return E_INVALIDARG;
    try {
        auto dot = path.rfind(L'.');
        if (dot == path.npos) return E_INVALIDARG;
        const wchar_t* ext = path.c_str() + dot;
        bool animated = !_wcsicmp(ext, L".gif") || !_wcsicmp(ext, L".apng") || !_wcsicmp(ext, L".webp");
        if (animated) {
            if (audio != Audio::Silent) return E_INVALIDARG;
            fps = 12;
        } else if (_wcsicmp(ext, L".mp4")) return E_INVALIDARG;
        if (!detail::localTarget(path)) return E_ACCESSDENIED;
        Grabber grab;
        grab.open(source, true);
        grab.first(stop);
        if (stop.stop_requested() || finish.load()) return detail::cancelled;
        const Recording options = settings ? *settings : Recording{};
        const unsigned ceiling = animated ? 30u : 600u;
        const unsigned limit = options.maxSeconds ? std::min(ceiling, options.maxSeconds) : ceiling;
        const int width = animated ? grab.pixels.width : (grab.pixels.width + 1) & ~1;
        const int height = animated ? grab.pixels.height : (grab.pixels.height + 1) & ~1;
        detail::FrameClock timer(fps, limit);
        auto next = [&](std::span<unsigned char> dst, int64_t& start, int64_t& duration,
                        const detail::SuspendAudio& sound) {
            auto suspend = [&](bool pause, int64_t timestamp) {
                if (pause) {
                    if (sound) sound(true, timestamp);
                    grab.suspend();
                } else {
                    grab.start(true);
                    grab.first(stop);
                    if (sound) sound(false, timestamp);
                }
            };
            HRESULT hr = timer.wait(finish, paused, stop, start, duration, suspend);
            if (hr != S_OK) return hr;
            grab.read(); // WGC can omit unchanged frames.
            return detail::pack(grab.pixels, width, height, dst);
        };
        if (audio == Audio::Silent) {
            auto silent = [&](std::span<unsigned char> dst, int64_t& start, int64_t& duration) {
                return next(dst, start, duration, {});
            };
            if (animated) return detail::animate(path, width, height, silent, stop);
            return detail::encode(path, width, height, fps, silent, stop);
        }
        return detail::recordAv(path, width, height, fps, next, audio, stop, options);
    } catch (...) { return winrt::to_hresult(); }
}
}
