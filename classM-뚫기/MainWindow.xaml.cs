using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using System.Windows.Interop;

namespace classM_뚫기;

public partial class MainWindow : Window
{
    // --- Win32 API 선언 ---
    [DllImport("user32.dll")]
    private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    // 상수 정의
    static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    const uint SWP_NOSIZE = 0x0001;
    const uint SWP_NOMOVE = 0x0002;
    const int SW_MINIMIZE = 6;
    const int SW_MAXIMIZE = 3;

    private bool _canClose = false;
    private DispatcherTimer _guardTimer;
    private IntPtr _targetAppHandle = IntPtr.Zero;

    public MainWindow()
    {
        InitializeComponent();

        // 0.1초마다 실행되는 무적 방어 루프
        _guardTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _guardTimer.Tick += (s, e) => {
            MaintainDefense();
        };
        _guardTimer.Start();
    }

    private void MaintainDefense()
    {
        IntPtr myHandle = new WindowInteropHelper(this).Handle;

        // 1. 내 창을 항상 최상단으로 (ClassM보다 위)
        SetWindowPos(myHandle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);

        // 2. 나와 내가 실행한 앱을 제외한 모든 창 무한 최소화
        EnumWindows((hWnd, lParam) => {
            if (IsWindowVisible(hWnd) && hWnd != myHandle && hWnd != _targetAppHandle)
            {
                // 시스템 작업 표시줄 등은 무시하고 일반 창들만 최소화
                ShowWindow(hWnd, SW_MINIMIZE);
            }
            return true;
        }, IntPtr.Zero);
    }

    private void BtnOpen_Click(object sender, RoutedEventArgs e)
    {
        OpenFileDialog ofd = new OpenFileDialog { Filter = "실행 파일|*.exe" };
        if (ofd.ShowDialog() == true)
        {
            Process p = Process.Start(new ProcessStartInfo(ofd.FileName) { UseShellExecute = true });

            // 비동기로 앱 핸들 잡기 시도
            System.Threading.Tasks.Task.Run(() => {
                int retry = 0;
                while (p.MainWindowHandle == IntPtr.Zero && retry < 50) { 
                    System.Threading.Thread.Sleep(100); 
                    retry++; 
                }

                _targetAppHandle = p.MainWindowHandle;
                if (_targetAppHandle == IntPtr.Zero) return;

                Dispatcher.Invoke(() => {
                    IntPtr myHandle = new WindowInteropHelper(this).Handle;

                    // [전략] 창 인 창 시도
                    IntPtr result = SetParent(_targetAppHandle, myHandle);

                    if (result != IntPtr.Zero) {
                        // 성공: 내 창 안에서 최대화
                        MoveWindow(_targetAppHandle, 0, 50, (int)this.ActualWidth, (int)this.ActualHeight - 50, true);
                    } else {
                        // 실패: 독립 최상단 창으로 운영
                        ShowWindow(_targetAppHandle, SW_MAXIMIZE);
                        SetWindowPos(_targetAppHandle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
                    }
                });
            });
        }
    }

    [DllImport("user32.dll")]
    private static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);

    private void BtnExit_Click(object sender, RoutedEventArgs e)
    {
        _canClose = true;
        Application.Current.Shutdown();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_canClose) { e.Cancel = true; MessageBox.Show("종료 버튼을 사용하세요!"); }
        base.OnClosing(e);
    }
}