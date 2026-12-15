using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal enum UninstallResult { Removed, StillInstalled, Cancelled, Changed, Failed, RestartRequired }

internal sealed class UninstallService
{
    // One review per window. Only a verified removal can consume its path list.
    private InstalledProgram? reviewed, removedApp;
    private readonly Dictionary<string, UninstallFolders.Identity?> reviewedPaths = new(StringComparer.Ordinal);

    internal static InstalledProgram[] List() => BcuCore.Inventory(false)
        .Where(app => app.Name.Length > 0 && !app.Name.Any(char.IsControl) && LocalFile(ExecutablePath(app)))
        .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(app => app.Publisher).ThenBy(app => app.Version).ToArray();

    internal static string ExecutablePath(InstalledProgram app) => BcuCore.StartInfo(app)?.FileName ?? "";

    internal async Task<UninstallResult> RunAsync(InstalledProgram app, CancellationToken token = default)
    {
        removedApp = null;
        if (app != reviewed) return UninstallResult.Changed;
        reviewed = null;
        var result = await Task.Run(() => Execute(app, () => BcuCore.ReadCurrent(app.Id),
            start => StartAndWait(start, token)), token);
        token.ThrowIfCancellationRequested();
        if (result == UninstallResult.Removed) removedApp = app;
        return result;
    }

    private static bool LocalFile(string path)
    {
        if (path.Length == 0) return false;
        try { return new DriveInfo(path).DriveType == DriveType.Fixed && File.Exists(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    private static async Task<int> StartAndWait(ProcessStartInfo start, CancellationToken token)
    {
        if (!LocalFile(start.FileName)) return -1;
        token.ThrowIfCancellationRequested();
        using var process = Process.Start(start);
        if (process == null) return -1;
        // Closing the review stops observation only. Never terminate a vendor's uninstaller.
        await process.WaitForExitAsync(token).ConfigureAwait(false);
        return process.ExitCode;
    }

    internal static async Task<UninstallResult> Execute(InstalledProgram app, Func<InstalledProgram?> current,
        Func<ProcessStartInfo, Task<int>> launch)
    {
        try
        {
            if (current() != app || BcuCore.StartInfo(app) is not { } start) return UninstallResult.Changed;
            int code = await launch(start).ConfigureAwait(false);
            if (code is 1223 or 1602) return UninstallResult.Cancelled;
            if (code is 3010 or 1641) return UninstallResult.RestartRequired;
            if (code != 0) return UninstallResult.Failed;
            // A launcher may exit before the real uninstaller. Never treat that as proof of removal.
            return current() == null ? UninstallResult.Removed : UninstallResult.StillInstalled;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return UninstallResult.Cancelled; }
        catch (Exception ex) when (ex is Win32Exception or IOException or UnauthorizedAccessException
            or SecurityException or InvalidOperationException) { return UninstallResult.Failed; }
    }

    internal string[] FindLeftovers(InstalledProgram app)
    {
        removedApp = null;
        reviewed = app;
        reviewedPaths.Clear();
        var inventory = BcuCore.Inventory(true);
        if (!inventory.Contains(app)) return [];
        var others = inventory.Where(other => other != app).ToArray();
        foreach (string folder in UninstallFolders.Find(app, others))
            if (UninstallFolders.Identify(folder) is { } identity) reviewedPaths[folder] = identity;
        foreach (string key in UninstallRegistry.Find(app, others))
            reviewedPaths[key] = default;
        return reviewedPaths.Keys.ToArray();
    }

    internal int Clean(InstalledProgram app, string[] paths)
    {
        if (app != removedApp) return 0;
        removedApp = null;
        int done = 0;
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!reviewedPaths.TryGetValue(path, out var identity)) continue;
            var others = BcuCore.Inventory(true);
            if (BcuCore.ReadCurrent(app.Id) != null) break;
            // Both removers reconstruct the allowlist from the original product
            // and current inventory. A submitted path alone never grants access.
            if (path.StartsWith("HKEY_", StringComparison.Ordinal))
            {
                if (UninstallRegistry.Remove(app, others, path) || KeyIsGone(path)) done++;
                continue;
            }
            try
            {
                _ = File.GetAttributes(path);
                if (identity.HasValue && UninstallFolders.Remove(app, others, path, identity.Value)) done++;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                done++; // The vendor's uninstaller already removed this folder.
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
        }
        return done;
    }

    private static bool KeyIsGone(string path)
    {
        int slash = path.IndexOf('\\');
        var hive = path[..slash] == "HKEY_CURRENT_USER" ? Microsoft.Win32.Registry.CurrentUser : Microsoft.Win32.Registry.LocalMachine;
        try
        {
            using var key = hive.OpenSubKey(path[(slash + 1)..]);
            return key == null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException) { return false; }
    }
}
