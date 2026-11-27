using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using NetDuck.Native;

namespace NetDuck.Services;

internal sealed class TrayIcon : IDisposable
{
    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;
    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint LeftButtonDoubleClick = 0x00000203;
    private const uint RightButtonUp = 0x00000205;
    private const uint NinSelect = 0x00000400;
    private const uint NinKeySelect = 0x00000401;
    private const uint WmContextMenu = 0x0000007B;
    private const uint IconId = 1;

    private NotifyIconData _data;
    private readonly Icon _icon;
    private bool _added;

    public bool IsAdded => _added;

    public event EventHandler? Activated;
    public event EventHandler? MenuRequested;

    public TrayIcon(IntPtr windowHandle, Icon icon)
    {
        _icon = icon;
        _data = new NotifyIconData
        {
            Size = Marshal.SizeOf<NotifyIconData>(),
            WindowHandle = windowHandle,
            Id = IconId,
            Flags = NifMessage | NifIcon | NifTip,
            CallbackMessage = Win32.TrayCallbackMessage,
            IconHandle = icon.Handle,
            Tip = "NetDuck 网络流量监控"
        };
        for (var attempt = 0; attempt < 3; attempt++)
        {
            _added = ShellNotifyIcon(NimAdd, ref _data);
            if (_added)
            {
                break;
            }

            Thread.Sleep(150);
        }
    }

    public void UpdateToolTip(string toolTip)
    {
        if (!_added)
        {
            return;
        }

        var text = string.IsNullOrWhiteSpace(toolTip) ? "NetDuck" : toolTip.Trim();
        if (text.Length > 127)
        {
            text = text[..127];
        }

        if (string.Equals(_data.Tip, text, StringComparison.Ordinal))
        {
            return;
        }

        _data.Tip = text;
        ShellNotifyIcon(NimModify, ref _data);
    }

    public bool HandleMessage(int message, IntPtr wParam, IntPtr lParam)
    {
        if (message != Win32.TrayCallbackMessage || wParam.ToInt32() != IconId)
        {
            return false;
        }

        var action = (uint)(lParam.ToInt64() & 0xFFFF);
        if (action is LeftButtonDoubleClick or NinSelect or NinKeySelect)
        {
            Activated?.Invoke(this, EventArgs.Empty);
            return true;
        }

        if (action is RightButtonUp or WmContextMenu)
        {
            MenuRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        return false;
    }

    public void Dispose()
    {
        if (_added)
        {
            ShellNotifyIcon(NimDelete, ref _data);
            _added = false;
        }

        _icon.Dispose();
    }

    private static bool ShellNotifyIcon(uint command, ref NotifyIconData data)
    {
        return Shell_NotifyIconW(command, ref data);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int Size;
        public IntPtr WindowHandle;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr IconHandle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Info;
        public uint TimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIconW(uint message, ref NotifyIconData data);
}
