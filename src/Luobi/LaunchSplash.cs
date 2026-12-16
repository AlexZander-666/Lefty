using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Luobi;

// The workbench editor keeps focus throughout. This window contains
// only the brand mark and never intercepts the pointer or keyboard.
internal sealed class LaunchSplash : Window
{
    private const int ExStyle = -20, ClickThrough = 0x20, NoActivate = 0x8000000;
    private readonly Desk entry;
    private readonly DispatcherTimer timeout = new() { Interval = TimeSpan.FromSeconds(4) };
    private bool finished;
    internal LaunchLight Light { get; } = new();
    internal System.Drawing.Rectangle Display { get; } = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
    internal double EntryOpacity { get; private set; }
    internal static bool Enabled => SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;

    internal LaunchSplash(Desk entry)
    {
        this.entry = entry;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Transparent;
        AllowsTransparency = true;
        ShowActivated = ShowInTaskbar = Focusable = IsHitTestVisible = false;
        Topmost = true;
        Width = Height = LaunchLight.Size;
        Content = Light;
        SourceInitialized += (_, _) =>
        {
            var hwnd = this.Handle();
            MakePassive(hwnd);
            Center();
        };
        ContentRendered += OnRendered;
        timeout.Tick += Interrupt;
    }

    private void Center()
    {
        var hwnd = this.Handle();
        if (!Native.GetWindowRect(hwnd, out var frame)) return;
        int x = Display.Left + (Display.Width - (frame.Right - frame.Left)) / 2;
        int y = Display.Top + (Display.Height - (frame.Bottom - frame.Top)) / 2;
        Native.SetWindowPos(hwnd, 0, x, y, 0, 0, 0x15);
    }

    internal void Present()
    {
        SetEntryOpacity(0);
        entry.Reveal();
        if (!entry.IsVisible) { Close(); return; }
        entry.PreviewKeyDown += Interrupt;
        entry.PreviewTextInput += Interrupt;
        entry.PreviewMouseDown += Interrupt;
        entry.Deactivated += Interrupt;
        entry.IsVisibleChanged += VisibilityChanged;
        timeout.Start();
        try { Show(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            if (!finished) Close();
        }
    }

    private void OnRendered(object? sender, EventArgs e)
    {
        ContentRendered -= OnRendered;
        if (finished) return;
        Center(); // Recheck physical bounds after a mixed-DPI monitor change.
        Light.Frame += Advance;
        Light.Play(Finish);
    }

    private void Advance(double seconds)
    {
        if (seconds > 1.1) SetEntryOpacity(LaunchLight.Ease(seconds, 1.1, LaunchLight.Duration));
    }

    private void SetEntryOpacity(double value)
    {
        entry.Opacity = EntryOpacity = value;
    }

    private void Finish()
    {
        if (!finished) Close();
    }

    private void Interrupt(object? sender, EventArgs e) => Finish();
    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!entry.IsVisible) Finish();
    }

    protected override void OnClosed(EventArgs e)
    {
        finished = true;
        timeout.Stop();
        ContentRendered -= OnRendered;
        Light.Frame -= Advance;
        Light.Stop();
        entry.PreviewKeyDown -= Interrupt;
        entry.PreviewTextInput -= Interrupt;
        entry.PreviewMouseDown -= Interrupt;
        entry.Deactivated -= Interrupt;
        entry.IsVisibleChanged -= VisibilityChanged;
        SetEntryOpacity(1);
        base.OnClosed(e);
    }

    internal static void MakePassive(nint hwnd) =>
        SetWindowLong(hwnd, ExStyle, GetWindowLong(hwnd, ExStyle) | ClickThrough | NoActivate);

    internal static bool IsPassive(nint hwnd) =>
        (GetWindowLong(hwnd, ExStyle) & (ClickThrough | NoActivate)) == (ClickThrough | NoActivate);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(nint hwnd, int index, int value);
}
