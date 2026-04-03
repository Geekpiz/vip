using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using System.Windows.Interop;
using System.Text;

namespace classM_뚫기;

public partial class MainWindow : Window
{
    // ─── Win32 API ─────────────────────────────────────────────
    [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    // ─── 상수 ───────────────────────────────────────────────────
    static readonly IntPtr HWND_TOPMOST   = new(-1);
    static readonly IntPtr HWND_NOTOPMOST = new(-2);
    const uint SWP_NOSIZE       = 0x0001;
    const uint SWP_NOMOVE       = 0x0002;
    const uint SWP_NOACTIVATE   = 0x0010;
    const uint SWP_HIDEWINDOW   = 0x0080;
    const int  SW_MINIMIZE      = 6;
    const int  SW_MAXIMIZE      = 3;
    const int  SW_SHOWNORMAL    = 1;
    const int  SW_RESTORE       = 9;
    const int  GWL_STYLE        = -16;
    const int  GWL_EXSTYLE      = -20;
    const int  WS_EX_TOOLWINDOW = 0x00000080;
    const int  WS_EX_APPWINDOW  = 0x00040000;
    const int  WS_MINIMIZEBOX   = 0x00020000;

    // WM 메시지
    const int WM_WINDOWPOSCHANGING = 0x0046;
    const int WM_SYSCOMMAND        = 0x0112;
    const int SC_MINIMIZE          = 0xF020;

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr hwnd, hwndInsertAfter;
        public int x, y, cx, cy;
        public uint flags;
    }

    // ─── 상태 변수 ──────────────────────────────────────────────
    private bool _canClose           = false;
    private DispatcherTimer _guardTimer;
    private IntPtr _targetAppHandle  = IntPtr.Zero;
    private Process? _targetProcess  = null;
    private IntPtr _myHandle         = IntPtr.Zero;
    private IntPtr _shellWindow      = IntPtr.Zero;
    private HwndSource? _hwndSource  = null;

    private static readonly string[] ClassMProcessNames =
        { "classm", "class m", "class_m" };

    public MainWindow()
    {
        InitializeComponent();
        _guardTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        _guardTimer.Tick += (s, e) => MaintainDefense();
        _guardTimer.Start();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _myHandle    = new WindowInteropHelper(this).Handle;
        _shellWindow = GetShellWindow();

        // ── 버그 2 수정: WndProc 훅으로 최소화 원천 차단 ──────
        _hwndSource = HwndSource.FromHwnd(_myHandle);
        _hwndSource?.AddHook(WndProc);

        // Win32 레벨에서 최소화 버튼 스타일 제거
        int style = GetWindowLong(_myHandle, GWL_STYLE);
        SetWindowLong(_myHandle, GWL_STYLE, style & ~WS_MINIMIZEBOX);
    }

    // ─── WndProc: 최소화 명령 차단 ─────────────────────────────
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // SC_MINIMIZE 명령 차단 (Alt+F4 외 최소화 요청 전부)
        if (msg == WM_SYSCOMMAND)
        {
            int cmd = wParam.ToInt32() & 0xFFF0;
            if (cmd == SC_MINIMIZE)
            {
                handled = true;
                return IntPtr.Zero;
            }
        }

        // WM_WINDOWPOSCHANGING: 외부(다른 앱 흔들기 등)가 이 창을
        // 숨기려 할 때 SWP_HIDEWINDOW 플래그를 제거해서 최소화 방지
        if (msg == WM_WINDOWPOSCHANGING)
        {
            var wp = Marshal.PtrToStructure<WINDOWPOS>(lParam);
            if ((wp.flags & SWP_HIDEWINDOW) != 0)
            {
                wp.flags &= ~SWP_HIDEWINDOW;
                Marshal.StructureToPtr(wp, lParam, false);
            }
        }

        return IntPtr.Zero;
    }

    // ─── 드래그 이동 ────────────────────────────────────────────
    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ClickCount == 1) DragMove();
    }

    // ─── 방어 루프 ──────────────────────────────────────────────
    private void MaintainDefense()
    {
        if (_myHandle == IntPtr.Zero) return;

        // 혹시 최소화됐으면 즉시 복원 (이중 방어)
        if (IsIconic(_myHandle))
            ShowWindow(_myHandle, SW_RESTORE);

        // 최상단 유지
        SetWindowPos(_myHandle, HWND_TOPMOST, 0, 0, 0, 0,
                     SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

        // ClassM 창 최소화
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd)) return true;
            if (hWnd == _myHandle)        return true;
            if (hWnd == _shellWindow)     return true;
            if (hWnd == _targetAppHandle) return true;
            if (IsSystemWindow(hWnd))     return true;

            if (IsClassMWindow(hWnd) && !IsIconic(hWnd))
                ShowWindow(hWnd, SW_MINIMIZE);

            return true;
        }, IntPtr.Zero);

        // 가둔 앱 위치 강제
        if (_targetAppHandle != IntPtr.Zero && _targetProcess != null && !_targetProcess.HasExited)
        {
            int w = (int)AppContainer.ActualWidth;
            int h = (int)AppContainer.ActualHeight;
            if (w > 0 && h > 0)
                MoveWindow(_targetAppHandle, 0, 0, w, h, false);
        }
    }

    private bool IsSystemWindow(IntPtr hWnd)
    {
        int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
        if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;

        GetWindowThreadProcessId(hWnd, out uint pid);
        if (pid == 0) return true;
        try
        {
            string name = Process.GetProcessById((int)pid).ProcessName.ToLower();
            if (name is "explorer" or "shellexperiencehost" or "searchhost"
                     or "startmenuexperiencehost" or "textinputhost"
                     or "applicationframehost")
                return true;
        }
        catch { return true; }

        return false;
    }

    private static bool IsClassMWindow(IntPtr hWnd)
    {
        var sb = new StringBuilder(256);
        GetWindowText(hWnd, sb, 256);
        string title = sb.ToString().ToLower();

        GetWindowThreadProcessId(hWnd, out uint pid);
        string procName = "";
        try { procName = Process.GetProcessById((int)pid).ProcessName.ToLower(); }
        catch { }

        foreach (var name in ClassMProcessNames)
            if (title.Contains(name) || procName.Contains(name))
                return true;

        return false;
    }

    // ─── 앱 실행 및 가두기 ───────────────────────────────────────
    private void BtnOpen_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog { Filter = "실행 파일|*.exe" };

        // ── 버그 1 수정: 다이얼로그 열리는 동안 타이머 중지 +
        //    Owner를 this로 지정해서 TOPMOST 창 뒤에 숨는 현상 방지 ──
        _guardTimer.Stop();
        bool? result = ofd.ShowDialog(this);
        _guardTimer.Start();

        if (result != true) return;

        ReleaseTarget();

        var psi = new ProcessStartInfo(ofd.FileName) { UseShellExecute = true };
        var p   = Process.Start(psi);
        if (p == null) { MessageBox.Show("프로세스 실행 실패"); return; }

        _targetProcess = p;
        TxtStatus.Text = $"연결 중... ({System.IO.Path.GetFileName(ofd.FileName)})";
        TxtHint.Visibility = Visibility.Collapsed;
        BtnOpen.IsEnabled = false;

        System.Threading.Tasks.Task.Run(() =>
        {
            IntPtr handle = IntPtr.Zero;
            for (int i = 0; i < 100; i++)
            {
                System.Threading.Thread.Sleep(50);
                p.Refresh();
                if (p.MainWindowHandle != IntPtr.Zero) { handle = p.MainWindowHandle; break; }
            }

            Dispatcher.Invoke(() =>
            {
                BtnOpen.IsEnabled = true;

                if (handle == IntPtr.Zero)
                {
                    TxtStatus.Text = "핸들 획득 실패";
                    TxtHint.Visibility = Visibility.Visible;
                    return;
                }

                _targetAppHandle = handle;
                IntPtr setResult = SetParent(_targetAppHandle, _myHandle);

                if (setResult != IntPtr.Zero)
                {
                    var containerPos = AppContainer.PointToScreen(new Point(0, 0));
                    var myPos        = this.PointToScreen(new Point(0, 0));
                    int relX = (int)(containerPos.X - myPos.X);
                    int relY = (int)(containerPos.Y - myPos.Y);
                    int w    = (int)AppContainer.ActualWidth;
                    int h    = (int)AppContainer.ActualHeight;
                    MoveWindow(_targetAppHandle, relX, relY, w, h, true);
                    TxtStatus.Text = "✔ 가두기 성공";
                }
                else
                {
                    ShowWindow(_targetAppHandle, SW_MAXIMIZE);
                    SetWindowPos(_targetAppHandle, HWND_TOPMOST, 0, 0, 0, 0,
                                 SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                    TxtStatus.Text = "⚠ 독립 창 모드 (최상단 고정)";
                }
            });
        });
    }

    // ─── 앱 해제 ────────────────────────────────────────────────
    private void BtnRelease_Click(object sender, RoutedEventArgs e)
    {
        ReleaseTarget();
        TxtStatus.Text = "해제됨";
        TxtHint.Visibility = Visibility.Visible;
    }

    private void ReleaseTarget()
    {
        if (_targetAppHandle != IntPtr.Zero)
        {
            SetParent(_targetAppHandle, IntPtr.Zero);
            ShowWindow(_targetAppHandle, SW_SHOWNORMAL);
        }
        _targetAppHandle = IntPtr.Zero;
        _targetProcess   = null;
    }

    // ─── 강제 종료 ──────────────────────────────────────────────
    private void BtnExit_Click(object sender, RoutedEventArgs e)
    {
        _canClose = true;
        try { _targetProcess?.Kill(); } catch { }
        _guardTimer.Stop();
        _hwndSource?.RemoveHook(WndProc);
        Application.Current.Shutdown();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_canClose)
        {
            e.Cancel = true;
            MessageBox.Show("'강제 종료' 버튼을 사용하세요!", "종료 불가",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        base.OnClosing(e);
    }
}
