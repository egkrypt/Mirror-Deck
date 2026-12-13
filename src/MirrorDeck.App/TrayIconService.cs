using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace MirrorDeck.App;

/// <summary>
/// Native Win32 Shell_NotifyIconW system tray icon (no WinForms dependency) with
/// Idle/Streaming status tooltip and context menu.
/// </summary>
internal sealed class TrayIconService : IDisposable
{
    private const uint WmAppTray = 0x8000 + 42;
    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;
    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const int WmLButtonDblClk = 0x0203;
    private const int WmRButtonUp = 0x0205;
    private const int IdiApplication = 32512;

    private HwndSource? hwndSource;
    private nint iconHandle;
    private bool added;
    private readonly ContextMenu menu;

    public event EventHandler? OpenRequested;
    public event EventHandler? TogglePauseRequested;
    public event EventHandler? DisconnectRequested;
    public event EventHandler? QuitRequested;

    private readonly MenuItem pauseItem;
    private readonly MenuItem disconnectItem;

    public TrayIconService(Window hostWindow)
    {
        pauseItem = new MenuItem { Header = "Pause receiving" };
        pauseItem.Click += (_, _) => TogglePauseRequested?.Invoke(this, EventArgs.Empty);

        disconnectItem = new MenuItem { Header = "Disconnect current", IsEnabled = false };
        disconnectItem.Click += (_, _) => DisconnectRequested?.Invoke(this, EventArgs.Empty);

        var openItem = new MenuItem { Header = "Open MirrorDeck", FontWeight = FontWeights.SemiBold };
        openItem.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);

        var quitItem = new MenuItem { Header = "Quit MirrorDeck" };
        quitItem.Click += (_, _) => QuitRequested?.Invoke(this, EventArgs.Empty);

        menu = new ContextMenu();
        menu.Items.Add(openItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(pauseItem);
        menu.Items.Add(disconnectItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(quitItem);

        var helper = new WindowInteropHelper(hostWindow);
        if (helper.Handle != 0)
        {
            Attach(helper.Handle);
        }
        else
        {
            hostWindow.SourceInitialized += (_, _) => Attach(new WindowInteropHelper(hostWindow).Handle);
        }
    }

    private void Attach(nint hwnd)
    {
        if (added || hwnd == 0) return;
        hwndSource = HwndSource.FromHwnd(hwnd);
        hwndSource?.AddHook(WndProc);
        iconHandle = LoadIcon(0, (nint)IdiApplication);

        var data = CreateData(hwnd, "MirrorDeck — Ready");
        added = Shell_NotifyIconW(NimAdd, ref data);
    }

    public void UpdateState(bool streaming, bool paused, string statusText)
    {
        pauseItem.Header = paused ? "Resume receiving" : "Pause receiving";
        disconnectItem.IsEnabled = streaming;
        if (!added || hwndSource is null) return;

        string tip = $"MirrorDeck — {statusText}";
        if (tip.Length > 120) tip = tip[..120];
        var data = CreateData(hwndSource.Handle, tip);
        Shell_NotifyIconW(NimModify, ref data);
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmAppTray)
        {
            int mouseMsg = (int)(lParam.ToInt64() & 0xFFFF);
            if (mouseMsg == WmLButtonDblClk)
            {
                OpenRequested?.Invoke(this, EventArgs.Empty);
                handled = true;
            }
            else if (mouseMsg == WmRButtonUp)
            {
                menu.IsOpen = true;
                handled = true;
            }
        }
        return 0;
    }

    private NotifyIconData CreateData(nint hwnd, string tooltip) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
        hWnd = hwnd,
        uID = 1,
        uFlags = NifMessage | NifIcon | NifTip,
        uCallbackMessage = WmAppTray,
        hIcon = iconHandle,
        szTip = tooltip
    };

    public void Dispose()
    {
        if (added && hwndSource is not null)
        {
            var data = CreateData(hwndSource.Handle, string.Empty);
            Shell_NotifyIconW(NimDelete, ref data);
            added = false;
        }
        hwndSource?.RemoveHook(WndProc);
        hwndSource = null;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NotifyIconData lpData);

    [DllImport("user32.dll")]
    private static extern nint LoadIcon(nint hInstance, nint lpIconName);
}
