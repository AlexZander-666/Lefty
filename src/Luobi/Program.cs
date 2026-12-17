using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;

namespace Luobi;

// One automatic desktop pet and one first choice of shortcuts per login.
// This lease is independent of the installation's activation route. Never
// signal an old copy, even when it still owns the pre-1.3.5 session.
internal sealed class DesktopPresence(string legacy, string shared) : IDisposable
{
    private Mutex? lease;
    internal bool TryLead()
    {
        if (lease != null) return true;
        try
        {
            if (Mutex.TryOpenExisting(legacy, out var earlier))
            {
                earlier.Dispose();
                return false;
            }
            var candidate = new Mutex(false, shared, out bool first);
            if (first) lease = candidate;
            else candidate.Dispose();
            return first;
        }
        // An elevated copy may own the optional lease. The new tray must
        // still start without requesting access or disturbing that copy.
        catch (UnauthorizedAccessException) { return false; }
    }
    public void Dispose() { lease?.Dispose(); lease = null; }
}

internal static class Program
{
    private const string InstanceName = @"Local\Luobi.1.";
    // Portable installations can sit behind a junction or a drive alias.
    // Resolve the actual running file, without storing or exposing its path.
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle file,
        StringBuilder path, uint capacity, uint flags);

    internal static (string Single, string Wake) InstanceNames(string executable, string version, bool lite)
    {
        string path = Path.GetFullPath(executable);
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new StringBuilder(512);
            uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
            if (length >= buffer.Capacity && length <= 32768)
            {
                buffer.EnsureCapacity((int)length);
                length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
            }
            if (length > 0 && length < buffer.Capacity) path = buffer.ToString();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
        string scope = @"Local\Luobi.2." + version + (lite ? ".Lite." : ".Full.") + Convert.ToHexString(hash);
        return (scope + ".Desktop", scope + ".Show");
    }
    internal static bool Testing { get; private set; }
    internal static string? MinerUToken { get; private set; }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--test-receiver"]) { Checks.ReceiveFixture(); return 0; }
        if (args is ["--test-wpf"]) { Checks.WpfFixture(); return 0; }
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
        if (args is ["--self-test", "--link-only"])
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try { Checks.LinkDownloadChecks(); Console.WriteLine("PASS link download"); return 0; }
            catch (Exception ex) { Console.WriteLine("FAIL " + ex); return 1; }
        }
        if (args is ["--self-test", "--interface-only"])
        {
            var tests = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            tests.Startup += async (_, _) =>
            {
                try { await Checks.InterfaceChecks(); tests.Shutdown(0); }
                catch (Exception ex) { Console.WriteLine("FAIL " + ex); tests.Shutdown(1); }
            };
            return tests.Run();
        }
        var (instance, signalName) = Testing ? (InstanceName + "Tests", InstanceName + "Check") :
            InstanceNames(Environment.ProcessPath!, ReleaseClient.CurrentVersion, !Features.TranslationAvailable);
        // Create the auto-reset event first so a concurrent launch cannot
        // signal and close its last handle before the owner starts listening.
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, signalName);
        using var single = new Mutex(false, instance, out var first);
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
                app.Dispatcher.BeginInvoke(new Action(session.Reopen)), null, -1, false);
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
