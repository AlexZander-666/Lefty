#pragma once

#include <windows.h>
#include <winrt/base.h>
#include <string_view>
#include <string>

namespace lefty::media::detail {
// Resolve known-folder junctions while rejecting UNC, alternate streams,
// devices and network drives. Call on the actual handle for file input.
inline bool localDrive(std::wstring_view path) {
    if (path.starts_with(L"\\\\?\\")) path.remove_prefix(4);
    if (path.size() < 3 || path[1] != L':' || path[2] != L'\\' ||
        path.find(L':', 2) != path.npos) return false;
    wchar_t root[]{path[0], L':', L'\\', 0};
    auto kind = GetDriveTypeW(root);
    return kind == DRIVE_FIXED || kind == DRIVE_REMOVABLE;
}

inline bool localHandle(HANDLE handle) {
    std::wstring physical(32768, 0);
    DWORD n = GetFinalPathNameByHandleW(handle, physical.data(), DWORD(physical.size()), FILE_NAME_NORMALIZED);
    if (!n || n >= physical.size()) return false;
    physical.resize(n);
    return localDrive(physical);
}

inline bool localTarget(const std::wstring& path) {
    if (!localDrive(path) || path.find(L'\0') != path.npos) return false;
    auto pos = path.find_last_of(L'\\');
    auto parent = path.substr(0, pos + 1);
    winrt::handle folder(CreateFileW(parent.c_str(), FILE_READ_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE,
                                    nullptr, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, nullptr));
    return folder && localHandle(folder.get());
}
}
