using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Luobi;

// Based on the install-location and common-folder checks in BCUninstaller/Bulk-Crap-Uninstaller
// 30da609, InstallLocationScanner.cs and CommonDriveJunkScanner.cs (Copyright 2017 Marcin Szeniak, Apache-2.0).
// Lefty only constructs exact paths. No fuzzy matching or recursive search for products.
internal static class UninstallFolders
{
    private static readonly StringComparer Same = StringComparer.OrdinalIgnoreCase;
    private static string Folder(Environment.SpecialFolder folder) =>
        Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);

    internal static Scope SystemScope()
    {
        var aliases = new Dictionary<string, string>(Same);
        string Root(Environment.SpecialFolder known, string expected)
        {
            string original = Folder(known);
            if (original.Length <= 3 || !Same.Equals(original[3..], expected)) return "";
            string actual = ResolveKnownRoot(original);
            if (actual != "") aliases[actual] = original;
            return actual;
        }
        string profile = Path.GetFileName(Folder(Environment.SpecialFolder.UserProfile));
        string local = Root(Environment.SpecialFolder.LocalApplicationData, $@"Users\{profile}\AppData\Local");
        string localApps = local == "" ? "" : Path.Combine(local, "Programs");
        if (localApps != "") aliases[localApps] = Path.Combine(aliases[local], "Programs");
        return new Scope([Root(Environment.SpecialFolder.ProgramFiles, "Program Files"),
            Root(Environment.SpecialFolder.ProgramFilesX86, "Program Files (x86)"), localApps],
            [local, Root(Environment.SpecialFolder.ApplicationData, $@"Users\{profile}\AppData\Roaming"),
            Root(Environment.SpecialFolder.CommonApplicationData, "ProgramData")], aliases);
    }

    // Resolve only Windows' own roots. Permit a profile moved intact to another
    // local disk. Never resolve an InstallLocation or a publisher/product path.
    internal static string ResolveKnownRoot(string path)
    {
        try
        {
            if (path.Length <= 3 || Path.GetPathRoot(path)?.Length != 3 || new DriveInfo(path).DriveType != DriveType.Fixed)
                return "";
            using var handle = CreateFileW(path, 0x80, FileShare.ReadWrite | FileShare.Delete, 0, 3, 0x02000000, 0);
            if (handle.IsInvalid || !File.GetAttributes(handle).HasFlag(FileAttributes.Directory)) return "";
            var buffer = new StringBuilder(1024);
            uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
            if (length == 0 || length >= buffer.Capacity || !buffer.ToString().StartsWith(@"\\?\", StringComparison.Ordinal))
                return "";
            string physical = buffer.ToString()[4..];
            return Path.GetPathRoot(physical)?.Length == 3 && Same.Equals(path[2..], physical[2..]) &&
                new DriveInfo(physical).DriveType == DriveType.Fixed ? physical : "";
        }
        catch (Exception ex) when (Inaccessible(ex)) { return ""; }
    }

    internal static string[] Find(InstalledProgram app, InstalledProgram[] others) => SystemScope().Find(app, others);

    internal readonly record struct Identity(uint Volume, uint High, uint Low);

    internal static Identity? Identify(string path) =>
        Inspect(path, null, out var id, identityOnly: true) ? id : null;

    internal static bool Remove(InstalledProgram app, InstalledProgram[] others, string path, Identity expected) =>
        SystemScope().Remove(app, others, path, expected);

    private static readonly HashSet<string> Reserved = new(Same)
    {
        "Luobi", "Lefty", "Zephyr", "Lefty Voice", "Zephyr Voice", "左助",
        "Microsoft", "Microsoft Shared", "Microsoft Games", "Microsoft.NET", "Windows", "Windows NT",
        "WindowsApps", "Windows Defender", "Windows Mail", "Windows Media Player", "Windows Photo Viewer",
        "Internet Explorer", "Common", "Common Files", "Shared", "Packages", "Package Cache", "Programs",
        "Installer", "InstallShield Installation Information", "Reference Assemblies", "Uninstall Information",
        "System", "System32", "System Volume Information", "Temp", "TMP", "Users", "Public", "ProgramData",
        "Program Files", "Program Files (x86)", "Desktop", "Downloads", "Documents", "Pictures", "Videos",
        "Music", "OneDrive", "AppData", "Local", "Roaming", "Application Data", "Start Menu", "Startup",
        "Config", "Configuration", "Settings", "Install", "Data", "Cache", "Google", "Adobe", "Apple",
        "NVIDIA", "NVIDIA Corporation", "Intel", "AMD", "Oracle", "Mozilla", "Java", "dotnet", "NuGet",
        "Default", "Unknown", "Application", "Applications", "Software", "Security", "Services", "Drivers",
        "Components", "Update", "Updater", "Clients", "PackageManagement", "Microsoft Corporation",
        "Microsoft Windows", "Windows Kits", "WindowsPowerShell", "PowerShell", "ModifiableWindowsApps",
        "SystemApps", "AppRepository", "Application Verifier", "Microsoft SDKs", "StartMenu", "LocalLow",
        "History", "VirtualStore", "ConnectedDevicesPlatform", "CrashDumps", "Publishers",
        "Common Data", "My Documents", "My Pictures", "My Music", "My Videos",
        "Tools", "Utilities", "Libraries", "Library", "Runtime", "Runtimes", "Plugins", "Extensions",
        "Support", "Backups", "Backup", "Setup", "Browser", "Profiles", "Vendor", "Resources", "Assets",
        "Modules", "Shared Files", "Installers", "Program Files (Arm)"
    };

    private static bool Product(string name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length is >= 2 and <= 255 && name == name.Trim() &&
        !name.StartsWith('.') && !name.EndsWith('.') && name.Any(char.IsLetter) && !Reserved.Contains(name) &&
        name.All(c => char.IsLetterOrDigit(c) || " .,_-+()&'".Contains(c));

    private static bool Under(string path, string parent) =>
        Same.Equals(path, parent) || (path.Length > parent.Length && path[parent.Length] == '\\' &&
            path.StartsWith(parent, StringComparison.OrdinalIgnoreCase));

    private static bool Conflicts(InstalledProgram[] others, string path, string? alias = null)
    {
        string prefix = path + "\\";
        if (Same.Equals(alias, path)) alias = null;
        string? alternate = alias == null ? null : alias + "\\";
        foreach (var other in others)
        {
            if (other.Command.Contains(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            string location = other.InstallLocation.Trim().Trim('"');
            // Resolve a qualified location before checking the alias command.
            // An invalid location must still abort the entire scan.
            if (Path.IsPathFullyQualified(location))
            {
                string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(location));
                if (Under(path, full) || Under(full, path) ||
                    (alias != null && (Under(alias, full) || Under(full, alias)))) return true;
            }
            if (alternate != null && other.Command.Contains(alternate, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    internal sealed class Scope(string[] programs, string[] data, Dictionary<string, string>? aliases = null)
    {
        private string Alias(string root, string path) =>
            aliases != null && aliases.TryGetValue(root, out var original) ? original + path[root.Length..] : path;

        // A shared installation cannot establish ownership of *any* product data.
        // Check both spellings even if the uninstaller has already removed the directory.
        internal bool SharedInstall(string location, InstalledProgram[] others)
        {
            location = location.Trim().Trim('"');
            if (!Path.IsPathFullyQualified(location)) return false;
            string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(location));
            if (Conflicts(others, path)) return true;
            if (aliases == null) return false;
            foreach (var (physical, logical) in aliases)
            {
                if (Same.Equals(physical, logical)) continue;
                string? alternate = Under(path, physical) ? logical + path[physical.Length..] :
                    Under(path, logical) ? physical + path[logical.Length..] : null;
                if (alternate != null && Conflicts(others, alternate)) return true;
            }
            return false;
        }

        private bool Corroborated(InstalledProgram app, string name, InstalledProgram[] others)
        {
            if (!Product(app.Publisher)) return false;
            string registered = Path.TrimEndingDirectorySeparator(app.InstallLocation);
            string? executable = BcuCore.StartInfo(app)?.FileName;
            string? uninstallFolder = executable == null ? null : Path.GetDirectoryName(executable);
            foreach (string root in programs.Where(Path.IsPathFullyQualified))
            foreach (string folder in new[] { Path.Combine(root, name), Path.Combine(root, app.Publisher, name) })
            {
                string alias = Alias(root, folder);
                if (Same.Equals(folder, registered) || Same.Equals(alias, registered)) return true;
                if (!Same.Equals(folder, uninstallFolder) && !Same.Equals(alias, uninstallFolder)) continue;
                if (name != app.Name && (registered.Length != 0 || !Same.Equals(Path.GetFileName(app.Id), name))) continue;
                if (!SharedInstall(folder, others)) return true;
            }
            return false;
        }

        internal string? VerifiedShortName(InstalledProgram app, InstalledProgram[] others)
        {
            if (!Product(app.Name)) return null;
            var name = BcuNames.ShortName(app, others);
            return name != null && Product(name) && Corroborated(app, name, others) ? name : null;
        }

        private IEnumerable<string> Candidates(InstalledProgram app, InstalledProgram[] others)
        {
            if (!Product(app.Name) || SharedInstall(app.InstallLocation, others) ||
                others.Any(other => Same.Equals(other.Id, app.Id) ||
                (!string.IsNullOrWhiteSpace(app.Command) && Same.Equals(other.Command, app.Command)) ||
                other.Publisher.Contains(app.Name, StringComparison.OrdinalIgnoreCase) ||
                other.Name.Contains(app.Name, StringComparison.OrdinalIgnoreCase)))
                yield break;
            foreach (string path in ExactPaths(app, others, app.Name, Corroborated(app, app.Name, others))) yield return path;
            if (VerifiedShortName(app, others) is { } name)
                foreach (string path in ExactPaths(app, others, name, true)) yield return path;
        }

        private IEnumerable<string> ExactPaths(InstalledProgram app, InstalledProgram[] others, string name, bool allowDirectData)
        {
            var protectedFolders = Enum.GetValues<Environment.SpecialFolder>().Select(Folder)
                .Append(AppContext.BaseDirectory).Where(Path.IsPathFullyQualified)
                .Select(Path.TrimEndingDirectorySeparator).ToArray();
            foreach (var root in programs.Concat(data).Distinct(Same))
            {
                if (!Path.IsPathFullyQualified(root) || Path.GetPathRoot(root)?.Length != 3 ||
                    Path.GetFullPath(root) != root || new DriveInfo(root).DriveType != DriveType.Fixed) continue;
                foreach (var nested in new[] { false, true })
                {
                    if (nested && !Product(app.Publisher)) continue;
                    var path = nested ? Path.Combine(root, app.Publisher, name) : Path.Combine(root, name);
                    string alias = Alias(root, path);
                    string registered = Path.TrimEndingDirectorySeparator(app.InstallLocation);
                    if (!nested && data.Contains(root, Same) && !allowDirectData) continue;
                    if (programs.Contains(root, Same) && !Same.Equals(path, registered) && !Same.Equals(alias, registered)) continue;
                    if (protectedFolders.Any(folder => Under(folder, path) || Under(folder, alias)) ||
                        Conflicts(others, path, alias)) continue;
                    yield return path;
                }
            }
        }

        internal string[] Find(InstalledProgram app, InstalledProgram[] others)
        {
            try { return Candidates(app, others).Where(path => Inspect(path, null, out _)).ToArray(); }
            catch (Exception ex) when (Inaccessible(ex)) { return []; }
        }

        internal bool Remove(InstalledProgram app, InstalledProgram[] others, string path, Identity expected)
        {
            try
            {
                string? exact = Candidates(app, others).FirstOrDefault(candidate => Same.Equals(candidate, path));
                return exact != null && Inspect(exact, expected, out _);
            }
            catch (Exception ex) when (Inaccessible(ex)) { return false; }
        }
    }

    private static bool Inaccessible(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    // Pin every parent, then preflight the entire tree before changing anything.
    // As in FeaturePackages, mark the same handles we checked. Never reopen by path
    // for deletion, recurse through junctions, clear read-only flags, or elevate.
    private static bool Inspect(string path, Identity? expected, out Identity identity, bool identityOnly = false)
    {
        identity = default;
        bool remove = expected.HasValue;
        var opened = new List<SafeFileHandle>();
        try
        {
            if (path.Length <= 3 || !Path.IsPathFullyQualified(path) || Path.GetPathRoot(path)?.Length != 3 ||
                path.EndsWith('\\') || Path.GetFullPath(path) != path || new DriveInfo(path).DriveType != DriveType.Fixed) return false;
            var parents = new Stack<string>();
            for (var parent = Directory.GetParent(path); parent?.Parent != null; parent = parent.Parent)
                parents.Push(parent.FullName);
            while (parents.TryPop(out string? parent))
                if (!Open(parent, false, out bool directory) || !directory) return false;
            int first = opened.Count;
            var pending = new Stack<string>();
            pending.Push(path);
            while (pending.TryPop(out string? current))
            {
                if (!Open(current, true, out bool directory)) return false;
                if (current == path)
                {
                    if (!directory || !GetFileInformationByHandle(opened[^1], out var info) ||
                        info.Volume == 0 || (info.High == 0 && info.Low == 0)) return false;
                    identity = new Identity(info.Volume, info.High, info.Low);
                    if (expected.HasValue && identity != expected.Value) return false;
                    if (identityOnly) return true;
                }
                if (!directory)
                {
                    continue;
                }
                foreach (string child in Directory.EnumerateFileSystemEntries(current))
                {
                    // Fail closed on unexpectedly large trees or ambiguous Win32 names.
                    if (pending.Count + opened.Count >= 16384 || child.EndsWith('.') || child.EndsWith(' ')) return false;
                    pending.Push(child);
                }
            }
            if (!remove) return true;
            byte delete = 1;
            for (int i = opened.Count - 1; i >= first; i--)
            {
                if (!SetFileInformationByHandle(opened[i], 4 /* FileDispositionInfo */, ref delete, 1)) return false;
                opened[i].Dispose();
            }
            return !Directory.Exists(path);

            bool Open(string entry, bool owned, out bool directory)
            {
                directory = false;
                // FILE_LIST_DIRECTORY / FILE_READ_DATA + FILE_READ_ATTRIBUTES, optional DELETE.
                // Attribute-only handles do not prevent renames. Never read file contents.
                var handle = CreateFileW(entry, owned && remove ? 0x10081u : 0x81u,
                    remove ? FileShare.Read : FileShare.ReadWrite, 0, 3, 0x02200000, 0);
                opened.Add(handle);
                if (handle.IsInvalid || !GetFileInformationByHandle(handle, out var info) ||
                    (info.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                if (owned && (info.Attributes & (FileAttributes.ReadOnly | FileAttributes.System)) != 0) return false;
                directory = (info.Attributes & FileAttributes.Directory) != 0;
                return directory || info.Links == 1;
            }
        }
        catch (Exception ex) when (Inaccessible(ex)) { return false; }
        finally { foreach (var handle in opened) handle.Dispose(); }
    }

    [StructLayout(LayoutKind.Explicit, Size = 52)]
    private struct FileInfoByHandle
    {
        [FieldOffset(0)] internal FileAttributes Attributes;
        [FieldOffset(28)] internal uint Volume;
        [FieldOffset(40)] internal uint Links;
        [FieldOffset(44)] internal uint High;
        [FieldOffset(48)] internal uint Low;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, nint security,
        uint creation, uint flags, nint template);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint size, uint flags);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInfoByHandle info);
    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int informationClass, ref byte disposition, uint size);
}
