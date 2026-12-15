using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;

namespace Luobi;

internal partial class Quick
{
    private readonly DualCursor follow = new();
    private TypingSession? typing;
    private Point dragAnchor;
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
        if (command != Feature.StartTyping) CancelTyping();
        ResetFeedback();
        switch (command)
        {
            case Feature.Copy:
                if (Entry.Text.Length == 0) { Error(this.T("先写下要复制的内容。")); break; }
                try { copy(Entry.Text); }
                catch (Exception) { Error(this.T("剪贴板正忙，请稍后重试。")); }
                break;
            case Feature.Search:
                follow.StopFollowing();
                if (Desk.SearchDraft(Entry, Search) is { } error) Error(this.T(error));
                break;
            case Feature.Pin:
                follow.StopFollowing();
                Topmost = !Topmost;
                Error(Topmost ? L("已置顶。", "Always on top enabled.") : L("已取消置顶。", "Always on top disabled."));
                break;
            case Feature.Follow:
                if (follow.IsEnabled) follow.StopFollowing();
                else
                {
                    FollowButton.Visibility = Visibility.Visible;
                    follow.Start(this, Entry, reason =>
                    {
                        FollowButton.Visibility = Visibility.Collapsed;
                        if (reason != null) Error(this.T(reason));
                    });
                }
                break;
            case Feature.Drag:
                if (string.IsNullOrWhiteSpace(Entry.Text))
                {
                    Error(L("请先输入要拖出的文字。", "Enter text to drag first."));
                    break;
                }
                DragButton.Visibility = DragButton.IsVisible ? Visibility.Collapsed : Visibility.Visible;
                break;
            case Feature.StartTyping:
                follow.StopFollowing();
                typing ??= new TypingSession(this, Entry, TypingRow, TypingGuide, Notify);
                typing.Start(map, english);
                break;
            default:
                if (command != Feature.Translate) follow.StopFollowing();
                CommandRequested?.Invoke(command);
                break;
        }
    }

    private void Notify(string message, bool error)
    {
        if (message.Length == 0) ResetFeedback();
        else Error(this.T(message));
    }

    private void EndFollow(object sender, RoutedEventArgs e)
    {
        follow.StopFollowing();
        Entry.Focus();
    }

    private void BeginDrag(object sender, MouseButtonEventArgs e) => dragAnchor = e.GetPosition(DragButton);
    private void ExplainDrag(object sender, RoutedEventArgs e) => Error(this.T("按住「拖出文字」拖到输入框后松开。"));
    private void DragMoveText(object sender, MouseEventArgs e) =>
        Desk.DragDraft(DragButton, Entry.Text, dragAnchor, e, () => { CancelTyping(); follow.StopFollowing(); },
            Notify, ResetFeedback);

    private void CancelTypingClick(object sender, RoutedEventArgs e) => CancelTyping();
    internal bool CancelTyping() => typing?.Cancel() == true;
}
