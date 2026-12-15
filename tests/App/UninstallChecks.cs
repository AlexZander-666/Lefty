using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Luobi;

internal static partial class Checks
{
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
        int launches = 0;
        Task<int> Fake(ProcessStartInfo start) { launches++; return Task.FromResult(0); }
        Expect(await UninstallService.Execute(app, () => app with { Version = "2" }, Fake) == UninstallResult.Changed &&
            launches == 0, "changed installation cannot start");
        Expect(await UninstallService.Execute(app, () => app, Fake) == UninstallResult.StillInstalled &&
            launches == 1, "successful exit alone never authorizes cleanup");
        Expect(await UninstallService.Execute(app, () => app, _ => Task.FromResult(1602)) == UninstallResult.Cancelled &&
            await UninstallService.Execute(app, () => app, _ => Task.FromResult(3010)) == UninstallResult.RestartRequired &&
            await UninstallService.Execute(app, () => app, _ => Task.FromResult(1)) == UninstallResult.Failed,
            "cancellation, reboot and failure block cleanup");
        Expect(await UninstallService.Execute(app, () => launches == 1 ? app : null, Fake) == UninstallResult.Removed &&
            launches == 2, "verified removal enables reviewed cleanup");
    }
}
