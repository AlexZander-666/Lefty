#include "pins.h"
#include "imageload.h"
#include "imageops.h"
#include <windowsx.h>
#include <algorithm>
#include <array>
#include <cmath>
#include <memory>

#pragma comment(lib, "gdi32.lib")
#pragma comment(lib, "user32.lib")

namespace lefty::media {
namespace {
enum Command : int {
    None, Smaller, Original, Larger, More, Copy, Close, Save, Thumbnail, Rotate, Mirror, Flip,
    Opaque, High, Medium, Low, PassThrough, Fit
};
constexpr wchar_t pinClass[] = L"Lefty.Native.PicturePin";
struct Picture;
thread_local std::vector<std::shared_ptr<Picture>> live;

RECT workArea(RECT rect) {
    MONITORINFO monitor{};
    monitor.cbSize = sizeof(monitor);
    if (!GetMonitorInfoW(MonitorFromRect(&rect, MONITOR_DEFAULTTONEAREST), &monitor))
        return {0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN)};
    return monitor.rcWork;
}
int width(RECT r) { return r.right - r.left; }
int height(RECT r) { return r.bottom - r.top; }
POINT center(RECT r) { return {r.left + width(r) / 2, r.top + height(r) / 2}; }

struct Picture : std::enable_shared_from_this<Picture> {
    Frame image;
    HWND window{};
    bool english{}, through{}, thumbnail{}, dragging{}, panning{};
    unsigned dpi = 96;
    DWORD theme{};
    int opacity = 100;
    double scale = 1;
    POINT offset{}, pressed{}, origin{}, initialOffset{};
    RECT viewport{}, target{};
    std::array<RECT, Close + 1> buttons{};
    Command hover{};
    const wchar_t* feedback{};

    int px(int value) const { return MulDiv(value, int(dpi), 96); }
    const wchar_t* tr(const wchar_t* zh, const wchar_t* en) const { return english ? en : zh; }
    RECT bounds() const {
        RECT rect{};
        GetWindowRect(window, &rect);
        return rect;
    }
    double fit(RECT area) const {
        return std::clamp(std::min((width(area) * .88 - px(8)) / image.width,
                                   (height(area) * .85 - px(38)) / image.height), .001, 1.);
    }
    double display() const {
        return thumbnail ? std::min({scale, double(px(208)) / image.width, double(px(110)) / image.height}) : scale;
    }
    void placeImage() {
        int w = std::max(1, int(std::lround(image.width * display())));
        int h = std::max(1, int(std::lround(image.height * display())));
        offset.x = std::clamp(offset.x, 0L, LONG(std::max(0, w - width(viewport))));
        offset.y = std::clamp(offset.y, 0L, LONG(std::max(0, h - height(viewport))));
        LONG left = viewport.left + std::max(0, (width(viewport) - w) / 2) - offset.x;
        LONG top = viewport.top + std::max(0, (height(viewport) - h) / 2) - offset.y;
        target = {left, top, left + w, top + h};
    }
    void layout(POINT anchor, bool pointer, bool keep = false) {
        auto old = bounds();
        auto work = workArea(old);
        POINT cursor = anchor;
        ScreenToClient(window, &cursor);
        auto placed = arrange(old, work, anchor, cursor, pointer, keep);
        SetWindowPos(window, HWND_TOPMOST, placed.left, placed.top, width(placed), height(placed), SWP_NOACTIVATE);
        if (window) InvalidateRect(window, nullptr, FALSE);
    }
    RECT arrange(RECT old, RECT work, POINT anchor, POINT cursor, bool pointer, bool keep) {
        double u = .5, v = .5;
        if (pointer && width(target) && height(target)) {
            u = std::clamp(double(cursor.x - target.left) / width(target), 0., 1.);
            v = std::clamp(double(cursor.y - target.top) / height(target), 0., 1.);
        }
        int w = std::min(width(work), std::max(px(264), std::min(width(work) * 9 / 10,
                         int(std::lround(image.width * display())) + px(8))));
        int h = std::min(height(work), std::max(px(54), std::min(height(work) * 9 / 10,
                         int(std::lround(image.height * display())) + px(38))));
        viewport = {px(4), px(34), w - px(4), h - px(4)};
        LONG x = anchor.x - w / 2, y = anchor.y - h / 2;
        if (keep) { x = old.left; y = old.top; }
        else if (pointer) {
            x = anchor.x - px(4) - LONG(std::lround(u * width(viewport)));
            y = anchor.y - px(34) - LONG(std::lround(v * height(viewport)));
        }
        x = std::clamp(x, work.left, work.right - w);
        y = std::clamp(y, work.top, work.bottom - h);
        if (!keep) offset = {};
        placeImage();
        if (pointer) {
            offset.x = x + target.left + LONG(std::lround(u * width(target))) - anchor.x;
            offset.y = y + target.top + LONG(std::lround(v * height(target))) - anchor.y;
            placeImage();
        }
        buttons[Smaller] = {0, 0, px(30), px(31)};
        buttons[Original] = {px(30), 0, px(85), px(31)};
        buttons[Larger] = {px(85), 0, px(115), px(31)};
        buttons[More] = {w - px(126), 0, w - px(96), px(31)};
        buttons[Copy] = {w - px(96), 0, w - px(30), px(31)};
        buttons[Close] = {w - px(30), 0, w, px(31)};
        return {x, y, x + w, y + h};
    }
    void zoom(double factor, POINT anchor) {
        thumbnail = false;
        scale = std::clamp(scale * factor, std::min(.05, fit(workArea(bounds()))), 4.);
        layout(anchor, true);
    }
    void transparent(bool on) {
        auto style = GetWindowLongPtrW(window, GWL_EXSTYLE);
        LONG_PTR mask = WS_EX_TRANSPARENT | WS_EX_NOACTIVATE;
        SetWindowLongPtrW(window, GWL_EXSTYLE, on ? style | mask : style & ~mask);
        through = on;
        hover = None;
        SetLayeredWindowAttributes(window, 0, BYTE((on ? std::min(opacity, 65) : opacity) * 255 / 100), LWA_ALPHA);
        InvalidateRect(window, nullptr, FALSE);
    }
    void report(const wchar_t* message) {
        if (!window) return;
        feedback = message;
        SetTimer(window, 1, 1800, nullptr);
        InvalidateRect(window, nullptr, FALSE);
    }
    void menu(POINT pt) {
        HMENU popup = CreatePopupMenu();
        if (!popup) return;
        auto item = [&](int id, const wchar_t* zh, const wchar_t* en, bool checked = false) {
            AppendMenuW(popup, MF_STRING | (checked ? MF_CHECKED : 0), id, tr(zh, en));
        };
        auto separator = [&]() { AppendMenuW(popup, MF_SEPARATOR, 0, nullptr); };
        item(Copy, L"复制图片\tCtrl+C", L"Copy image\tCtrl+C");
        item(Save, L"保存 PNG 到「图片\\Lefty」\tCtrl+S", L"Save PNG to Pictures / Lefty\tCtrl+S");
        separator();
        item(Larger, L"放大\t+", L"Zoom in\t+");
        item(Smaller, L"缩小\t−", L"Zoom out\t−");
        item(Original, L"原始大小\tCtrl+0", L"Actual size\tCtrl+0");
        item(Fit, L"适应屏幕", L"Fit to screen");
        item(Thumbnail, L"缩略图\t双击", L"Thumbnail\tDouble-click", thumbnail);
        separator();
        item(Rotate, L"顺时针旋转 90°\tR", L"Rotate 90° clockwise\tR");
        item(Mirror, L"水平翻转\tH", L"Flip horizontally\tH");
        item(Flip, L"垂直翻转\tV", L"Flip vertically\tV");
        separator();
        item(Opaque, L"不透明度 100%", L"Opacity 100%", opacity == 100);
        item(High, L"不透明度 85%", L"Opacity 85%", opacity == 85);
        item(Medium, L"不透明度 65%", L"Opacity 65%", opacity == 65);
        item(Low, L"不透明度 40%", L"Opacity 40%", opacity == 40);
        item(PassThrough, L"点击穿透（从托盘恢复贴图）", L"Click through (restore from tray)");
        separator();
        item(Close, L"关闭贴图\tEsc", L"Close pin\tEsc");
        int choice = TrackPopupMenu(popup, TPM_RETURNCMD | TPM_RIGHTBUTTON,
                                    pt.x, pt.y, 0, window, nullptr);
        DestroyMenu(popup);
        if (window && choice) run(Command(choice));
    }
    void run(Command action, bool copyClose = false) {
        auto focus = center(bounds());
        switch (action) {
        case Smaller: zoom(1. / 1.2, focus); return;
        case Larger: zoom(1.2, focus); return;
        case Original: thumbnail = false; scale = 1; break;
        case Fit: thumbnail = false; scale = fit(workArea(bounds())); break;
        case Thumbnail: thumbnail = !thumbnail; break;
        case Rotate: case Mirror: case Flip:
            if (FAILED(detail::transform(image, action - Rotate + 1))) {
                report(tr(L"无法处理", L"Failed")); return;
            }
            break;
        case Opaque: case High: case Medium: case Low: {
            constexpr int opacityLevels[]{100, 85, 65, 40};
            opacity = opacityLevels[action - Opaque];
            transparent(false);
            return;
        }
        case More: {
            auto pt = center(buttons[More]);
            ClientToScreen(window, &pt);
            menu(pt);
            return;
        }
        case PassThrough: transparent(true); return;
        case Close: DestroyWindow(window); return;
        case Copy:
            if (FAILED(copyDib(window, image))) report(tr(L"复制失败", L"Busy"));
            else if (copyClose) DestroyWindow(window);
            return;
        case Save:
            if (FAILED(savePng(image))) report(tr(L"保存失败", L"Failed"));
            return;
        default: return;
        }
        layout(focus, false);
    }
    Command hit(POINT pt) const {
        for (int i = Smaller; i <= Close; ++i) if (PtInRect(&buttons[i], pt)) return Command(i);
        return None;
    }
    void paint(HDC dc, RECT area) const {
        auto brush = static_cast<HBRUSH>(GetStockObject(DC_BRUSH));
        COLORREF ink = theme==1 ? RGB(244,244,244) : theme==2 ? RGB(48,45,38) : RGB(32,32,32);
        COLORREF paper = theme==1 ? RGB(35,35,35) : theme==2 ? RGB(247,243,232) : RGB(255,255,255);
        COLORREF layer = theme==1 ? RGB(54,54,54) : theme==2 ? RGB(236,230,215) : RGB(241,241,241);
        SetDCBrushColor(dc, paper);
        FillRect(dc, &area, brush);
        SetDCBrushColor(dc, through ? RGB(213, 121, 20) : ink);
        FrameRect(dc, &area, brush);
        int state = SaveDC(dc);
        IntersectClipRect(dc, viewport.left, viewport.top, viewport.right, viewport.bottom);
        BITMAPINFO bi{};
        auto& h = bi.bmiHeader;
        h.biSize = sizeof(h);
        h.biWidth = image.width;
        h.biHeight = -image.height;
        h.biPlanes = 1;
        h.biBitCount = 32;
        SetStretchBltMode(dc, HALFTONE);
        SetBrushOrgEx(dc, 0, 0, nullptr);
        StretchDIBits(dc, target.left, target.top, width(target), height(target),
                      0, 0, image.width, image.height, image.bgra.data(), &bi, DIB_RGB_COLORS, SRCCOPY);
        RestoreDC(dc, state);
        auto font = CreateFontW(-px(14), 0, 0, 0, FW_MEDIUM, 0, 0, 0, DEFAULT_CHARSET,
                                0, 0, CLEARTYPE_QUALITY, 0, L"Segoe UI");
        auto old = SelectObject(dc, font);
        SetBkMode(dc, TRANSPARENT);
        wchar_t percent[20]{};
        swprintf_s(percent, L"%.0f%%", 100 * display());
        const wchar_t* labels[]{L"", L"−", thumbnail ? tr(L"还原", L"Restore") : percent, L"+",
                                L"•••", feedback ? feedback : tr(L"复制截图", L"Copy"), L"×"};
        if (through) {
            RECT label{0, 0, area.right, px(32)};
            SetTextColor(dc, ink);
            DrawTextW(dc, tr(L"已穿透 · 右击托盘选择「恢复贴图」", L"Click through · Restore from tray"),
                      -1, &label, DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS | DT_NOPREFIX);
        } else for (int i = Smaller; i <= Close; ++i) {
            auto button = buttons[i];
            InflateRect(&button,-px(2),-px(2));
            if (i == hover || i == Copy) {
                SetDCBrushColor(dc, i == hover ? ink : layer);
                FillRect(dc, &button, brush);
            }
            SetTextColor(dc, i == hover ? paper : ink);
            DrawTextW(dc, labels[i], -1, &button, DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX);
        }
        SelectObject(dc, old);
        DeleteObject(font);
    }
    void down(POINT pt) {
        if (auto action = hit(pt)) {
            run(thumbnail && action == Original ? Thumbnail : action);
            return;
        }
        auto rect = bounds();
        origin = {rect.left, rect.top};
        initialOffset = offset;
        pressed = pt;
        ClientToScreen(window, &pressed);
        panning = PtInRect(&viewport, pt) &&
            (width(target) > width(viewport) || height(target) > height(viewport));
        dragging = true;
        SetCapture(window);
    }
    void move(POINT pt) {
        if (!dragging) {
            auto next = hit(pt);
            if (next != hover) {
                hover = next;
                TRACKMOUSEEVENT leave{sizeof(leave), TME_LEAVE, window, 0};
                TrackMouseEvent(&leave);
                InvalidateRect(window, nullptr, FALSE);
            }
            SetCursor(LoadCursorW(nullptr, next ? IDC_HAND : IDC_SIZEALL));
            return;
        }
        ClientToScreen(window, &pt);
        int dx = pt.x - pressed.x, dy = pt.y - pressed.y;
        if (panning) {
            offset = {initialOffset.x - dx, initialOffset.y - dy};
            placeImage();
            InvalidateRect(window, nullptr, FALSE);
        } else {
            SetWindowPos(window, nullptr, origin.x + dx, origin.y + dy, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        }
    }
    void key(WPARAM keyCode) {
        bool ctrl = GetKeyState(VK_CONTROL) < 0;
        if (keyCode == VK_ESCAPE) run(Close);
        else if (ctrl && keyCode == 'C') run(Copy, GetKeyState(VK_SHIFT) < 0);
        else if (ctrl && keyCode == 'S') run(Save);
        else if (ctrl && keyCode == '0') run(Original);
        else if (keyCode == VK_OEM_PLUS || keyCode == VK_ADD) run(Larger);
        else if (keyCode == VK_OEM_MINUS || keyCode == VK_SUBTRACT) run(Smaller);
        else if (keyCode == 'R') run(Rotate);
        else if (keyCode == 'H') run(Mirror);
        else if (keyCode == 'V') run(Flip);
        else if (keyCode == VK_APPS) run(More);
    }

    static LRESULT CALLBACK proc(HWND w, UINT msg, WPARAM wp, LPARAM lp) noexcept try {
        if (msg == WM_NCCREATE) {
            auto self = static_cast<Picture*>(reinterpret_cast<CREATESTRUCTW*>(lp)->lpCreateParams);
            self->window = w;
            SetWindowLongPtrW(w, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(self));
        }
        auto ptr = reinterpret_cast<Picture*>(GetWindowLongPtrW(w, GWLP_USERDATA));
        if (!ptr) return DefWindowProcW(w, msg, wp, lp);
        // Nested menus and clipboard operations can dispatch a close command.
        auto p = ptr->shared_from_this();
        POINT pt{GET_X_LPARAM(lp), GET_Y_LPARAM(lp)};
        switch (msg) {
        case WM_NCDESTROY:
            SetWindowLongPtrW(w, GWLP_USERDATA, 0);
            p->window = nullptr;
            std::erase(live, p);
            break;
        case WM_ERASEBKGND: return 1;
        case WM_PAINT: {
            PAINTSTRUCT ps{};
            RECT area{};
            GetClientRect(w, &area);
            auto dc = BeginPaint(w, &ps);
            if (dc) p->paint(dc, area);
            EndPaint(w, &ps);
            return 0;
        }
        case WM_DPICHANGED:
            p->dpi = LOWORD(wp);
            p->layout(center(*reinterpret_cast<RECT*>(lp)), false);
            return 0;
        case WM_DISPLAYCHANGE: p->layout({}, false, true); return 0;
        case WM_MOUSEWHEEL: p->zoom(GET_WHEEL_DELTA_WPARAM(wp) > 0 ? 1.12 : 1. / 1.12, pt); return 0;
        case WM_LBUTTONDOWN: p->down(pt); return 0;
        case WM_LBUTTONDBLCLK: if (PtInRect(&p->viewport, pt)) p->run(Thumbnail); return 0;
        case WM_MOUSEMOVE: p->move(pt); return 0;
        case WM_MOUSELEAVE: p->hover = None; InvalidateRect(w, nullptr, FALSE); return 0;
        case WM_LBUTTONUP:
            if (p->dragging) {
                p->move(pt);
                ReleaseCapture();
                p->layout({}, false, true);
            }
            return 0;
        case WM_CAPTURECHANGED: p->dragging = false; return 0;
        case WM_CONTEXTMENU: p->menu(lp == -1 ? center(p->bounds()) : pt); return 0;
        case WM_KEYDOWN: p->key(wp); return 0;
        case WM_TIMER: KillTimer(w, 1); p->feedback = nullptr; InvalidateRect(w, nullptr, FALSE); return 0;
        }
        return DefWindowProcW(w, msg, wp, lp);
    } catch (...) { return 0; }
};
}

bool pin(const Frame& image, RECT at, bool english) noexcept {
    return pin(image, at, english, 0);
}

bool pin(const Frame& image, RECT at, bool english, DWORD theme) noexcept {
    if (live.size() >= 5) {SetLastError(ERROR_TOO_MANY_OPEN_FILES);return false;}
    if (!detail::isFrame(image) || at.right <= at.left || at.bottom <= at.top) return false;
    try {
        WNDCLASSW cls{};
        cls.style = CS_DBLCLKS;
        cls.hInstance = GetModuleHandleW(nullptr);
        cls.lpfnWndProc = Picture::proc;
        cls.hCursor = LoadCursorW(nullptr, IDC_SIZEALL);
        cls.lpszClassName = pinClass;
        if (!RegisterClassW(&cls) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) return false;
        auto p = std::make_shared<Picture>();
        p->image = image;
        p->english = english;
        p->theme = theme;
        p->scale = std::min({p->fit(workArea(at)), double(width(at)) / image.width, double(height(at)) / image.height});
        live.push_back(p);
        auto w = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_LAYERED, pinClass,
            english ? L"Lefty · Pinned image" : L"左助 · 置顶贴图", WS_POPUP,
            at.left, at.top, width(at), height(at), nullptr, nullptr, cls.hInstance, p.get());
        if (!w) { std::erase(live, p); return false; }
        p->dpi = GetDpiForWindow(w);
        if (!SetLayeredWindowAttributes(w, 0, 255, LWA_ALPHA)) { DestroyWindow(w); return false; }
        p->layout(center(at), false);
        ShowWindow(w, SW_SHOWNOACTIVATE);
        return true;
    } catch (...) { return false; }
}

bool pinsNeedRestore() noexcept {
    return std::any_of(live.begin(),live.end(),[](const auto& p){return p->window && p->through;});
}

void pins(int action) noexcept {
    if (action < 0 || action > 2) return;
    for (size_t i = live.size(); i > 0; --i) {
        if (i > live.size()) continue;
        auto p = live[i - 1];
        if (!p->window) continue;
        if (action == 2) DestroyWindow(p->window);
        else if (!action) ShowWindow(p->window, SW_HIDE);
        else {
            p->transparent(false);
            p->layout({}, false, true);
            ShowWindow(p->window, SW_SHOWNOACTIVATE);
        }
    }
}

#ifdef LEFTY_MEDIA_TESTING
// Off-screen only: no registered windows, hotkeys, clipboard or user files.
bool checkPinLayout() {
    Picture p;
    p.image = {{}, 360, 240};
    p.image.bgra.assign(360 * 240 * 4, 0);
    for (size_t i = 0; i < p.image.bgra.size(); i += 4)
        p.image.bgra[i < p.image.bgra.size() / 2 ? i + 2 : i] = 255;
    RECT work{-1560, -200, -200, 800};
    for (auto scale : {96u, 120u, 144u, 192u}) {
        for (bool english : {false, true}) for (auto theme : {0u,1u,2u}) {
            p.theme=theme;
            p.dpi = scale;
            p.english = english;
            p.scale = 1;
            auto at = p.arrange({}, work, {-205, 794}, {}, false, false);
            if (at.left < work.left || at.right > work.right || at.bottom > work.bottom ||
                width(p.target) != 360 || height(p.target) != 240) return false;
            for (int i = Smaller; i <= Close; ++i)
                if (p.hit(center(p.buttons[i])) != i) return false;
            const RECT area{0, 0, width(at), height(at)};
            HDC dc = CreateCompatibleDC(nullptr);
            if (!dc) return false;
            BITMAPINFO info{};
            info.bmiHeader = { sizeof(BITMAPINFOHEADER), area.right, -area.bottom, 1, 32, BI_RGB };
            void* bits{};
            auto bmp = CreateDIBSection(dc, &info, DIB_RGB_COLORS, &bits, nullptr, 0);
            if (!bmp) { DeleteDC(dc); return false; }
            auto before = SelectObject(dc, bmp);
            p.paint(dc, area);
            auto top = GetPixel(dc, p.target.left + 10, p.target.top + 10);
            auto bottom = GetPixel(dc, p.target.left + 10, p.target.bottom - 10);
            SelectObject(dc, before);
            DeleteObject(bmp);
            DeleteDC(dc);
            if (top != RGB(255, 0, 0) || bottom != RGB(0, 0, 255)) return false;
            auto cursor = center(p.target);
            POINT anchor{cursor.x + at.left, cursor.y + at.top};
            p.scale = 4.;
            auto zoomed = p.arrange(at, work, anchor, cursor, true, false);
            if (zoomed.left < work.left || zoomed.right > work.right || zoomed.bottom > work.bottom) return false;
            p.offset = {100000, 100000};
            p.placeImage();
            if (p.target.right != p.viewport.right || p.target.bottom != p.viewport.bottom) return false;
            p.thumbnail = true;
            p.arrange(at, work, anchor, cursor, false, false);
            if (width(p.target) > p.px(208) || height(p.target) > p.px(110)) return false;
            p.thumbnail = false;
        }
    }
    return true;
}
#endif
}
