// Adapted from BCUninstaller v6.3, SoftwareRegKeyScanner.cs (Apache-2.0).
// Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/)
// https://github.com/BCUninstaller/Bulk-Crap-Uninstaller/blob/v6.3/source/UninstallTools/Junk/Finders/Registry/SoftwareRegKeyScanner.cs
// Lefty narrows the roots, replaces fuzzy scanning with exact publisher/product
// paths and stages each confirmed product in a Windows registry transaction.
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Luobi;

internal static class UninstallRegistry
{
    private static readonly string[] Roots =
    [
        @"HKEY_CURRENT_USER\SOFTWARE", @"HKEY_CURRENT_USER\SOFTWARE\Wow6432Node",
        @"HKEY_LOCAL_MACHINE\SOFTWARE", @"HKEY_LOCAL_MACHINE\SOFTWARE\Wow6432Node"
    ];

    private static readonly string[] Protected =
    [
        "Microsoft", "Microsoft Corporation", "Wow6432Node", "WowAA32Node", "Windows", "Windows NT",
        "Classes", "Clients", "RegisteredApplications", "Policies", "System", "Software", "Security",
        "Services", "Drivers", "Installer", "Uninstall", "CurrentVersion", "Common", "Shared", "Settings",
        "Default", "Unknown", "Application", "Applications", "Components", "Update", "Updater"
    ];

    private static bool ValidSegment(string value) => !string.IsNullOrWhiteSpace(value) && value.Length is >= 2 and <= 255 &&
        value == value.Trim() && value.Any(char.IsLetter) &&
        value.All(c => char.IsLetterOrDigit(c) || " .,_-+()&'".Contains(c)) &&
        !Protected.Contains(value, StringComparer.OrdinalIgnoreCase);

    internal static string[] Candidates(InstalledProgram app, InstalledProgram[] others, UninstallFolders.Scope? scope = null)
    {
        const StringComparison ignoreCase = StringComparison.OrdinalIgnoreCase;
        if (!ValidSegment(app.Name) || !ValidSegment(app.Publisher) ||
            others.Any(other => other.Id.Equals(app.Id, ignoreCase) || other.Name.Equals(app.Name, ignoreCase) ||
                (!string.IsNullOrWhiteSpace(app.Command) && other.Command.Equals(app.Command, ignoreCase)) ||
                (!string.IsNullOrWhiteSpace(app.InstallLocation) &&
                    app.InstallLocation.TrimEnd('\\', '/').Equals(other.InstallLocation.TrimEnd('\\', '/'), ignoreCase)) ||
                (other.Publisher.Equals(app.Publisher, ignoreCase) &&
                    (other.Name.Contains(app.Name, ignoreCase) || app.Name.Contains(other.Name, ignoreCase)))))
            return [];
        try
        {
            scope ??= UninstallFolders.SystemScope();
            if (scope.SharedInstall(app.InstallLocation, others)) return [];
            var shortened = scope.VerifiedShortName(app, others);
            string[] names = shortened != null && ValidSegment(shortened) ? [app.Name, shortened] : [app.Name];
            return names.SelectMany(name => Roots.Select(root => $@"{root}\{app.Publisher}\{name}")).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return [];
        }
    }

    internal static string[] Find(InstalledProgram app, InstalledProgram[] others) =>
        Candidates(app, others).Where(path => Visit(path, null)).ToArray();

    // Called only for an explicitly reviewed path, with a fresh installed-app list.
    internal static bool Remove(InstalledProgram app, InstalledProgram[] others, string path)
    {
        if (!Candidates(app, others).Contains(path, StringComparer.Ordinal)) return false;
        try
        {
            using var transaction = CreateTransaction(0, 0, 0, 0, 0, 30_000, 0);
            if (transaction.IsInvalid) return false;
            if (Visit(path, transaction) && CommitTransaction(transaction)) return true;
            RollbackTransaction(transaction);
            return false;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or SecurityException)
        {
            return false;
        }
    }

    private static bool Visit(string path, SafeFileHandle? transaction)
    {
        var parts = path.Split('\\');
        int remaining = 4096;
        try
        {
            // Pass the predefined handle directly. Opening a hive for write
            // would require permissions unrelated to the selected product.
            var hive = parts[0] == "HKEY_CURRENT_USER" ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
            using var root = new SafeRegistryHandle((nint)(int)hive, ownsHandle: false);
            return Walk(root, parts[1], 1);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
        {
            return false;
        }

        bool Walk(SafeRegistryHandle parent, string name, int depth)
        {
            // Open each segment without following registry symbolic links. No
            // value contents are read or exported. Fail closed on any denial.
            const int openLink = 8, queryAndEnumerate = 1 | 8;
            if (depth > 64 || --remaining < 0 || name.Length == 0 || name.IndexOfAny(['\\', '\0']) >= 0 ||
                RegOpenKeyExW(parent, name, openLink, queryAndEnumerate, out var handle) != 0) return false;
            using var key = RegistryKey.FromHandle(handle);
            if (key.GetValueNames().Contains("SymbolicLinkValue", StringComparer.OrdinalIgnoreCase)) return false;
            if (depth < parts.Length - 1) return Walk(handle, parts[depth + 1], depth + 1);
            if (transaction == null) return true;
            foreach (string child in key.GetSubKeyNames())
                if (!Walk(handle, child, depth + 1)) return false;
            return RegDeleteKeyTransactedW(parent, name, 0, 0, transaction, 0) == 0;
        }
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegOpenKeyExW(SafeRegistryHandle parent, string name, int options, int access, out SafeRegistryHandle key);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegDeleteKeyTransactedW(SafeRegistryHandle parent, string name, int view, int reserved,
        SafeFileHandle transaction, nint extended);
    [DllImport("KtmW32.dll")]
    private static extern SafeFileHandle CreateTransaction(nint security, nint id, int options, int isolation, int flags, int timeout, nint description);
    [DllImport("KtmW32.dll")]
    private static extern bool CommitTransaction(SafeFileHandle transaction);
    [DllImport("KtmW32.dll")]
    private static extern bool RollbackTransaction(SafeFileHandle transaction);
}
