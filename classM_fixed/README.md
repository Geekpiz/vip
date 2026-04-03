# classM 뚫기 — GK Escape Container

ClassM 감시 앱을 우회하기 위한 WPF 컨테이너 앱.

---

## 버그 수정 내역 (v1.1)

### 🐛 Bug 1: OpenFileDialog(파일 선택창)가 최소화/숨김 되는 문제

**원인**  
`OpenFileDialog.ShowDialog()`를 `Owner` 없이 호출하면 WPF `Topmost=True` 창 뒤로 숨거나 최소화됨.  
또한 150ms 타이머가 돌면서 TOPMOST를 계속 재설정하기 때문에 다이얼로그가 눌려버림.

**수정**  
```csharp
// ❌ 이전
ofd.ShowDialog();

// ✅ 수정 후
_guardTimer.Stop();           // 다이얼로그 열리는 동안 타이머 중지
bool? result = ofd.ShowDialog(this);  // Owner = this 지정
_guardTimer.Start();
```

---

### 🐛 Bug 2: 다른 앱을 흔들면(Aero Shake) 이 앱도 최소화되는 문제

**원인**  
Windows의 Aero Shake / 외부 `WM_WINDOWPOSCHANGING` 메시지가 이 창에 `SWP_HIDEWINDOW` 플래그를 보내 최소화시킴.  
WPF `Topmost=True`는 Z-order만 제어하며, 이 메시지를 막지 못함.

**수정 — 3중 방어**

1. **WndProc 훅** 등록: `WM_SYSCOMMAND(SC_MINIMIZE)` 및 `WM_WINDOWPOSCHANGING(SWP_HIDEWINDOW)` 차단
2. **Win32 WS_MINIMIZEBOX 스타일 제거**: 최소화 버튼 자체를 Win32 레벨에서 제거
3. **MaintainDefense 루프**: 혹시 최소화됐으면 150ms마다 `SW_RESTORE`로 즉시 복원

```csharp
// Window_Loaded
_hwndSource = HwndSource.FromHwnd(_myHandle);
_hwndSource?.AddHook(WndProc);
int style = GetWindowLong(_myHandle, GWL_STYLE);
SetWindowLong(_myHandle, GWL_STYLE, style & ~WS_MINIMIZEBOX);

// WndProc
if (msg == WM_SYSCOMMAND && (wParam.ToInt32() & 0xFFF0) == SC_MINIMIZE)
{ handled = true; return IntPtr.Zero; }

if (msg == WM_WINDOWPOSCHANGING)
{
    var wp = Marshal.PtrToStructure<WINDOWPOS>(lParam);
    if ((wp.flags & SWP_HIDEWINDOW) != 0)
    { wp.flags &= ~SWP_HIDEWINDOW; Marshal.StructureToPtr(wp, lParam, false); }
}
```

---

## 사용법

1. 빌드: `dotnet build` 또는 Visual Studio에서 빌드
2. 실행 후 **앱 실행 및 가두기** 버튼 클릭
3. `.exe` 파일 선택 → 가두기 성공 시 내부에 임베딩
4. 종료는 반드시 **강제 종료** 버튼 사용

## 요구사항

- .NET 8 / WPF
- Windows 10+

