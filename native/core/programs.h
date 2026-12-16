#pragma once
#include <windows.h>
#include <atomic>
#include <cstdint>
#include <functional>
#include <memory>
#include <optional>
#include <span>
#include <stop_token>
#include <string>
#include <string_view>
#include <vector>

// Native port of Luobi/BcuCore.cs and UninstallService.cs. Based on
// Bulk Crap Uninstaller 30da609, Copyright 2017 Marcin Szeniak, Apache-2.0.
// See docs/licenses/BCU.md and BCU-NOTICE.txt for sources and modifications.
namespace lefty::core::apps {
using std::wstring;
using std::wstring_view;

struct App {
    bool machine{}, wow{};
    wstring key, name, version, publisher, command, location;
    bool protectedEntry{}, windowsInstaller{};
    bool operator==(const App&) const = default;
};
struct System {
    wstring windows, system, self;
};
enum class Role { Other, Installer, Uninstaller, Silent, Invalid };
enum class Route { Blocked, Interactive, Msi, Nsis, Shared, Install, Silent, Direct };
struct FileId {
    DWORD volume{}, high{}, low{};
    bool operator==(const FileId&) const = default;
};
struct Plan {
    wstring file, args;
    Route route = Route::Blocked;
    Role role = Role::Other;
    FileId id;
    std::uint64_t size{}, modified{};
    bool locationConfirmed = true;
    FileId provider{};
    std::uint64_t providerModified{},providerSize{};
    bool allowed() const noexcept;
    bool operator==(const Plan&) const = default;
};
struct Node {
    wstring relative;
    FileId id;
    std::uint64_t created{}, modified{}, size{};
    DWORD flags{};
    bool operator==(const Node&) const = default;
};
struct Watch {
    virtual bool stable() const noexcept = 0;
    virtual ~Watch() = default;
};
struct Item {
    wstring path;
    // A registry item carries the last-write timestamp, not registry data.
    FileId id;
    std::uint64_t stamp{};
    bool registry{}, machine{}, wow{};
    wstring evidence;
    bool direct{}, trusted{};
    std::vector<Node> entries;
    std::shared_ptr<const Watch> parent;
    bool operator==(const Item&) const = default;
};
struct Review {
    App app;
    Plan plan;
    std::vector<Item> items;
    bool incomplete{};
};
struct Roots {
    std::vector<wstring> programs, data, protectedPaths;
    struct Alias { wstring physical, logical; };
    std::vector<Alias> aliases;
};
struct Exit {
    DWORD code{};
    bool worker{};
};
enum class Status {
    Blocked, Changed, Failed, Stopped, Cancelled, Restart, Installed, Unknown, MissingAfterError, Removed
};
struct Report {
    Status status = Status::Blocked;
    std::optional<Exit> exit;
    std::vector<wstring> pending;
    std::vector<wstring> retained;
    std::optional<App> verified;
    std::vector<Item> offered;
    bool incomplete{}, consumed{}, msi{};
};

struct MsiMeter {
    void progress(int kind, int number, int mode) noexcept;
    void action() noexcept;
    int value() const noexcept;
private:
    std::int64_t total{}, position{}, actionTicks{};
    bool reverse{};
};
struct Progress {
    HWND owner{};
    std::atomic_int percent{-1};
    std::atomic_bool scanning{};
};

bool same(wstring_view a, wstring_view b) noexcept;
bool directCandidate(const App& app,const Plan& plan,wstring_view programs);
bool within(wstring_view child, wstring_view parent) noexcept;
bool matches(const App& app, wstring_view filter) noexcept;
bool localPath(wstring_view path) noexcept;
bool verifiedLocation(wstring_view requested,wstring_view actual,const Roots& roots) noexcept;
bool knownLocation(wstring_view requested,wstring_view actual);
bool update(wstring_view key, wstring_view name, wstring_view parent, wstring_view type) noexcept;
Role nsis(std::span<const unsigned char> data, std::uint64_t length) noexcept;
Plan parse(const App& app, const System& system, Role role = Role::Other);
std::vector<Item> candidates(const App& app, const std::vector<App>& others, const Roots& roots);

struct Operations {
    std::function<std::optional<App>()> current;
    std::function<Plan()> inspect;
    std::function<Exit()> launch;
    std::function<void()> pause;
    std::function<std::vector<Item>()> scan;
};
struct Cleanup {
    std::function<bool()> absent;
    std::function<bool(const Item&)> clean;
};
Report execute(const Review& review, Operations& ops, std::stop_token stop);
bool cleanSelected(Report& report, const std::vector<Item>& selected, Cleanup& ops, std::stop_token stop);

std::vector<App> installed(std::stop_token stop);
Review inspect(const App& app, std::stop_token stop);
Report run(const Review& review, Progress& progress, std::stop_token stop);
bool cleanupSelected(Report& report, const std::vector<Item>& selected, std::stop_token stop);
bool msiProduct(const App& app, bool absent);
bool msiLocation(const App& app);
bool msiAbsent(DWORD enumeration, int state) noexcept;
Exit removeMsi(const App& app, Progress& progress, std::stop_token stop);
std::vector<Item> remaining(const App& app, const std::vector<App>& others, std::stop_token stop,
                            const std::vector<Item>* before);
bool clean(const App& app, const Item& item, const std::vector<App>& others);
}
