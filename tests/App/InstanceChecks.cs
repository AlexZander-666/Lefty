using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    private static void InstanceChecks()
    {
        var actual = Environment.ProcessPath!;
        var identity = Program.InstanceNames(actual, ReleaseClient.CurrentVersion, !Features.TranslationAvailable);
        Expect(identity == Program.InstanceNames(actual.ToUpperInvariant(), ReleaseClient.CurrentVersion, !Features.TranslationAvailable)
            && !identity.Single.Contains(Path.GetDirectoryName(actual)!, StringComparison.OrdinalIgnoreCase),
            "the running installation resolves to a stable private name");
        var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var exe = Path.Combine(root, "A", "Lefty.exe");
        var first = Program.InstanceNames(exe, "1.3.5", false);
        var other = Program.InstanceNames(Path.Combine(root, "B", "Lefty.exe"), "1.3.5", false);
        Expect(first.Single != other.Single && first.Wake != other.Wake,
            "installations in separate folders each reach tray startup");
        Expect(first == Program.InstanceNames(Path.Combine(root, "A", ".", "lefty.EXE"), "1.3.5", false),
            "same installation has one case-insensitive activation route");
        foreach (var different in new[] { Program.InstanceNames(exe, "1.3.4", false),
            Program.InstanceNames(exe, "1.3.5", true), (Single: @"Local\Luobi.1.Desktop", Wake: @"Local\Luobi.1.Show") })
            Expect(first.Single != different.Single && first.Wake != different.Wake,
                "version, edition and legacy activation names stay distinct");

        // The random root ensures we never signal an installed instance.
        using var lockA = new Mutex(false, first.Single, out bool a);
        using var wakeA = new EventWaitHandle(false, EventResetMode.AutoReset, first.Wake);
        using var lockB = new Mutex(false, other.Single, out bool b);
        using var wakeB = new EventWaitHandle(false, EventResetMode.AutoReset, other.Wake);
        using var duplicate = new Mutex(false, other.Single, out bool launch);
        using var signal = EventWaitHandle.OpenExisting(other.Wake);
        Expect(a && b && !launch && signal.Set() && wakeB.WaitOne(0) && !wakeA.WaitOne(0),
            "opening B twice wakes only B while A remains running");

        var legacy = first.Single + ".legacy";
        var shared = first.Single + ".primary";
        using var lead = new DesktopPresence(legacy, shared);
        using var next = new DesktopPresence(legacy, shared);
        using (var previous = new Mutex(false, legacy))
            Expect(!lead.TryLead() && !next.TryLead(), "a legacy session retains its hotkeys without blocking either tray");
        Expect(lead.TryLead() && lead.TryLead() && !next.TryLead(), "only one new instance automatically restores the pet");
        lead.Dispose();
        Expect(next.TryLead(), "closing the first owner releases the shortcut retry and pet lease");
    }

    private static async Task CheckHandover(Desk panel)
    {
        panel.Show();
        panel.UpdateLayout();
        var legacyName = @"Local\Luobi.Fixture." + Guid.NewGuid().ToString("N");
        using var previous = new Mutex(false, legacyName);
        var occupied = Enumerable.Range((int)Key.F13, 12)
            .Select(k => new Chord((Key)k, ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt))
            .First(k => k.Register(panel.Handle(), 87));
        try
        {
            var map = KeyMap.Default.WithPins([Feature.Entry]).WithRemoval(true).WithKeys(Feature.Entry, [occupied]);
            using var session = new DesktopSession(AppearanceProfile.Default with { Shortcuts = map },
                panel, presence: new DesktopPresence(legacyName, legacyName + ".lead"));
            session.Start(showConflictDialog: false);
            var id = map.Global().Single().Id;
            panel.Editor.Text = "retained";
            Expect(session.HasTray && !session.HasKey(id) && panel.Status.Text.Contains("另一份"),
                "the new copy has a usable tray while the previous instance holds its shortcut");
            panel.Fold();
            Expect(Native.UnregisterHotKey(panel.Handle(), 87), "only the synthetic shortcut owner releases its key");
            previous.Dispose();
            for (int n = 0; n < 100 && !session.HasKey(id); n++) await Task.Delay(60);
            Expect(session.HasKey(id) && !panel.IsVisible && session.HasTray && panel.Editor.Text == "retained",
                "automatic handover reclaims the released key without showing the workspace or clearing a draft");
            session.Reopen();
            Expect(panel.IsVisible && session.HasKey(id) && panel.Editor.Text == "retained",
                "reopening the new copy keeps the recovered registration and the same draft");
        }
        finally { Native.UnregisterHotKey(panel.Handle(), 87); }
    }

    private static void ShellIconChecks()
    {
        using var session = new DesktopSession(AppearanceProfile.Default);
        using var first = new TrayIcon(session);
        using var second = new TrayIcon(session);
        using var stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Luobi.ico")).Stream;
        using var icon = new System.Drawing.Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
        first.SetText("Lefty · Test A");
        second.SetText("Lefty · Test B");
        first.Start((System.Drawing.Icon)icon.Clone());
        second.Start((System.Drawing.Icon)icon.Clone());
        Expect(first.Handle != second.Handle && first.Registered && first.InShell && second.Registered && second.InShell,
            "Explorer recognizes both test icons with the same numeric id on independent handles");
        first.Dispose();
        second.Refresh();
        Expect(!first.Registered && !first.InShell && second.Registered && second.InShell,
            "removing one test tray leaves the second registered with Explorer");
    }
}
