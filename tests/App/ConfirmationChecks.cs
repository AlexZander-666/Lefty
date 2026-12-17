using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static void ConfirmationChecks()
    {
        foreach (var style in new[]
        {
            Appearance.Default,
            Appearance.Default with { Dark = true, English = true },
            Appearance.Default with { Ivory = true, English = true }
        })
        {
            string text = style.English
                ? "Quit and clear all drafts and recent entries?"
                : "退出将清除草稿和全部快写记录，确定退出吗？";
            string action = style.English ? "Quit and clear" : "退出并清除";
            var prompt = new Confirmation.Dialog(null, style, text, action);
            string name = style.Dark ? "confirm-dark-en" : style.Ivory ? "confirm-ivory-en" : "confirm";
            try
            {
                var root = (FrameworkElement)prompt.Content;
                root.Measure(new Size(prompt.Width, double.PositiveInfinity));
                root.Arrange(new Rect(0, 0, prompt.Width, root.DesiredSize.Height));
                root.UpdateLayout();
                Expect(prompt.Title == (style.English ? "Lefty" : "左助") && prompt.Message.Text == text &&
                    AutomationProperties.GetName(prompt.CancelAction) == (style.English ? "Cancel" : "取消") &&
                    AutomationProperties.GetName(prompt.AcceptAction) == action, name + " localized title, warning and actions");
                Expect(prompt.CancelAction.ToolTip as string == AutomationProperties.GetName(prompt.CancelAction) &&
                    prompt.CancelAction.ContentTemplate != null && prompt.AcceptAction.ToolTip as string == action &&
                    prompt.AcceptAction.Content is TextBlock label && label.Text == action,
                    name + " cancel icon is labeled and the confirmation states its consequence");
                Expect(!prompt.Accepted && prompt.CancelAction.IsDefault && prompt.CancelAction.IsCancel &&
                    !prompt.AcceptAction.IsDefault && FocusManager.GetFocusedElement(prompt) == prompt.CancelAction,
                    name + " Enter and Escape default to cancellation");
                Expect(((SolidColorBrush)prompt.Surface.Background).Color ==
                    ((SolidColorBrush)prompt.Resources["Paper"]).Color &&
                    prompt.AcceptAction.ActualWidth >= 88 && prompt.CancelAction.ActualWidth >= 88 &&
                    prompt.AcceptAction.TranslatePoint(new Point(), root).X + prompt.AcceptAction.ActualWidth <= root.ActualWidth,
                    name + " themed and contained actions");
                if (snapshots != null)
                {
                    var image = new RenderTargetBitmap((int)Math.Ceiling(prompt.Width),
                        (int)Math.Ceiling(root.DesiredSize.Height), 96, 96, PixelFormats.Pbgra32);
                    image.Render(root);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    using var output = File.Create(Path.Combine(snapshots, name + ".png"));
                    encoder.Save(output);
                }
            }
            finally { prompt.Close(); }
            Expect(!prompt.Accepted, name + " closing the window cancels");
            var notice = new Confirmation.Dialog(null, style, text, null);
            try
            {
                Expect(notice.CancelAction.ContentTemplate != null && notice.CancelAction.IsDefault &&
                    notice.CancelAction.ToolTip as string == (style.English ? "OK" : "知道了") &&
                    notice.AcceptAction.Visibility == Visibility.Collapsed, name + " notice has only a labeled OK icon");
            }
            finally { notice.Close(); }
        }

        var hidden = new Window();
        try
        {
            foreach (bool accept in new[] { false, true })
            {
                var dialog = new Confirmation.Dialog(hidden, Appearance.Default with { English = true },
                    "Quit and clear all drafts and recent entries?", "Quit and clear");
                Expect(dialog.Owner == null, "ignore unshown confirmation owner");
                var selected = accept ? dialog.AcceptAction : dialog.CancelAction;
                selected.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Expect(dialog.Accepted == accept, "only the explicit confirmation action accepts");
            }
        }
        finally { hidden.Close(); }
    }
}
