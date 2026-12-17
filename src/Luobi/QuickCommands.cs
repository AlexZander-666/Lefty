using System;
using System.Diagnostics;
using System.Windows;

namespace Luobi;

internal partial class Quick
{
    private TypingSession? typing;
    internal event Action<Feature>? CommandRequested;
    internal Action<string> Search { get; set; } =
        url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    private void RunCommand(Feature command)
    {
        if (Voice.Active)
        {
            Error(L("请先完成或取消听写。", "Finish or cancel dictation first."));
            return;
        }
        ResetFeedback();
        switch (command)
        {
            case Feature.Search:
                if (Desk.SearchDraft(Entry, Search) is { } error) Error(this.T(error));
                break;
            case Feature.Pin:
                Topmost = !Topmost;
                Error(Topmost ? L("已置顶。", "Always on top enabled.") : L("已取消置顶。", "Always on top disabled."));
                break;
            case Feature.StartTyping:
                if (string.IsNullOrWhiteSpace(Entry.Text)) { Entry.Focus(); break; }
                typing ??= new TypingSession(this, Entry, TypingRow, TypingGuide, Notify);
                typing.Start(map, english);
                break;
            default:
                CommandRequested?.Invoke(command);
                break;
        }
    }

    private void Notify(string message, bool error)
    {
        if (message.Length == 0) ResetFeedback();
        else Error(this.T(message));
    }

    private void CancelTypingClick(object sender, RoutedEventArgs e) => CancelTyping();
    internal bool CancelTyping() => typing?.Cancel() == true;
    internal bool TypingActive => typing?.Active == true;
    internal TypingSession? ActiveTyping => TypingActive ? typing : null;
    internal void PreviewTypingForTest()
    {
        if (!Program.Testing) throw new InvalidOperationException();
        typing ??= new TypingSession(this, Entry, TypingRow, TypingGuide, Notify);
        typing.PreviewForTest(map, english);
    }
}
