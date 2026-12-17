using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task ConcurrentToolChecks()
    {
        var custom = new Chord(Key.F8, ModifierKeys.Alt);
        var profile = AppearanceProfile.Default with { AutoTranslate = false };
        var desk = new Desk(profile);
        using var session = new DesktopSession(profile, desk, _ => throw new InvalidOperationException("Unexpected copy"));
        void Send(Feature tool) => session.DispatchShortcut(session.Map.Registrations().Single(x => x.Action == tool).Id);
        static Snip? Current() => Application.Current.Windows.OfType<Snip>().FirstOrDefault(s => s.IsVisible);
        static async Task Wait(Func<bool> ready)
        {
            for (int n = 0; n < 150 && !ready(); n++) await Task.Delay(20);
            if (!ready()) throw new TimeoutException("Independent tool handshake failed");
        }
        try
        {
            desk.Reveal();
            desk.Editor.Text = "note";
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(TypingSession.Prompt(custom, false) == "按 Alt+F8 进行输入" &&
                TypingSession.Prompt(custom, true) == "Press Alt+F8 to type", "the one-line guide follows the configured chord");
            var old = KeyMap.Default with { Simulate = new(Key.F, ModifierKeys.Control) };
            Expect(old.UpgradeDefaults().Simulate == KeyMap.Default.Simulate &&
                old.WithKeys(Feature.Simulate, [old.Simulate]).UpgradeDefaults().Simulate == old.Simulate &&
                old.WithKeys(Feature.Search, [KeyMap.Default.Simulate]).UpgradeDefaults().Simulate == old.Simulate &&
                old.WithKeys(Feature.Simulate, [custom]).UpgradeDefaults().Simulate == custom,
                "migration never overwrites a custom confirmation or takes an occupied Ctrl+5");
            desk.PreviewTypingForTest();
            Expect(desk.TypingActive && desk.TypingGuide.Text == "按 Ctrl+5 进行输入" && !desk.Status.IsVisible,
                "workspace shows only the current typing confirmation");
            Send(Feature.Scan);
            await Wait(() => Current() != null);
            var selector = Current()!;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(desk.TypingActive && desk.IndependentScanActive && desk.IsEnabled, "capture leaves the pending request intact");
            selector.SelectArea(new System.Drawing.Rectangle(80,90,170,100));
            var saved = selector.Selection;
            Expect(saved.HasValue, "the dedicated selector has completed initial layout");
            Send(Feature.Trick);
            var avatar = Application.Current.Windows.OfType<AvatarWindow>().Single();
            await Wait(() => avatar.PetSkin >= 0 || !avatar.IsVisible || avatar.Opacity == 0);
            Expect(desk.TypingActive && selector.IsVisible && selector.Selection == saved &&
                !avatar.IsActive && desk.Editor.Text == "note",
                $"shuffle preserves selection and request (pending={desk.TypingActive}, shown={selector.IsVisible}, " +
                $"same={selector.Selection == saved}, petFocus={avatar.IsActive}, draft={desk.Editor.Text == "note"})");
            selector.Close();
            await Wait(() => !desk.IndependentScanActive);
            Expect(desk.TypingActive && desk.TypingGuide.Text == "按 Ctrl+5 进行输入" && desk.Editor.Text == "note",
                "closing a snip returns to the same confirmation without committing text");
            Send(Feature.Entry);
            var quick = Application.Current.Windows.OfType<Quick>().Single(q => q.IsVisible);
            Expect(desk.TypingActive && desk.IsVisible && quick.IsEnabled, "quick note can open without disarming a workspace request");
            desk.CancelTyping();
            quick.Entry.Text = "quick";
            quick.ConfigureKeys(KeyMap.Default.WithKeys(Feature.Simulate,[custom]));
            quick.PreviewTypingForTest();
            Send(Feature.Scan);
            await Wait(() => Current() != null);
            Send(Feature.Trick);
            Current()!.Close();
            await Wait(() => !desk.IndependentScanActive);
            Expect(quick.TypingActive && quick.TypingGuide.Text == "按 Alt+F8 进行输入" && quick.Entry.Text == "quick",
                "quick note keeps its custom confirmation after capture and shuffle");
            quick.Entry.AppendText("!");
            Expect(!quick.TypingActive, "editing a draft still invalidates the previous confirmation");
        }
        finally
        {
            Current()?.Close();
            session.Dispose();
            desk.Close();
        }
    }
}
