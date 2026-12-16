using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;

namespace Luobi;

internal static class Program
{
    private const string InstanceName = @"Local\Luobi.1.";
    internal static bool Testing { get; private set; }
    internal static string? MinerUToken { get; private set; }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--test-receiver"]) { Checks.ReceiveFixture(); return 0; }
        if (args is ["--test-wpf"]) { Checks.WpfFixture(); return 0; }
        if (args is ["--test-uninstall-worker", var mode]) return Checks.UninstallWorkerFixture(mode);
        bool probe = args is ["--test-relaunch"];
        Testing = probe || Array.IndexOf(args, "--self-test") >= 0;
        // Keep an optional token out of the environment inherited by helper
        // programs. The user's Windows settings and parent process are unchanged.
        if (!Testing && Features.MinerUAvailable) MinerUToken = Environment.GetEnvironmentVariable("MINERU_API_KEY");
        Environment.SetEnvironmentVariable("MINERU_API_KEY", null, EnvironmentVariableTarget.Process);
        if (Testing)
        {
            Native.AttachConsole(uint.MaxValue);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        }
        using var single = new Mutex(false, InstanceName + (Testing ? "Tests" : "Desktop"), out var first);
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + (Testing ? "Check" : "Show"));
        if (!first)
        {
            if (!Testing || probe) { wake.Set(); return 0; }
            return 2;
        }
        if (probe) return 3;
        // Let WPF select the rendering tier for full-screen previews, resizes and
        // scrolling. It retains its software fallback on unsupported displays.
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        if (!Testing || Array.IndexOf(args, "--startup-only") >= 0)
        {
            using var session = new DesktopSession(Testing ? AppearanceProfile.Default : AppearanceStore.Load(AppearanceStore.FilePath));
            var resume = ThreadPool.RegisterWaitForSingleObject(wake, (_,_) =>
                app.Dispatcher.BeginInvoke(new Action(session.ShowDesk)), null, -1, false);
            if (!Testing) app.Startup += (_, _) => session.Start();
            else app.Startup += async (_, _) =>
            {
                try { await Checks.Startup(session); app.Shutdown(0); }
                catch (Exception ex) { Console.WriteLine("FAIL " + ex); app.Shutdown(1); }
            };
            try { return app.Run(); }
            finally { resume.Unregister(null); }
        }
        var panel = new Desk();
        app.MainWindow = panel;
        var signal = ThreadPool.RegisterWaitForSingleObject(wake, (_,_) =>
            app.Dispatcher.BeginInvoke(new Action(panel.Reveal)), null, -1, false);
        app.Startup += async (_, _) =>
        {
            try { await Checks.Run(panel, args); app.Shutdown(0); }
            catch (Exception ex) { Console.WriteLine("FAIL " + ex); app.Shutdown(1); }
        };
        try { return app.Run(); }
        finally { signal.Unregister(null); panel.CleanUp(); }
    }
}
