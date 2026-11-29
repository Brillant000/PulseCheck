using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace PulseCheck;

/// <summary>
/// A Windows notification (tray balloon, shown as a toast on Windows 10/11) without any extra library.
/// Must be called from the UI thread. Clicking the notification runs <c>onClick</c>.
/// </summary>
internal static class Notifier
{
    const int NIM_ADD = 0, NIM_DELETE = 2;
    const int NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_INFO = 0x10;
    const int WM_TRAY = 0x8001, NIN_BALLOONUSERCLICK = 0x405;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NotifyIconData
    {
        public int cbSize; public IntPtr hWnd; public int uID; public int uFlags; public int uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState; public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(int message, ref NotifyIconData data);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, IntPtr[]? large, IntPtr[]? small, uint count);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);

    /// <param name="level">1 = information, 2 = warning, 3 = error (the icon of the notification).</param>
    public static async Task ShowAsync(string title, string text, int level, Action onClick, int keepMs)
    {
        var clicked = new TaskCompletionSource<bool>();
        var src = new HwndSource(new HwndSourceParameters("PulseCheckNotify") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        src.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == WM_TRAY && ((int)l & 0xFFFF) == NIN_BALLOONUSERCLICK)
            {
                handled = true;
                try { onClick(); } catch { }
                clicked.TrySetResult(true);
            }
            return IntPtr.Zero;
        });

        var small = new IntPtr[1];
        try { ExtractIconEx(Environment.ProcessPath ?? "", 0, null, small, 1); } catch { }
        var d = new NotifyIconData
        {
            hWnd = src.Handle, uID = 1, uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_INFO, uCallbackMessage = WM_TRAY,
            hIcon = small[0], szTip = "PulseCheck",
            szInfo = Clip(text, 255), szInfoTitle = Clip(title, 63), dwInfoFlags = level,
        };
        d.cbSize = Marshal.SizeOf(d);
        try
        {
            if (!Shell_NotifyIcon(NIM_ADD, ref d)) return;
            await Task.WhenAny(clicked.Task, Task.Delay(keepMs));
        }
        finally
        {
            Shell_NotifyIcon(NIM_DELETE, ref d);
            if (small[0] != IntPtr.Zero) DestroyIcon(small[0]);
            src.Dispose();
        }
    }

    static string Clip(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
