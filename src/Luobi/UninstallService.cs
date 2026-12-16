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

internal enum UninstallResult { Removed, StillInstalled, Cancelled, Changed, Failed, RestartRequired, Unverified, MissingAfterError, Blocked }
internal enum UninstallCodeSource { Launcher, Worker, Windows }
internal readonly record struct UninstallCode(int Value, UninstallCodeSource Source = UninstallCodeSource.Launcher);

internal sealed class UninstallService
{
    // One review per window. Only a verified removal can consume its path list.
    private InstalledProgram? reviewed, removedApp;
    private readonly Dictionary<string, UninstallFolders.Identity?> reviewedPaths = new(StringComparer.Ordinal);
    internal string[] PendingPaths { get; private set; } = [];
    internal UninstallCode? LastCode { get; private set; }
    internal UninstallPlan Plan { get; private set; }

    internal static InstalledProgram[] List() => BcuCore.Inventory(false)
        .Where(app => app.Name.Length > 0 && !app.Name.Any(char.IsControl) && LocalFile(ExecutablePath(app)))
        .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(app => app.Publisher).ThenBy(app => app.Version).ToArray();

    internal static string ExecutablePath(InstalledProgram app) => BcuCore.StartInfo(app)?.FileName ?? "";

    internal async Task<UninstallResult> RunAsync(InstalledProgram app, CancellationToken token = default)
    {
        removedApp = null;
        LastCode = null;
        PendingPaths = [];
        if (app != reviewed || !Plan.CanLaunch) return UninstallResult.Changed;
        reviewed = null;
        var accepted = Plan;
        bool started = false;
        async Task<UninstallCode> StartAndWait(ProcessStartInfo start)
        {
            token.ThrowIfCancellationRequested();
            using var process = Process.Start(start) ?? throw new IOException();
            started = true;
            return await BcuCore.WaitForWorkers(process, token).ConfigureAwait(false);
        }
        var result = await Task.Run(() => Execute(app, () => BcuCore.ReadCurrent(app.Id),
            StartAndWait, token, inspect: Inspect, reviewed: accepted, report: code => LastCode = code, started: () => started), token);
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

    private static NsisRole Inspect(ProcessStartInfo start)
    {
        if (!LocalFile(start.FileName)) return NsisRole.Invalid;
        using var file = File.OpenRead(start.FileName);
        return BcuCore.ReadNsisRole(file);
    }

    internal static async Task<UninstallResult> Execute(InstalledProgram app, Func<InstalledProgram?> current,
        Func<ProcessStartInfo, Task<UninstallCode>> launch, CancellationToken token = default,
        Func<CancellationToken, Task>? pause = null, Func<ProcessStartInfo, NsisRole>? inspect = null,
        Action<UninstallCode>? report = null, Func<bool>? started = null, UninstallPlan? reviewed = null)
    {
        bool launching = false, inspected = false;
        try
        {
            token.ThrowIfCancellationRequested();
            if (current() != app || BcuCore.StartInfo(app) is not { } start) return UninstallResult.Changed;
            var plan = BcuCore.Plan(start, inspect?.Invoke(start) ?? NsisRole.Other);
            if (reviewed.HasValue && reviewed != plan) return UninstallResult.Changed;
            if (!plan.CanLaunch) return UninstallResult.Blocked;
            token.ThrowIfCancellationRequested();
            inspected = launching = true;
            var code = await launch(start).ConfigureAwait(false);
            launching = false;
            report?.Invoke(code);
            var status = BcuCore.ExitResult(code.Value, plan.Role is NsisRole.Uninstaller or NsisRole.Installer);
            if (status is UninstallResult.Cancelled or UninstallResult.RestartRequired) return status.Value;
            // Auxiliary processes can fail after the vendor removed its registration.
            // Recheck even on error, without treating disappearance alone as success.
            // The registration can lag behind the final worker or briefly disappear during repair.
            pause ??= t => Task.Delay(250, t);
            int missing = 0;
            for (int i = 0; i <= 8; i++)
            {
                if (i > 0) await pause(token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                var observed = current();
                if (observed == null) { missing++; continue; }
                if (observed != app) return UninstallResult.Changed;
                if (missing > 0) return UninstallResult.StillInstalled;
            }
            // Never accept a temporary gap before the observation window ends.
            return missing switch
            {
                0 when status == UninstallResult.Failed && code.Source == UninstallCodeSource.Launcher => UninstallResult.Failed,
                0 => UninstallResult.StillInstalled,
                1 => UninstallResult.Unverified,
                _ when code.Value != 0 => UninstallResult.MissingAfterError,
                _ => UninstallResult.Removed
            };
        }
        catch (Exception ex) when (ex is Win32Exception or UnauthorizedAccessException or SecurityException
            or IOException or InvalidOperationException)
        {
            int? error = ex switch
            {
                Win32Exception win32 => win32.NativeErrorCode,
                UnauthorizedAccessException or SecurityException => 5,
                _ => null
            };
            if (error.HasValue) report?.Invoke(new UninstallCode(error.Value, UninstallCodeSource.Windows));
            if (!inspected) return UninstallResult.Blocked;
            // A lost worker or an unreadable registration is not an exit status.
            if (!launching || started?.Invoke() == true) return UninstallResult.Unverified;
            return error == 1223 ? UninstallResult.Cancelled : UninstallResult.Failed;
        }
    }

    internal string[] FindLeftovers(InstalledProgram app)
    {
        removedApp = null;
        LastCode = null;
        PendingPaths = [];
        reviewed = null;
        Plan = default;
        reviewedPaths.Clear();
        if (BcuCore.StartInfo(app) is not { } start) return [];
        Plan = BcuCore.Plan(start, Inspect(start));
        if (!Plan.CanLaunch) return [];
        reviewed = app;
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
        var selected = paths.Distinct(StringComparer.OrdinalIgnoreCase).Where(reviewedPaths.ContainsKey).ToArray();
        var pending = new HashSet<string>(selected, StringComparer.Ordinal);
        try
        {
            foreach (var path in selected)
            {
                var others = BcuCore.Inventory(true);
                if (BcuCore.ReadCurrent(app.Id) != null) break;
                // Both removers reconstruct the allowlist from the original product
                // and current inventory. A submitted path alone never grants access.
                if (path.StartsWith("HKEY_", StringComparison.Ordinal))
                {
                    if (UninstallRegistry.Remove(app, others, path) || KeyIsGone(path)) pending.Remove(path);
                    continue;
                }
                try
                {
                    _ = File.GetAttributes(path);
                    if (reviewedPaths[path] is { } identity && UninstallFolders.Remove(app, others, path, identity))
                        pending.Remove(path);
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    pending.Remove(path); // Already removed by the vendor.
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
            }
        }
        finally { PendingPaths = selected.Where(pending.Contains).ToArray(); }
        return selected.Length - pending.Count;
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
