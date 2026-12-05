using System.Reflection;
using System.Runtime.InteropServices;

namespace GramCooling;

/// <summary>
/// トレイアイコンが消えたままにならないようにする見張り。
/// - 30 秒ごとに Explorer がアイコンを持っているか確かめ（何も変えない NIM_MODIFY が失敗するか）、無ければ登録し直す
/// - 5 分ごとに、値が変わっていなくてもアイコンを描き直す（画像が空のまま残った場合に戻す）
/// </summary>
public sealed partial class TrayApp
{
    private const int IconGuardIntervalMs = 30_000;
    private const int IconRedrawEveryChecks = 10;  // 30 秒 × 10 = 5 分

    private readonly System.Windows.Forms.Timer _iconGuard = new() { Interval = IconGuardIntervalMs };
    private int _iconChecks;
    private bool _probeUnavailableLogged;

    private void StartIconGuard()
    {
        _iconGuard.Tick += (_, _) => CheckTrayIcon(redraw: ++_iconChecks % IconRedrawEveryChecks == 0);
        _iconGuard.Start();
    }

    /// <param name="redraw">値が変わっていなくても描き直す。</param>
    private void CheckTrayIcon(bool redraw)
    {
        if (!_tray.Visible)
            return;
        if (ProbeTrayIcon() == false)
        {
            Log.Write("トレイアイコンが Explorer から消えていたので登録し直す");
            _tray.Visible = false;  // WinForms の「登録済み」を戻してから
            _tray.Visible = true;   // NIM_ADD し直す
            redraw = true;
        }
        if (redraw)
        {
            _iconKey = null;
            Show();
        }
    }

    /// <summary>Explorer がアイコンを持っていれば true、無ければ false、確かめられなければ null。</summary>
    private bool? ProbeTrayIcon()
    {
        try
        {
            // WinForms は Shell_NotifyIcon の結果を見ないので、同じ hWnd と ID で自分で問い合わせる
            var t = typeof(NotifyIcon);
            var window = (NativeWindow?)t.GetField("_window", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(_tray);
            var id = t.GetField("_id", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(_tray) as uint?;
            if (window is null || window.Handle == IntPtr.Zero || id is null)
                throw new InvalidOperationException("NotifyIcon の内部フィールドが見つかりません");
            var data = new NotifyIconData
            {
                cbSize = Marshal.SizeOf<NotifyIconData>(),
                hWnd = window.Handle,
                uID = id.Value,
                szTip = "", szInfo = "", szInfoTitle = "",
            };
            return Shell_NotifyIcon(NIM_MODIFY, ref data);  // uFlags = 0 なので何も変えない
        }
        catch (Exception ex)
        {
            if (!_probeUnavailableLogged)
            {
                Log.Write("トレイアイコンの存在確認ができません: " + ex.Message);
                _probeUnavailableLogged = true;
            }
            return null;
        }
    }

    private const uint NIM_MODIFY = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);
}
