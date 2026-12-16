// Adapted from Bulk Crap Uninstaller 30da609, Apache-2.0.
// Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/).
// RegistryFactory, ApplicationEntryTools, ProcessTools and UninstallManager.
// Lefty restricts discovery to registered desktop applications and only
// supports interactive local EXEs and product-bound Windows Installer calls.
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Luobi;

internal sealed record InstalledProgram(string Id, string Name, string Version, string Publisher,
    string Command, string InstallLocation = "");

internal enum NsisRole { Other, Installer, Uninstaller, Silent, Invalid }
internal enum UninstallRoute { Unavailable, Registered, Nsis, Shared, Installer, Silent }
internal readonly record struct UninstallPlan(UninstallRoute Route, NsisRole Role = NsisRole.Other)
{
    internal bool CanLaunch => Route is UninstallRoute.Registered or UninstallRoute.Nsis or UninstallRoute.Shared;
}

internal static class BcuCore
{
    private const string Direct = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string Wow = @"SOFTWARE\Wow6432Node\Microsoft\Windows\CurrentVersion\Uninstall";

    private static IEnumerable<(RegistryKey Hive, string Path)> GetParentRegistryKeys()
    {
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            yield return (hive, Direct);
            if (Environment.Is64BitProcess) yield return (hive, Wow);
        }
    }

    internal static bool IsUpdate(string parentKeyName, string releaseType, string defaultValue) =>
        parentKeyName.Length != 0 ||
        releaseType.Contains("Update", StringComparison.OrdinalIgnoreCase) ||
        releaseType.Contains("Hotfix", StringComparison.OrdinalIgnoreCase) ||
        IsKb(defaultValue);

    private static bool IsKb(string name) => name.Length > 6 &&
        name.StartsWith("KB", StringComparison.OrdinalIgnoreCase) && char.IsNumber(name[2]) && char.IsNumber(name[^1]);

    private static InstalledProgram GetBasicInformation(RegistryKey key)
    {
        string Read(string name) => (key.GetValue(name) as string ?? "").Trim();
        bool Flag(string name) => key.GetValue(name)?.ToString() is not (null or "0");
        var displayVersion = Read("DisplayVersion").Replace(", ", ".").Replace(". ", ".").Replace(",", ".");
        var command = Read("UninstallString");
        if (Flag("WindowsInstaller") && Guid.TryParseExact(Path.GetFileName(key.Name), "B", out var product))
            command = $"MsiExec.exe /X{product:B}";
        string name = Read("DisplayName");
        if (IsKb(Path.GetFileName(key.Name)) || IsKb(name) || Flag("SystemComponent") || Flag("NoRemove") || IsUpdate(Read("ParentKeyName"), Read("ReleaseType"), Read("")))
            command = "";
        return new(key.Name, name, displayVersion, Read("Publisher"), command,
            Read("InstallLocation").Trim('"'));
    }

    // Keep even protected and non-launchable entries for shared-location checks.
    // In strict mode an unreadable key must not be interpreted as a removal.
    internal static InstalledProgram[] Inventory(bool strict)
    {
        var result = new List<InstalledProgram>();
        foreach (var (hive, path) in GetParentRegistryKeys())
        {
            using var parent = hive.OpenSubKey(path);
            if (parent == null) continue;
            foreach (string name in parent.GetSubKeyNames())
            {
                try
                {
                    using var key = parent.OpenSubKey(name);
                    if (key != null) result.Add(GetBasicInformation(key));
                    else if (strict) throw new IOException("Installation list changed.");
                }
                catch (Exception ex) when (!strict && ex is IOException or UnauthorizedAccessException or SecurityException)
                {
                    // An inaccessible application cannot be offered for removal.
                }
            }
        }
        return result.ToArray();
    }

    internal static InstalledProgram? ReadCurrent(string id)
    {
        foreach (var (hive, path) in GetParentRegistryKeys())
        {
            string prefix = hive.Name + "\\" + path + "\\";
            if (!id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            string name = id[prefix.Length..];
            if (name.Length == 0 || name.Contains('\\')) break;
            using var parent = hive.OpenSubKey(path) ?? throw new IOException("Cannot verify installer registration.");
            using var key = parent.OpenSubKey(name);
            if (key != null) return GetBasicInformation(key);
            if (parent.GetSubKeyNames().Contains(name, StringComparer.OrdinalIgnoreCase))
                throw new IOException("Registration is inaccessible.");
            return null;
        }
        throw new ArgumentException("Unknown registration.");
    }

    // NSIS firstheader layout and loader (Source/exehead/fileform.h, fileform.c).
    // A "Setup" file description, wizard caption or embedded string is not a role.
    internal static NsisRole ReadNsisRole(Stream source)
    {
        const int limit = 1024 * 1024, alignment = 512, headerSize = 28;
        long size = source.Length;
        int end = (int)Math.Min(limit, size);
        Span<byte> buffer = new byte[Math.Min(65536, end)];
        for (int offset = 0; offset < end; offset += buffer.Length)
        {
            int count = Math.Min(end - offset, buffer.Length);
            source.ReadExactly(buffer[..count]);
            for (int i = offset == 0 ? alignment : 0; i + 20 <= count; i += alignment)
            {
                var header = buffer[i..count];
                if (BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) != 0xDEADBEEF ||
                    !header.Slice(8, 12).SequenceEqual("NullsoftInst"u8)) continue;
                uint flags = BinaryPrimitives.ReadUInt32LittleEndian(header);
                if (header.Length < headerSize || flags > 15) return NsisRole.Invalid;
                int expanded = BinaryPrimitives.ReadInt32LittleEndian(header[20..]);
                int payload = BinaryPrimitives.ReadInt32LittleEndian(header[24..]);
                if (expanded <= 0 || payload <= headerSize || payload > size - offset - i) return NsisRole.Invalid;
                if ((flags & 2) != 0) return NsisRole.Silent;
                return (flags & 1) != 0 ? NsisRole.Uninstaller : NsisRole.Installer;
            }
        }
        return NsisRole.Other;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CommandLineToArgvW(string command, out int count);
    [DllImport("kernel32.dll")] private static extern nint LocalFree(nint memory);

    // Interpret complete Windows argument tokens only. Keep the actual registered
    // command untouched, including quoting. Never append a switch to guess a mode.
    internal static UninstallPlan Plan(ProcessStartInfo start, NsisRole role)
    {
        if (role == NsisRole.Invalid) return new(UninstallRoute.Unavailable, role);
        if (role == NsisRole.Silent) return new(UninstallRoute.Silent, role);
        bool setup = role == NsisRole.Installer ||
            Path.GetFileName(start.FileName).ToLowerInvariant() is "setup.exe" or "install.exe" or "installer.exe";
        bool remove = false;
        var argv = CommandLineToArgvW("app.exe " + start.Arguments, out int count);
        if (argv == 0) return new(UninstallRoute.Unavailable, role);
        try
        {
            for (int i = 1; i < count; i++)
            {
                string? token = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size));
                if (token == "--") break;
                if (string.IsNullOrEmpty(token) || token[0] is not ('/' or '-')) continue;
                string option = token[(token.StartsWith("--", StringComparison.Ordinal) ? 2 : 1)..].ToLowerInvariant();
                if (option is "install" or "reinstall" or "repair" or "modify" || (setup && option == "i"))
                    return new(UninstallRoute.Installer, role);
                if (option is "s" or "silent" or "verysilent" or "quiet" or "q" or "qn" or "passive" or
                    "silent=true" or "silent=1" or "quiet=true" or "quiet=1" or "force-uninstall")
                    return new(UninstallRoute.Silent, role);
                if (option is "uninstall" or "uninst" or "remove" or "x") remove = true;
            }
        }
        finally { LocalFree(argv); }
        if (role == NsisRole.Uninstaller) return new(UninstallRoute.Nsis, role);
        if (setup) return new(remove ? UninstallRoute.Shared : UninstallRoute.Installer, role);
        return new(UninstallRoute.Registered, role);
    }

    internal static UninstallResult? ExitResult(int code, bool nsis) => code switch
    {
        0 => null, // Still requires stable disappearance of the registration.
        1223 or 1602 or -1073741510 => UninstallResult.Cancelled,
        // NSIS Appendix D.1: 1 is a user cancellation, 2 a script abort.
        1 when nsis => UninstallResult.Cancelled,
        3010 or 1641 => UninstallResult.RestartRequired,
        _ => UninstallResult.Failed
    };

    // PROCESSENTRY32W. Do not decode or retain names of unrelated processes.
    [StructLayout(LayoutKind.Sequential, Size = 520)]
    private struct ImageName { }
    [StructLayout(LayoutKind.Sequential)]
    private struct Entry
    {
        public int Size, Usage, Id;
        public nuint Heap;
        public int Module, Threads, Parent, Priority, Flags;
        public ImageName Name;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, int process);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool Process32FirstW(SafeFileHandle snapshot, ref Entry entry);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool Process32NextW(SafeFileHandle snapshot, ref Entry entry);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(SafeProcessHandle process, out int code);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint timeout);

    private static (int Id, int Parent)[] Snapshot()
    {
        using var snapshot = CreateToolhelp32Snapshot(2, 0); // TH32CS_SNAPPROCESS
        var entry = new Entry { Size = Marshal.SizeOf<Entry>() };
        if (snapshot.IsInvalid || !Process32FirstW(snapshot, ref entry)) throw new Win32Exception();
        var list = new List<(int, int)>();
        do { list.Add((entry.Id, entry.Parent)); } while (Process32NextW(snapshot, ref entry));
        if (Marshal.GetLastWin32Error() != 18) throw new Win32Exception(); // ERROR_NO_MORE_FILES
        return list.ToArray();
    }

    internal static async Task<UninstallCode> WaitForWorkers(Process launcher, CancellationToken token)
    {
        // Keep handles until the whole family exits. Never terminate a vendor process,
        // start another elevated helper or rely on matching filenames in a temp folder.
        var children = new Dictionary<int, SafeProcessHandle>();
        if (!GetProcessTimes(launcher.SafeHandle, out long launched, out _, out _, out _)) throw new Win32Exception();
        int? Exit(int id)
        {
            var handle = launcher.SafeHandle;
            if (id != launcher.Id && !children.TryGetValue(id, out handle))
            {
                handle = OpenProcess(0x101000, false, id); // SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION
                children.Add(id, handle);
                if (handle.IsInvalid || !GetProcessTimes(handle, out long started, out _, out _, out _))
                    throw new Win32Exception();
                if (started < launched) throw new IOException("Process identity changed.");
            }
            uint status = WaitForSingleObject(handle, 0);
            if (status == 258) return null; // WAIT_TIMEOUT
            if (status != 0 || !GetExitCodeProcess(handle, out int code)) throw new Win32Exception();
            return code;
        }
        try
        {
            return await WaitForFamily(launcher.Id, Snapshot, Exit, t => Task.Delay(250, t), token).ConfigureAwait(false);
        }
        finally { foreach (var child in children.Values) child.Dispose(); }
    }

    internal static async Task<UninstallCode> WaitForFamily(int root, Func<(int Id, int Parent)[]> snapshot,
        Func<int, int?> exit, Func<CancellationToken, Task> pause, CancellationToken token)
    {
        var family = new List<int> { root };
        var seen = new HashSet<int> { root };
        bool quiet = false;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var children = snapshot().ToLookup(p => p.Parent, p => p.Id);
            var result = new UninstallCode(0);
            bool done = true;
            // Expanding the list also discovers grandchildren regardless of snapshot order.
            for (int i = 0; i < family.Count; i++)
            {
                int id = family[i];
                foreach (int child in children[id])
                    if (seen.Add(child)) { family.Add(child); quiet = false; }
                if (exit(id) is not int code) done = false;
                else if (result.Value == 0 && code != 0)
                    result = new UninstallCode(code, id == root ? UninstallCodeSource.Launcher : UninstallCodeSource.Worker);
            }
            // A child can start between the last snapshot and its parent's exit.
            if (done && quiet) return result;
            quiet = done;
            await pause(token).ConfigureAwait(false);
        }
    }

    // BCU's SeparateArgsFromCommand, narrowed to explicitly delimited .exe
    // paths. Never fall back to a shell command or a quiet uninstall string.
    internal static ProcessStartInfo? StartInfo(InstalledProgram entry)
    {
        string fullCommand = entry.Command.Trim();
        if (fullCommand.Length == 0 || fullCommand.Any(char.IsControl)) return null;
        int pathEnd;
        if (fullCommand[0] == '"')
        {
            pathEnd = fullCommand.IndexOf('"', 1);
            if (pathEnd < 0) return null;
            pathEnd++;
        }
        else if (fullCommand.StartsWith("msiexec ", StringComparison.OrdinalIgnoreCase))
            pathEnd = 7;
        else
        {
            int dot = fullCommand.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (dot < 0) return null;
            pathEnd = dot + 4;
            if (fullCommand.IndexOf(".exe", pathEnd, StringComparison.OrdinalIgnoreCase) >= 0) return null;
        }
        if (pathEnd < fullCommand.Length && fullCommand[pathEnd] != ' ') return null;
        string fileName = fullCommand[..pathEnd].Trim('"');
        string args = fullCommand[pathEnd..].Trim();
        string msi = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
        if (fileName.Equals("msiexec", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals(msi, StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length < 3 || args[0] != '/' || args[1] is not ('I' or 'i' or 'X' or 'x') ||
                !Guid.TryParseExact(args[2..].Trim(), "B", out var product) || product == Guid.Empty ||
                !Guid.TryParseExact(Path.GetFileName(entry.Id), "B", out var registered) || product != registered)
                return null;
            return new ProcessStartInfo(msi, $"/X{product:B} /norestart") { UseShellExecute = true };
        }
        if (fileName.Length < 7 || !char.IsAsciiLetter(fileName[0]) || fileName[1..3] != @":\" ||
            !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.AsSpan(3).ContainsAny(':', '"', '/') ||
            fileName.Split('\\').Any(segment => segment.Length == 0 || segment.EndsWith('.') || segment.EndsWith(' ')) ||
            fileName.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return null;
        if (Path.GetFileName(fileName).ToLowerInvariant() is "cmd.exe" or "powershell.exe" or "pwsh.exe"
            or "msiexec.exe" or "wscript.exe" or "cscript.exe" or "rundll32.exe" or "mshta.exe") return null;
        return new ProcessStartInfo(fileName, args) { UseShellExecute = true };
    }
}
