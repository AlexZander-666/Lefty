// Adapted from Bulk Crap Uninstaller 30da609, Apache-2.0.
// Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/).
// RegistryFactory, ApplicationEntryTools, ProcessTools and UninstallManager.
// Lefty restricts discovery to registered desktop applications and only
// supports interactive local EXEs and product-bound Windows Installer calls.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using Microsoft.Win32;

namespace Luobi;

internal sealed record InstalledProgram(string Id, string Name, string Version, string Publisher,
    string Command, string InstallLocation = "");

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
            using var key = hive.OpenSubKey(path + "\\" + name);
            return key == null ? null : GetBasicInformation(key);
        }
        throw new ArgumentException("Unknown registration.");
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
