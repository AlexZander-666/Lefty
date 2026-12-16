#pragma once
#include <windows.h>
#include <windowsx.h>
#include <dcomp.h>
#include <wrl/client.h>
#pragma comment(lib, "dcomp")

namespace lefty::ui {
// A private icon-only layered source lets DWM animate the mark independently
// without starting a D3D device or moving the live editor and its caret.
class Jump {
    template <typename T> using Ptr = Microsoft::WRL::ComPtr<T>;
    HWND sprite{};
    Ptr<IDCompositionDevice> device;
    Ptr<IDCompositionTarget> target;
    Ptr<IDCompositionVisual> visual;
public:
    Jump() = default;
    Jump(const Jump&) = delete;
    Jump& operator=(const Jump&) = delete;
    ~Jump() { stop(); }
    void stop() {
        visual.Reset();
        target.Reset();
        device.Reset();
        if (sprite) DestroyWindow(sprite);
        sprite = nullptr;
    }
    bool start(HWND window, HICON icon, COLORREF paper, int dpi) {
        stop();
        if (!icon) return false;
        auto px = [dpi](int n) { return MulDiv(n, dpi, 96); };
        int size = px(42);
        sprite = CreateWindowExW(WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW, L"STATIC", L"",
            WS_POPUP, 0, 0, size, size, nullptr, nullptr, GetModuleHandleW(nullptr), nullptr);
        if (!sprite) return false;
        HDC dc = CreateCompatibleDC(nullptr);
        BITMAPINFO bmi{};
        bmi.bmiHeader = {sizeof(BITMAPINFOHEADER), size, -size, 1, 32, BI_RGB};
        void* bits{};
        auto bitmap = CreateDIBSection(dc, &bmi, DIB_RGB_COLORS, &bits, nullptr, 0);
        if (!dc || !bitmap) {
            if (bitmap) DeleteObject(bitmap);
            if (dc) DeleteDC(dc);
            stop();
            return false;
        }
        auto old = SelectObject(dc, bitmap);
        RECT r{0,0,size,size};
        SetDCBrushColor(dc, paper);
        FillRect(dc, &r, GetStockBrush(DC_BRUSH));
        DrawIconEx(dc, px(9), px(9), icon, px(24), px(24), 0, nullptr, DI_NORMAL);
        POINT src{};
        SIZE sz{size,size};
        BOOL ready = UpdateLayeredWindow(sprite, nullptr, nullptr, &sz, dc, &src, 0, nullptr, ULW_OPAQUE);
        SelectObject(dc, old);
        DeleteObject(bitmap);
        DeleteDC(dc);
        Ptr<IUnknown> surface;
        Ptr<IDCompositionAnimation> bounce;
        float y = static_cast<float>(px(10)), rise = static_cast<float>(px(6));
        if (!ready || FAILED(DCompositionCreateDevice(nullptr, IID_PPV_ARGS(device.GetAddressOf()))) ||
            FAILED(device->CreateTargetForHwnd(window, FALSE, target.GetAddressOf())) ||
            FAILED(device->CreateVisual(visual.GetAddressOf())) ||
            FAILED(device->CreateSurfaceFromHwnd(sprite, surface.GetAddressOf())) ||
            FAILED(device->CreateAnimation(bounce.GetAddressOf())) ||
            FAILED(bounce->AddCubic(0, y, -8.f*rise, 16.f*rise, 0)) ||
            FAILED(bounce->End(0.5, y)) ||
            FAILED(visual->SetOffsetX(y)) || FAILED(visual->SetOffsetY(bounce.Get())) ||
            FAILED(visual->SetContent(surface.Get())) || FAILED(target->SetRoot(visual.Get())) ||
            FAILED(device->Commit())) {
            stop();
            return false;
        }
        return true;
    }
};
}
