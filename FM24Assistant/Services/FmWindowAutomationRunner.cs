using System.Diagnostics;
using System.Runtime.InteropServices;
using FM24Assistant.Models;

namespace FM24Assistant.Services;

/// <summary>
/// Phase 3 FM24 UI Automation Runner (1920x1080 fixed window coordinates).
/// Pins Football Manager 2024 to (0, 0, 1920, 1080) and automates:
/// Load Save -> Apply .fmf Tactic -> Instant Result -> Ctrl+P Export.
/// Never touches game memory (read/write); uses standard Windows UI input only.
/// </summary>
public sealed class FmWindowAutomationRunner
{
    private const uint SwpShowWindow = 0x0040;
    private const uint MouseEventLeftDown = 0x0002;
    private const uint MouseEventLeftUp = 0x0004;
    private const byte VkControl = 0x11;
    private const byte VkP = 0x50;
    private const byte VkReturn = 0x0D;
    private const uint KeyEventKeyUp = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    public AutomationCoordinateProfile Coordinates { get; } = new();

    public IntPtr FindFmWindowHandle()
    {
        var fmProc = Process.GetProcessesByName("fm")
            .FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero);
        return fmProc?.MainWindowHandle ?? IntPtr.Zero;
    }

    public bool IsFm24Running() => FindFmWindowHandle() != IntPtr.Zero;

    public bool TryPinFmWindowTo1920x1080(out string status)
    {
        var hwnd = FindFmWindowHandle();
        if (hwnd == IntPtr.Zero)
        {
            status = "실행 중인 Football Manager 2024 (fm.exe) 창을 찾지 못했습니다.";
            return false;
        }

        SetForegroundWindow(hwnd);
        bool ok = SetWindowPos(hwnd, IntPtr.Zero, 0, 0, Coordinates.WindowWidth, Coordinates.WindowHeight, SwpShowWindow);
        status = ok
            ? $"FM24 창을 {Coordinates.WindowWidth}x{Coordinates.WindowHeight} (0,0)에 고정했습니다."
            : "FM24 창 크기 고정에 실패했습니다. (창 모드 설정을 확인하세요)";
        return ok;
    }

    /// <summary>
    /// Executes one automated match cycle in FM24 and waits for the Ctrl+P HTML file to appear.
    /// </summary>
    public async Task<SimulationTrialSample> RunLiveUiTrialAsync(
        SimulationCandidate candidate,
        HtmlFolderWatcherService watcher,
        FmHtmlParser parser,
        CancellationToken ct)
    {
        if (!TryPinFmWindowTo1920x1080(out var msg))
            throw new InvalidOperationException(msg);

        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnDetected(object? _, string path) => tcs.TrySetResult(path);

        watcher.HtmlFileDetected += OnDetected;
        try
        {
            // 1. Load pre-match save
            await ClickAtAsync(Coordinates.LoadSaveButton, ct);
            // 2. Open Tactics & load .fmf file
            await ClickAtAsync(Coordinates.TacticsMenu, ct);
            await ClickAtAsync(Coordinates.LoadTacticButton, ct);
            // 3. Trigger Instant Result
            await ClickAtAsync(Coordinates.InstantResultButton, ct);
            // 4. Wait for match completion & trigger Ctrl+P -> Enter
            await Task.Delay(Coordinates.ActionDelayMs * 4, ct);
            SendCtrlP();
            await Task.Delay(600, ct);
            PressEnter();

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(45));
            using var reg = timeoutCts.Token.Register(() => tcs.TrySetCanceled());

            var htmlPath = await tcs.Task;
            var parsed = parser.ParseFile(htmlPath);

            var topMy = parsed.PlayerStats
                .Where(p => p.IsMyTeam == 1 && p.MinutesPlayed >= 60)
                .OrderByDescending(p => p.Rating)
                .FirstOrDefault();

            return new SimulationTrialSample
            {
                MyGoals = parsed.MyGoals,
                OppGoals = parsed.OppGoals,
                MyXG = parsed.MyXG,
                OppXG = parsed.OppXG,
                TargetPlayerRating = topMy?.Rating ?? 6.8,
                TargetPlayerMinutes = topMy?.MinutesPlayed ?? 90
            };
        }
        finally
        {
            watcher.HtmlFileDetected -= OnDetected;
        }
    }

    private async Task ClickAtAsync((int X, int Y) pos, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SetCursorPos(pos.X, pos.Y);
        mouse_event(MouseEventLeftDown, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(60, ct);
        mouse_event(MouseEventLeftUp, 0, 0, 0, UIntPtr.Zero);
        await Task.Delay(Coordinates.ActionDelayMs, ct);
    }

    private static void SendCtrlP()
    {
        keybd_event(VkControl, 0, 0, UIntPtr.Zero);
        keybd_event(VkP, 0, 0, UIntPtr.Zero);
        keybd_event(VkP, 0, KeyEventKeyUp, UIntPtr.Zero);
        keybd_event(VkControl, 0, KeyEventKeyUp, UIntPtr.Zero);
    }

    private static void PressEnter()
    {
        keybd_event(VkReturn, 0, 0, UIntPtr.Zero);
        keybd_event(VkReturn, 0, KeyEventKeyUp, UIntPtr.Zero);
    }
}
