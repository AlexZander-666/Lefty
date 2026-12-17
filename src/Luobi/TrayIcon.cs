using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace Luobi;

internal enum TrayOperation : uint { Add = 0, Modify = 1, Delete = 2 }

// Explorer can announce a new taskbar before it accepts icons. It can also
// announce one without dropping the old registration (e.g. a DPI change).
internal sealed class TrayRegistration(Func<TrayOperation, bool> notify, Func<bool>? present = null) : IDisposable
{
    private readonly DispatcherTimer retry = new();
    private bool stopped;
    internal bool Registered { get; private set; }
    internal int Delay { get; private set; }

    internal void Refresh()
    {
        if (stopped) return;
        retry.Stop();
        Registered = notify(TrayOperation.Modify) || notify(TrayOperation.Add);
        Delay = Registered ? 0 : Delay == 0 ? 250 : Math.Min(8000, Delay * 2);
        if (Registered && present == null) return;
        retry.Interval = Registered ? TimeSpan.FromMinutes(1) : TimeSpan.FromMilliseconds(Delay);
        retry.Tick -= Retry;
        retry.Tick += Retry;
        retry.Start();
    }

    // Explorer can lose an icon without sending TaskbarCreated. A folded
    // icon is still registered. Never delete it to change its placement.
    internal void Check()
    {
        if (!stopped && (!Registered || present?.Invoke() == false)) Refresh();
    }

    private void Retry(object? sender, EventArgs e) => Check();

    public void Dispose()
    {
        if (stopped) return;
        stopped = true;
        retry.Stop();
        retry.Tick -= Retry;
        Delay = 0;
        Registered = false;
        notify(TrayOperation.Delete);
    }
}

internal sealed class TrayIcon : Forms.NativeWindow, IDisposable
{
    private const int Callback = 0x8001;
    private static readonly int TaskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    private readonly DesktopSession session;
    private Icon? icon;
    private TrayRegistration? registration;
    internal Forms.ContextMenuStrip? Menu { get; set; }
    internal bool Registered => registration?.Registered == true;
    internal string Text { get; private set; } = "";

    internal TrayIcon(DesktopSession owner) => session = owner;

    internal void Start(Icon image)
    {
        icon = image;
        // A message-only hotkey window cannot receive shell broadcasts.
        CreateHandle(new Forms.CreateParams { Style = unchecked((int)0x80000000), ExStyle = 0x80 });
        registration = new TrayRegistration(op => Notify(op), () => InShell);
        Refresh();
    }

    internal void SetText(string value)
    {
        if (Text == value) return;
        Text = value;
        Refresh();
    }

    internal void Refresh() => registration?.Refresh();

    internal bool InShell
    {
        get
        {
            if (Handle == 0) return false;
            var key = new IconIdentifier { Size = Marshal.SizeOf<IconIdentifier>(), Window = Handle, Id = 1 };
            return Shell_NotifyIconGetRect(ref key, out _) >= 0;
        }
    }

    internal void ShowMenu()
    {
        if (Handle == 0 || registration == null) return;
        Refresh();
        Native.SetForegroundWindow(Handle);
        session.PrepareTrayMenu()?.Show(Forms.Cursor.Position);
    }

    internal void Warn(string message)
    {
        if (!Registered || !Notify(TrayOperation.Modify, message)) session.InformTray(message);
    }

    internal void DownloadResult(string message)
    {
        if (Registered && !Program.Testing) Notify(TrayOperation.Modify, message, 1);
    }

    private bool Notify(TrayOperation op, string? warning = null, int infoFlags = 2)
    {
        var data = new IconData
        {
            Size = Marshal.SizeOf<IconData>(), Window = Handle, Id = 1,
            Flags = warning == null ? 0x0F : 0x10, // message, icon, tip, state, or NIF_INFO
            StateMask = 1, State = 0, // clear application NIS_HIDDEN, preserve the user's overflow choice
            Message = Callback, Icon = icon!.Handle, Tip = Text,
            Info = warning ?? "", Title = Text, InfoFlags = infoFlags
        };
        return Shell_NotifyIconW(op, ref data);
    }

    protected override void WndProc(ref Forms.Message m)
    {
        if (m.Msg == TaskbarCreated && TaskbarCreated != 0) Refresh();
        else if (m.Msg == Callback && m.WParam == 1 && registration != null)
        {
            if (m.LParam == 0x0202) session.TrayClick(Forms.MouseButtons.Left);
            else if (m.LParam == 0x0205) ShowMenu();
        }
        else if (m.Msg != 0x0010) base.WndProc(ref m);
    }

    public void Dispose()
    {
        registration?.Dispose();
        registration = null;
        if (Handle != 0) DestroyHandle();
        Menu?.Dispose();
        Menu = null;
        icon?.Dispose();
        icon = null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconIdentifier
    {
        public int Size;
        public nint Window;
        public int Id;
        public Guid Guid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconBounds { public int Left, Top, Right, Bottom; }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int Shell_NotifyIconGetRect(ref IconIdentifier key, out IconBounds bounds);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct IconData
    {
        public int Size;
        public nint Window;
        public int Id, Flags, Message;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public int State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public int Timeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public int InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int RegisterWindowMessageW(string name);
    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern bool Shell_NotifyIconW(TrayOperation message, ref IconData data);
}
