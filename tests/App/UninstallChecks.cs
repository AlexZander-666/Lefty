using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
    // Fixed modes only. Never accept a command, executable, target path or registry key.
    internal static int UninstallWorkerFixture(string mode)
    {
        switch (mode)
        {
            case "ok": return 0;
            case "fail": return 128;
            case "worker":
                Thread.Sleep(1200);
                return 128;
            case "spawn":
                using (var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--test-uninstall-worker worker")
                    { UseShellExecute = false, CreateNoWindow = true }))
                    return child == null ? 2 : 0;
            default: return 2;
        }
    }

    private static async Task CheckUninstallWorkers(InstalledProgram app)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        foreach (string mode in new[] { "ok", "fail", "spawn" })
        {
            // Exercise ShellExecute, native process snapshots and actual exit codes.
            // Registration changes are only simulated in memory, never on this PC.
            int reads = 0;
            UninstallCode? reported = null;
            async Task<UninstallCode> Launch(ProcessStartInfo start)
            {
                start.FileName = Environment.ProcessPath!;
                start.Arguments = "--test-uninstall-worker " + mode;
                start.WindowStyle = ProcessWindowStyle.Hidden;
                using var process = Process.Start(start) ?? throw new InvalidOperationException("Fixture could not start.");
                return await BcuCore.WaitForWorkers(process, timeout.Token);
            }
            var result = await UninstallService.Execute(app, () => ++reads <= 2 ? app : null,
                Launch, timeout.Token, pause: _ => Task.CompletedTask, report: value => reported = value);
            var source = mode == "spawn" ? UninstallCodeSource.Worker : UninstallCodeSource.Launcher;
            Expect(reported == new UninstallCode(mode == "ok" ? 0 : 128, source) && reads == 10 &&
                result == (mode == "ok" ? UninstallResult.Removed : UninstallResult.MissingAfterError),
                $"real uninstall fixture {mode} distinguishes exit source and registration evidence ({reported}, {result}, {reads})");
        }
    }

    private static async Task CheckUninstallService()
    {
        const string product = "{32762F0D-0331-4980-B39A-A61C963CC027}";
        const string exe = @"C:\Program Files\Example App\remove.exe";
        var app = new InstalledProgram(@"HKEY_LOCAL_MACHINE\Software\Example", "Example App", "1.0", "Example Labs",
            "\"" + exe + "\" /uninstall \"App Name\"");
        var session = new UninstallService();
        Expect(await session.RunAsync(app) == UninstallResult.Changed && session.Clean(app, [exe]) == 0,
            "unreviewed commands and cleanup cannot run");
        var launch = BcuCore.StartInfo(app);
        Expect(launch?.FileName == exe && launch.Arguments == "/uninstall \"App Name\"" &&
            launch.UseShellExecute && launch.Verb == "", "BCU interactive executable and original arguments");
        Expect(BcuCore.StartInfo(app with { Command = exe + " /uninstall" })?.FileName == exe,
            "BCU separates an unquoted application path containing spaces");
        var msi = app with { Id = app.Id + "\\" + product, Command = "MsiExec.exe /I" + product };
        var remove = BcuCore.StartInfo(msi);
        Expect(remove?.FileName == System.IO.Path.Combine(Environment.SystemDirectory, "msiexec.exe")
            && remove.Arguments.Equals("/X" + product + " /norestart", StringComparison.OrdinalIgnoreCase),
            "registered MSI product is removed interactively without automatic reboot");
        foreach (var command in new[] { "", "cmd.exe /c other", @"C:\Windows\System32\cmd.exe /c other",
            @"\\server\share\remove.exe", @"C:\App\..\remove.exe", "msiexec /i " + product,
            "\"bad.exe", @"C:\Tools\Suite.exe Tools\uninstall.exe", @"C:\Tools\pwsh.exe", "relative.exe", @"C:\x.exe.bad", "msiexec /x" + product + " /qn" })
            Expect(BcuCore.StartInfo(app with { Command = command }) == null, "unsupported uninstall command refused");
        Expect(BcuCore.IsUpdate("Parent", "", "") && BcuCore.IsUpdate("", "Security Update", "") &&
            BcuCore.IsUpdate("", "", "KB123456") && !BcuCore.IsUpdate("", "", "Example"), "BCU excludes updates");
        var scope = new UninstallFolders.Scope([], []);
        const string install = @"C:\Synthetic\Suite";
        Expect(!scope.SharedInstall(install, [app with { InstallLocation = install + " Extra" }]) &&
            scope.SharedInstall(install, [app with { InstallLocation = install + @"\Module" }]) &&
            scope.SharedInstall(install, [app with { Command = "\"" + install + "\\remove.exe\"" }]),
            "shared installation checks distinguish sibling names from child folders and commands");
        await CheckUninstallCommands(app);
        int launches = 0;
        Task<UninstallCode> Fake(ProcessStartInfo start) { launches++; return Task.FromResult(new UninstallCode(0)); }
        Expect(await UninstallService.Execute(app, () => app with { Version = "2" }, Fake) == UninstallResult.Changed &&
            launches == 0, "changed installation cannot start");
        Expect(await UninstallService.Execute(app, () => app, Fake, pause: _ => Task.CompletedTask) == UninstallResult.StillInstalled &&
            launches == 1, "successful exit alone never authorizes cleanup");
        Expect(await UninstallService.Execute(app, () => app, _ => Task.FromResult(new UninstallCode(1602))) == UninstallResult.Cancelled &&
            await UninstallService.Execute(app, () => app, _ => Task.FromResult(new UninstallCode(3010))) == UninstallResult.RestartRequired &&
            await UninstallService.Execute(app, () => app, _ => Task.FromResult(new UninstallCode(1)),
                pause: _ => Task.CompletedTask) == UninstallResult.Failed,
            "cancellation, reboot and failure block cleanup");
        Expect(await UninstallService.Execute(app, () => launches == 1 ? app : null, Fake, pause: _ => Task.CompletedTask) == UninstallResult.Removed &&
            launches == 2, "verified removal enables reviewed cleanup");

        // A self-extracting launcher can exit before its temporary worker even starts its UI.
        int tick = 0;
        Task Next(CancellationToken token) { token.ThrowIfCancellationRequested(); tick++; return Task.CompletedTask; }
        var code = await BcuCore.WaitForFamily(10,
            () => tick switch
            {
                0 => [(500, 12)],
                1 => [(12, 11), (11, 10)],
                _ => []
            }, id => id == 12 && tick < 4 ? null : 0, Next, default);
        Expect(code == new UninstallCode(0) && tick >= 5, "wait for a delayed child and grandchild after the launcher exits");
        tick = 0;
        code = await BcuCore.WaitForFamily(10, () => [(11, 10), (77, 3)], id => id switch
        {
            10 => 0, 11 => 1, _ => throw new InvalidOperationException("unrelated process")
        }, Next, default);
        Expect(code == new UninstallCode(1, UninstallCodeSource.Worker) && BcuCore.ExitResult(code.Value, true) == UninstallResult.Cancelled &&
            BcuCore.ExitResult(code.Value, false) == UninstallResult.Failed &&
            BcuCore.ExitResult(2, true) == UninstallResult.Failed && BcuCore.ExitResult(1627, true) == UninstallResult.Failed,
            "NSIS script abort is a failure, distinct from user cancellation");
        using var cancel = new CancellationTokenSource();
        try
        {
            await BcuCore.WaitForFamily(10, () => [(11, 10)], id => id == 10 ? 0 : null,
                _ => { cancel.Cancel(); return Task.CompletedTask; }, cancel.Token);
            throw new InvalidOperationException("stopping observation must interrupt an active worker wait");
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        int reads = 0;
        Expect(await UninstallService.Execute(app, () => ++reads switch { 1 or 2 => app, _ => null }, Fake,
            pause: Next) == UninstallResult.Removed && reads == 10, "wait for the full registration observation window");
        reads = 0;
        Expect(await UninstallService.Execute(app, () => ++reads == 2 ? null : app, Fake, pause: Next)
            == UninstallResult.StillInstalled, "a transient registration gap cannot authorize cleanup");
        reads = 0;
        Expect(await UninstallService.Execute(app, () => ++reads is 2 or 3 ? null : app, Fake, pause: Next)
            == UninstallResult.StillInstalled && reads >= 4, "two absent reads followed by a reappearing app block cleanup");
        reads = 0;
        Expect(await UninstallService.Execute(app, () => ++reads == 10 ? null : app, Fake, pause: Next)
            == UninstallResult.Unverified, "one late missing observation is inconclusive");
        UninstallCode? reported = null;
        var denied = new UninstallCode(5, UninstallCodeSource.Windows);
        Expect(await UninstallService.Execute(app, () => app, _ => throw new System.ComponentModel.Win32Exception(5),
            report: value => reported = value) == UninstallResult.Failed && reported == denied,
            "access denied is reported and never authorizes deletion");
        reads = 0;
        Expect(await UninstallService.Execute(app, () => ++reads == 1 ? app : throw new UnauthorizedAccessException(),
            Fake, report: value => reported = value) == UninstallResult.Unverified && reported == denied,
            "an unreadable registration after exit cannot be interpreted as successful removal");
        Expect(await UninstallService.Execute(app, () => app, _ => throw new System.ComponentModel.Win32Exception(87),
            report: value => reported = value, started: () => true) == UninstallResult.Unverified &&
            reported == new UninstallCode(87, UninstallCodeSource.Windows),
            "losing a worker after launch cannot establish uninstall failure or authorize cleanup");
        Expect(await UninstallService.Execute(app, () => app, _ => throw new System.ComponentModel.Win32Exception(1223))
            == UninstallResult.Cancelled, "a cancelled launch still reports cancellation");
        Expect(await UninstallService.Execute(app, () => app, _ => throw new System.ComponentModel.Win32Exception(128),
            report: value => reported = value) == UninstallResult.Failed &&
            reported == new UninstallCode(128, UninstallCodeSource.Windows), "Windows error 128 is not a process exit");
        var failedWorker = new UninstallCode(128, UninstallCodeSource.Worker);
        Expect(await UninstallService.Execute(app, () => app, _ => Task.FromResult(failedWorker), pause: Next)
            == UninstallResult.StillInstalled, "a worker exit cannot diagnose the launcher or authorize cleanup");
        reads = 0;
        Expect(await UninstallService.Execute(app, () => ++reads == 10 ? null : app,
            _ => Task.FromResult(failedWorker), pause: Next) == UninstallResult.Unverified,
            "a single late missing observation is insufficient even after a worker error");
        await CheckUninstallWorkers(app);
    }

    private static async Task CheckUninstallCommands(InstalledProgram app)
    {
        // Everything 1.4.1.1032 x86. The decompressed header is larger than
        // the compressed payload. No vendor executable is opened or run.
        const int offset = 80896, length = 142439;
        using var fixture = new MemoryStream();
        fixture.SetLength(length);
        fixture.Position = 65536 - 3;
        fixture.Write("NullsoftInst"u8);
        NsisRole Inspect()
        {
            fixture.Position = 0;
            return BcuCore.ReadNsisRole(fixture);
        }
        Expect(Inspect() == NsisRole.Other, "a split string marker alone cannot identify an NSIS role");
        var header = Convert.FromHexString("01000000EFBEADDE4E756C6C736F6674496E7374D899030067F00000");
        fixture.Position = offset + 1;
        fixture.Write(header);
        Expect(Inspect() == NsisRole.Other, "unaligned embedded data cannot identify an NSIS role");
        fixture.Position = offset;
        fixture.Write(header);
        Expect(Inspect() == NsisRole.Uninstaller, "Everything language picker belongs to the registered NSIS uninstaller");
        fixture.SetLength(length - 1);
        Expect(Inspect() == NsisRole.Invalid, "reject a truncated NSIS payload");
        fixture.SetLength(length);
        foreach (var (flags, expected) in new[] { (0, NsisRole.Installer), (5, NsisRole.Uninstaller),
            (3, NsisRole.Silent), (17, NsisRole.Invalid) })
        {
            fixture.Position = offset;
            fixture.WriteByte((byte)flags);
            Expect(Inspect() == expected, "interpret NSIS role, CRC and interactive flags separately");
        }
        fixture.SetLength(0);
        fixture.Position = 1024 * 1024;
        fixture.Write(header);
        Expect(Inspect() == NsisRole.Other && fixture.Position == 1024 * 1024, "NSIS inspection stays within one MiB");

        var everything = app with { Command = @"C:\Program Files (x86)\Everything\Uninstall.exe" };
        var setup = app with { Command = @"""C:\Tools\Setup.exe""" };
        int launches = 0;
        ProcessStartInfo? received = null;
        Task<UninstallCode> Launch(ProcessStartInfo start)
        {
            launches++;
            received = start;
            return Task.FromResult(new UninstallCode(1));
        }
        Task<UninstallResult> Try(InstalledProgram target, NsisRole role, UninstallPlan? reviewed = null) =>
            UninstallService.Execute(target, () => target, Launch, pause: _ => Task.CompletedTask,
                inspect: _ => role, reviewed: reviewed);
        var plan = BcuCore.Plan(BcuCore.StartInfo(everything)!, NsisRole.Uninstaller);
        Expect(plan.Route == UninstallRoute.Nsis && await Try(everything, NsisRole.Uninstaller, plan) == UninstallResult.Cancelled &&
            launches == 1 && received?.Arguments == "" && received.FileName == everything.Command,
            "only the reviewed uninstaller starts and an NSIS cancellation skips cleanup");
        Expect(await Try(everything, NsisRole.Other, plan) == UninstallResult.Changed &&
            await Try(everything, NsisRole.Installer) == UninstallResult.Blocked &&
            await Try(everything, NsisRole.Silent) == UninstallResult.Blocked &&
            await Try(everything, NsisRole.Invalid) == UninstallResult.Blocked && launches == 1,
            "a changed role, silent package or malformed header cannot start");
        foreach (string args in new[] { "", " /install", " --repair", " --uninstall /install", " /i /x",
            " --uninstall /S", " --uninstall /quiet", " /uninstall=false", " \"a note /uninstall here\"",
            " --uninstall --silent=true", " -- --uninstall" })
            Expect(await Try(setup with { Command = setup.Command + args }, NsisRole.Other) == UninstallResult.Blocked &&
                launches == 1, "a bare installer, conflicting action, quiet mode or embedded switch cannot start");
        foreach (string args in new[] { "--uninstall \"Example App\"", "/X", "-remove" })
        {
            received = null;
            var shared = setup with { Command = setup.Command + " " + args };
            var result = await Try(shared, NsisRole.Other);
            Expect(result == UninstallResult.Failed && received?.FileName == @"C:\Tools\Setup.exe" &&
                received.Arguments == args, "preserve a shared setup's explicit registered removal switch and quoting");
        }
        Expect(await UninstallService.Execute(everything, () => everything, Launch, reviewed: plan,
            inspect: _ => throw new UnauthorizedAccessException()) == UninstallResult.Blocked && launches == 4,
            "a prelaunch inspection failure is distinct from losing a running worker");
    }
}
