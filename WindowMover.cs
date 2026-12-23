using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MonitorSnap;

public readonly record struct RectInt(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    internal static RectInt FromNative(NativeMethods.RECT rect) =>
        new(rect.Left, rect.Top, rect.Right, rect.Bottom);
}

public enum MoveOutcome
{
    Moved,
    SingleMonitor,
    NoTargetWindow,
    IgnoredFullscreenOrExcluded,
    AccessDeniedAdmin,
    Failed
}

public enum SnapSide
{
    Left,
    Right
}

public sealed record MonitorStageItem(
    WindowMover.MonitorDisplayInfo Monitor,
    double X,
    double Y,
    double Width,
    double Height);

public static class WindowMover
{
    private const int BorderlessTolerancePx = 2;

    private static readonly HashSet<string> ShellWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow",
        "TaskListThumbnailWnd",
        "Windows.UI.Core.CoreWindow"
    };

    public sealed record MonitorDisplayInfo(
        int Index,
        int Width,
        int Height,
        int ScalePercent,
        bool IsPrimary,
        RectInt MonitorBounds,
        RectInt WorkArea);

    private sealed record MonitorSnapshot(
        IntPtr Handle,
        RectInt MonitorBounds,
        RectInt WorkArea,
        uint DpiX,
        uint DpiY,
        bool IsPrimary);

    public static IReadOnlyList<MonitorDisplayInfo> GetConnectedMonitors()
    {
        List<MonitorSnapshot> snapshots = GetSortedMonitors();
        var result = new List<MonitorDisplayInfo>(snapshots.Count);

        for (int i = 0; i < snapshots.Count; i++)
        {
            MonitorSnapshot m = snapshots[i];
            int scalePercent = (int)Math.Round(m.DpiX * 100.0 / 96.0);
            result.Add(new MonitorDisplayInfo(
                Index: i + 1,
                Width: m.MonitorBounds.Width,
                Height: m.MonitorBounds.Height,
                ScalePercent: scalePercent,
                IsPrimary: m.IsPrimary,
                MonitorBounds: m.MonitorBounds,
                WorkArea: m.WorkArea));
        }

        return result;
    }

    public static IReadOnlyList<string> GetRunningAppNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pidCache = new Dictionary<uint, string>();
        uint currentPid = (uint)Environment.ProcessId;

        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (!NativeMethods.IsWindowVisible(hwnd) || IsCloaked(hwnd))
            {
                return true;
            }

            if (!IsMovableWindow(hwnd, allowMinimized: false))
            {
                return true;
            }

            string name = ResolveWindowProcessName(hwnd, pidCache, out uint resolvedPid);
            if (!string.IsNullOrWhiteSpace(name) && resolvedPid != currentPid)
            {
                names.Add(name);
            }

            return true;
        }, IntPtr.Zero);

        var sorted = names.ToList();
        sorted.Sort(StringComparer.OrdinalIgnoreCase);
        return sorted;
    }

    public static MoveOutcome MoveForegroundWindow(
        int direction = 1,
        bool followMouse = false,
        bool ignoreFullscreen = false,
        IReadOnlyCollection<string>? excludedProcesses = null)
    {
        IntPtr hwnd = GetNormalizedForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return MoveOutcome.NoTargetWindow;
        }

        if (ShouldIgnoreWindow(hwnd, ignoreFullscreen, excludedProcesses))
        {
            return MoveOutcome.IgnoredFullscreenOrExcluded;
        }

        return MoveWindowToAdjacentMonitor(hwnd, direction, allowSelfProcess: true, followMouse: followMouse, preserveFocus: true);
    }

    public static MoveOutcome MoveWindowHandle(
        IntPtr hwnd,
        int direction = 1,
        bool allowSelfProcess = false,
        bool followMouse = false)
    {
        if (hwnd == IntPtr.Zero)
        {
            return MoveOutcome.NoTargetWindow;
        }

        IntPtr root = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT);
        if (root != IntPtr.Zero)
        {
            hwnd = root;
        }

        return MoveWindowToAdjacentMonitor(hwnd, direction, allowSelfProcess, followMouse, preserveFocus: true);
    }

    public static MoveOutcome MoveProcessWindow(
        string processName,
        bool summonToActiveMonitor = true,
        bool followMouse = false)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return MoveOutcome.NoTargetWindow;
        }

        List<MonitorSnapshot> monitors = GetSortedMonitors();
        if (monitors.Count < 2)
        {
            return MoveOutcome.SingleMonitor;
        }

        string normalized = Path.GetFileNameWithoutExtension(processName.Trim());
        var pidCache = new Dictionary<uint, string>();
        uint currentPid = (uint)Environment.ProcessId;
        var matches = new List<IntPtr>();

        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (!NativeMethods.IsWindowVisible(hwnd) || IsCloaked(hwnd))
            {
                return true;
            }

            if (!IsMovableWindow(hwnd, allowMinimized: summonToActiveMonitor))
            {
                return true;
            }

            string name = ResolveWindowProcessName(hwnd, pidCache, out uint resolvedPid);
            if (resolvedPid != currentPid && string.Equals(name, normalized, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(hwnd);
            }

            return true;
        }, IntPtr.Zero);

        if (matches.Count == 0)
        {
            return MoveOutcome.NoTargetWindow;
        }

        IntPtr targetHwnd = matches[0];
        if (summonToActiveMonitor)
        {
            IntPtr activeMonitorHandle = GetCursorMonitorHandle();
            bool isMinimized = NativeMethods.IsIconic(targetHwnd);
            IntPtr windowMonitorHandle = NativeMethods.MonitorFromWindow(targetHwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);

            if (isMinimized)
            {
                NativeMethods.ShowWindow(targetHwnd, NativeMethods.SW_RESTORE);
                windowMonitorHandle = NativeMethods.MonitorFromWindow(targetHwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            }

            if (windowMonitorHandle != activeMonitorHandle && activeMonitorHandle != IntPtr.Zero)
            {
                int srcIdx = monitors.FindIndex(m => m.Handle == windowMonitorHandle);
                int dstIdx = monitors.FindIndex(m => m.Handle == activeMonitorHandle);
                if (srcIdx >= 0 && dstIdx >= 0)
                {
                    MoveOutcome summoned = MoveWindowBetweenMonitors(
                        targetHwnd,
                        monitors[srcIdx],
                        monitors[dstIdx],
                        followMouse,
                        preserveFocus: false);
                    if (summoned == MoveOutcome.Moved)
                    {
                        NativeMethods.SetForegroundWindow(targetHwnd);
                    }

                    return summoned;
                }
            }

            MoveOutcome pushed = MoveWindowToAdjacentMonitor(targetHwnd, direction: 1, allowSelfProcess: false, followMouse, preserveFocus: false);
            if (pushed == MoveOutcome.Moved)
            {
                NativeMethods.SetForegroundWindow(targetHwnd);
            }

            return pushed;
        }

        return MoveWindowToAdjacentMonitor(targetHwnd, direction: 1, allowSelfProcess: false, followMouse, preserveFocus: true);
    }

    public static MoveOutcome SwapTopWindowsAcrossMonitors(
        bool followMouse = false,
        bool ignoreFullscreen = false,
        IReadOnlyCollection<string>? excludedProcesses = null)
    {
        List<MonitorSnapshot> monitors = GetSortedMonitors();
        if (monitors.Count < 2)
        {
            return MoveOutcome.SingleMonitor;
        }

        IntPtr currentMonHandle = GetCursorMonitorHandle();
        int currentIndex = monitors.FindIndex(m => m.Handle == currentMonHandle);
        if (currentIndex < 0)
        {
            currentIndex = 0;
        }

        int otherIndex = GetNextMonitorIndex(currentIndex, monitors.Count, 1);
        MonitorSnapshot monA = monitors[currentIndex];
        MonitorSnapshot monB = monitors[otherIndex];

        IntPtr winA = FindTopWindowOnMonitor(monA.Handle);
        IntPtr winB = FindTopWindowOnMonitor(monB.Handle);

        if (winA == IntPtr.Zero && winB == IntPtr.Zero)
        {
            return MoveOutcome.NoTargetWindow;
        }

        if ((winA != IntPtr.Zero && ShouldIgnoreWindow(winA, ignoreFullscreen, excludedProcesses)) ||
            (winB != IntPtr.Zero && ShouldIgnoreWindow(winB, ignoreFullscreen, excludedProcesses)))
        {
            return MoveOutcome.IgnoredFullscreenOrExcluded;
        }

        MoveOutcome resultA = winA != IntPtr.Zero
            ? MoveWindowBetweenMonitors(winA, monA, monB, followMouse: false, preserveFocus: true)
            : MoveOutcome.NoTargetWindow;

        MoveOutcome resultB = winB != IntPtr.Zero
            ? MoveWindowBetweenMonitors(winB, monB, monA, followMouse: false, preserveFocus: true)
            : MoveOutcome.NoTargetWindow;

        if (resultA == MoveOutcome.AccessDeniedAdmin || resultB == MoveOutcome.AccessDeniedAdmin)
        {
            return MoveOutcome.AccessDeniedAdmin;
        }

        if (followMouse && resultB == MoveOutcome.Moved && NativeMethods.GetWindowRect(winB, out NativeMethods.RECT rectB))
        {
            NativeMethods.SetCursorPos((rectB.Left + rectB.Right) / 2, (rectB.Top + rectB.Bottom) / 2);
        }

        return (resultA == MoveOutcome.Moved || resultB == MoveOutcome.Moved)
            ? MoveOutcome.Moved
            : MoveOutcome.Failed;
    }

    public static MoveOutcome JumpCursorToNextMonitor()
    {
        List<MonitorSnapshot> monitors = GetSortedMonitors();
        if (monitors.Count < 2)
        {
            return MoveOutcome.SingleMonitor;
        }

        IntPtr currentMonHandle = GetCursorMonitorHandle();
        int currentIndex = monitors.FindIndex(m => m.Handle == currentMonHandle);
        if (currentIndex < 0)
        {
            currentIndex = 0;
        }

        int nextIndex = GetNextMonitorIndex(currentIndex, monitors.Count, 1);
        MonitorSnapshot target = monitors[nextIndex];

        int cx = target.WorkArea.Left + target.WorkArea.Width / 2;
        int cy = target.WorkArea.Top + target.WorkArea.Height / 2;
        NativeMethods.SetCursorPos(cx, cy);

        IntPtr topWindow = FindTopWindowOnMonitor(target.Handle);
        if (topWindow != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(topWindow);
        }

        return MoveOutcome.Moved;
    }

    public static MoveOutcome SnapForegroundHalf(
        SnapSide side,
        bool ignoreFullscreen = false,
        IReadOnlyCollection<string>? excludedProcesses = null)
    {
        IntPtr hwnd = GetNormalizedForegroundWindow();
        if (hwnd == IntPtr.Zero || !IsMovableWindow(hwnd, allowMinimized: false))
        {
            return MoveOutcome.NoTargetWindow;
        }

        if (ShouldIgnoreWindow(hwnd, ignoreFullscreen, excludedProcesses))
        {
            return MoveOutcome.IgnoredFullscreenOrExcluded;
        }

        IntPtr monHandle = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monHandle, ref info))
        {
            return MoveOutcome.Failed;
        }

        RectInt workArea = RectInt.FromNative(info.rcWork);
        bool isHung = NativeMethods.IsHungAppWindow(hwnd);
        MoveOutcome outcome = MoveOutcome.Failed;

        WithDwmTransitionsDisabled(hwnd, () =>
        {
            if (NativeMethods.IsZoomed(hwnd))
            {
                if (isHung)
                {
                    NativeMethods.ShowWindowAsync(hwnd, NativeMethods.SW_RESTORE);
                }
                else
                {
                    NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
                }
            }

            if (!NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT rawRect))
            {
                return;
            }

            RectInt windowRect = RectInt.FromNative(rawRect);
            RectInt visibleRect = TryGetExtendedFrameBounds(hwnd, out RectInt dwmRect) ? dwmRect : windowRect;
            RectInt target = CalculateHalfSnapRect(windowRect, visibleRect, workArea, side);

            uint flags = NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE;
            if (isHung) flags |= NativeMethods.SWP_ASYNCWINDOWPOS;

            if (!NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, target.Left, target.Top, target.Width, target.Height, flags))
            {
                outcome = Marshal.GetLastWin32Error() == NativeMethods.ERROR_ACCESS_DENIED
                    ? MoveOutcome.AccessDeniedAdmin
                    : MoveOutcome.Failed;
                return;
            }

            outcome = MoveOutcome.Moved;
        });

        return outcome;
    }

    public static MoveOutcome ToggleForegroundMaximize(
        bool ignoreFullscreen = false,
        IReadOnlyCollection<string>? excludedProcesses = null)
    {
        IntPtr hwnd = GetNormalizedForegroundWindow();
        if (hwnd == IntPtr.Zero || !IsMovableWindow(hwnd, allowMinimized: false))
        {
            return MoveOutcome.NoTargetWindow;
        }

        if (ShouldIgnoreWindow(hwnd, ignoreFullscreen, excludedProcesses))
        {
            return MoveOutcome.IgnoredFullscreenOrExcluded;
        }

        bool isZoomed = NativeMethods.IsZoomed(hwnd);
        int cmd = isZoomed ? NativeMethods.SW_RESTORE : NativeMethods.SW_MAXIMIZE;

        if (NativeMethods.IsHungAppWindow(hwnd))
        {
            NativeMethods.ShowWindowAsync(hwnd, cmd);
            return MoveOutcome.Moved;
        }

        bool ok = false;
        WithDwmTransitionsDisabled(hwnd, () => ok = NativeMethods.ShowWindow(hwnd, cmd));
        return ok ? MoveOutcome.Moved : MoveOutcome.Failed;
    }

    private static MoveOutcome MoveWindowToAdjacentMonitor(
        IntPtr hwnd,
        int direction,
        bool allowSelfProcess,
        bool followMouse,
        bool preserveFocus)
    {
        if (!IsMovableWindow(hwnd, allowMinimized: false))
        {
            return MoveOutcome.NoTargetWindow;
        }

        if (!allowSelfProcess)
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == (uint)Environment.ProcessId)
            {
                return MoveOutcome.NoTargetWindow;
            }
        }

        List<MonitorSnapshot> monitors = GetSortedMonitors();
        if (monitors.Count < 2)
        {
            return MoveOutcome.SingleMonitor;
        }

        IntPtr currentMonitorHandle = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        int currentIndex = monitors.FindIndex(m => m.Handle == currentMonitorHandle);
        if (currentIndex < 0)
        {
            return MoveOutcome.Failed;
        }

        int targetIndex = GetNextMonitorIndex(currentIndex, monitors.Count, direction);
        if (targetIndex == currentIndex)
        {
            return MoveOutcome.SingleMonitor;
        }

        return MoveWindowBetweenMonitors(hwnd, monitors[currentIndex], monitors[targetIndex], followMouse, preserveFocus);
    }

    private static MoveOutcome MoveWindowBetweenMonitors(
        IntPtr hwnd,
        MonitorSnapshot source,
        MonitorSnapshot target,
        bool followMouse,
        bool preserveFocus)
    {
        bool sameDpi = source.DpiX == target.DpiX;
        bool isMaximized = NativeMethods.IsZoomed(hwnd);
        bool isHung = NativeMethods.IsHungAppWindow(hwnd);
        uint baseFlags = NativeMethods.SWP_NOZORDER | (preserveFocus ? NativeMethods.SWP_NOACTIVATE : 0);
        if (isHung) baseFlags |= NativeMethods.SWP_ASYNCWINDOWPOS;

        bool hadCursor = NativeMethods.GetCursorPos(out NativeMethods.POINT cursorBefore);
        RectInt sourceRawBefore = default;
        bool hadSourceRect = NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT srBefore);
        if (hadSourceRect)
        {
            sourceRawBefore = RectInt.FromNative(srBefore);
        }

        MoveOutcome outcome = MoveOutcome.Failed;

        WithDwmTransitionsDisabled(hwnd, () =>
        {
            if (isMaximized)
            {
                bool sameWorkSize =
                    source.WorkArea.Width == target.WorkArea.Width &&
                    source.WorkArea.Height == target.WorkArea.Height;

                // 1-frame instant fast path when both monitors share DPI and work-area dimensions:
                // moves in a single SWP_NOSIZE call and updates rcNormalPosition so future Restore
                // opens on the NEW monitor instead of teleporting back to the old one.
                if (sameDpi && sameWorkSize && hadSourceRect)
                {
                    RectInt dstMax = CalculateMaximizedTargetRect(sourceRawBefore, source.WorkArea, target.WorkArea);
                    if (!NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, dstMax.Left, dstMax.Top, 0, 0, baseFlags | NativeMethods.SWP_NOSIZE))
                    {
                        outcome = Marshal.GetLastWin32Error() == NativeMethods.ERROR_ACCESS_DENIED
                            ? MoveOutcome.AccessDeniedAdmin
                            : MoveOutcome.Failed;
                        return;
                    }

                    ShiftNormalPlacementToTarget(hwnd, source.WorkArea, target.WorkArea);
                    outcome = MoveOutcome.Moved;
                    return;
                }

                // Different resolution or mixed DPI: restore -> position into target rcWork -> re-maximize.
                // Prevents WM_GETMINMAXINFO from clamping a 1440p/vertical window to 1080p bounds.
                RectInt restoredHint = GetNormalWindowRect(hwnd, source.WorkArea);
                RectInt targetRestored = sameDpi
                    ? CalculateTargetRect(restoredHint, restoredHint, source.WorkArea, target.WorkArea, source.DpiX, target.DpiX)
                    : ClampRectInsideWorkArea(
                        ScaleRectCenterIntoWorkArea(restoredHint, source.WorkArea, target.WorkArea),
                        target.WorkArea);

                if (isHung)
                {
                    NativeMethods.ShowWindowAsync(hwnd, NativeMethods.SW_RESTORE);
                }
                else
                {
                    NativeMethods.ShowWindow(hwnd, preserveFocus ? NativeMethods.SW_SHOWNOACTIVATE : NativeMethods.SW_RESTORE);
                }

                if (!NativeMethods.SetWindowPos(
                        hwnd,
                        IntPtr.Zero,
                        targetRestored.Left,
                        targetRestored.Top,
                        targetRestored.Width,
                        targetRestored.Height,
                        baseFlags))
                {
                    outcome = Marshal.GetLastWin32Error() == NativeMethods.ERROR_ACCESS_DENIED
                        ? MoveOutcome.AccessDeniedAdmin
                        : MoveOutcome.Failed;
                    return;
                }

                if (isHung)
                {
                    NativeMethods.ShowWindowAsync(hwnd, NativeMethods.SW_MAXIMIZE);
                }
                else
                {
                    NativeMethods.ShowWindow(hwnd, NativeMethods.SW_MAXIMIZE);
                }

                outcome = MoveOutcome.Moved;
                return;
            }

            if (!hadSourceRect)
            {
                return;
            }

            RectInt visibleRect = TryGetExtendedFrameBounds(hwnd, out RectInt dwmRect)
                ? dwmRect
                : sourceRawBefore;

            bool isBorderlessFullscreen = IsBorderlessFullscreen(hwnd, visibleRect, source.MonitorBounds);
            RectInt sourceArea = isBorderlessFullscreen ? source.MonitorBounds : source.WorkArea;
            RectInt targetArea = isBorderlessFullscreen ? target.MonitorBounds : target.WorkArea;

            RectInt desiredRaw = isBorderlessFullscreen
                ? targetArea
                : CalculateTargetRect(sourceRawBefore, visibleRect, sourceArea, targetArea, source.DpiX, target.DpiX);

            if (sameDpi && desiredRaw.Width == sourceRawBefore.Width && desiredRaw.Height == sourceRawBefore.Height)
            {
                if (!NativeMethods.SetWindowPos(hwnd, IntPtr.Zero, desiredRaw.Left, desiredRaw.Top, 0, 0, baseFlags | NativeMethods.SWP_NOSIZE))
                {
                    outcome = Marshal.GetLastWin32Error() == NativeMethods.ERROR_ACCESS_DENIED
                        ? MoveOutcome.AccessDeniedAdmin
                        : MoveOutcome.Failed;
                    return;
                }

                outcome = MoveOutcome.Moved;
                return;
            }

            if (!NativeMethods.SetWindowPos(
                    hwnd,
                    IntPtr.Zero,
                    desiredRaw.Left,
                    desiredRaw.Top,
                    desiredRaw.Width,
                    desiredRaw.Height,
                    baseFlags))
            {
                outcome = Marshal.GetLastWin32Error() == NativeMethods.ERROR_ACCESS_DENIED
                    ? MoveOutcome.AccessDeniedAdmin
                    : MoveOutcome.Failed;
                return;
            }

            // Mixed-DPI safety clamp: do NOT crush a legitimately WM_DPICHANGED-rescaled window;
            // only nudge/clamp if its visible bounds overflowed past target rcWork.
            if (!sameDpi && !isHung && !isBorderlessFullscreen &&
                NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT afterNative))
            {
                RectInt afterRaw = RectInt.FromNative(afterNative);
                RectInt afterVisible = TryGetExtendedFrameBounds(hwnd, out RectInt afterDwm) ? afterDwm : afterRaw;
                RectInt clamped = ClampOverflowToWorkArea(afterRaw, afterVisible, target.WorkArea);
                if (clamped != afterRaw)
                {
                    NativeMethods.SetWindowPos(
                        hwnd,
                        IntPtr.Zero,
                        clamped.Left,
                        clamped.Top,
                        clamped.Width,
                        clamped.Height,
                        baseFlags);
                }
            }

            outcome = MoveOutcome.Moved;
        });

        if (outcome == MoveOutcome.Moved && followMouse && hadCursor &&
            NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT movedNative))
        {
            RectInt dstRaw = RectInt.FromNative(movedNative);
            MoveCursorWithWindow(cursorBefore, sourceRawBefore, dstRaw, hadSourceRect);
        }

        return outcome;
    }

    private static void MoveCursorWithWindow(
        NativeMethods.POINT cursorBefore,
        RectInt srcRect,
        RectInt dstRect,
        bool hadSourceRect)
    {
        if (hadSourceRect && srcRect.Width > 0 && srcRect.Height > 0 &&
            cursorBefore.X >= srcRect.Left && cursorBefore.X <= srcRect.Right &&
            cursorBefore.Y >= srcRect.Top && cursorBefore.Y <= srcRect.Bottom)
        {
            double rx = (double)(cursorBefore.X - srcRect.Left) / srcRect.Width;
            double ry = (double)(cursorBefore.Y - srcRect.Top) / srcRect.Height;
            int nx = dstRect.Left + (int)Math.Round(rx * dstRect.Width);
            int ny = dstRect.Top + (int)Math.Round(ry * dstRect.Height);
            NativeMethods.SetCursorPos(nx, ny);
        }
        else
        {
            NativeMethods.SetCursorPos(
                dstRect.Left + dstRect.Width / 2,
                dstRect.Top + dstRect.Height / 2);
        }
    }

    public static int GetNextMonitorIndex(int currentIndex, int monitorCount, int direction = 1)
    {
        if (monitorCount <= 1)
        {
            return 0;
        }

        int step = direction >= 0 ? 1 : -1;
        return ((currentIndex + step) % monitorCount + monitorCount) % monitorCount;
    }

    public static RectInt CalculateMaximizedTargetRect(
        RectInt rawWindowRect,
        RectInt sourceWorkArea,
        RectInt targetWorkArea)
    {
        int overhangLeft = Math.Clamp(sourceWorkArea.Left - rawWindowRect.Left, 0, 16);
        int overhangTop = Math.Clamp(sourceWorkArea.Top - rawWindowRect.Top, 0, 16);
        int overhangRight = Math.Clamp(rawWindowRect.Right - sourceWorkArea.Right, 0, 16);
        int overhangBottom = Math.Clamp(rawWindowRect.Bottom - sourceWorkArea.Bottom, 0, 16);

        return new RectInt(
            targetWorkArea.Left - overhangLeft,
            targetWorkArea.Top - overhangTop,
            targetWorkArea.Right + overhangRight,
            targetWorkArea.Bottom + overhangBottom);
    }

    public static RectInt CalculateTargetRect(
        RectInt windowRect,
        RectInt visibleRect,
        RectInt sourceWorkArea,
        RectInt targetWorkArea,
        uint sourceDpi = 96,
        uint targetDpi = 96)
    {
        int srcW = Math.Max(1, sourceWorkArea.Width);
        int srcH = Math.Max(1, sourceWorkArea.Height);
        int dstW = Math.Max(1, targetWorkArea.Width);
        int dstH = Math.Max(1, targetWorkArea.Height);

        double dpiRatio = sourceDpi > 0 && targetDpi > 0
            ? (double)targetDpi / sourceDpi
            : 1.0;

        int insetLeft = (int)Math.Round((visibleRect.Left - windowRect.Left) * dpiRatio);
        int insetTop = (int)Math.Round((visibleRect.Top - windowRect.Top) * dpiRatio);
        int insetRight = (int)Math.Round((windowRect.Right - visibleRect.Right) * dpiRatio);
        int insetBottom = (int)Math.Round((windowRect.Bottom - visibleRect.Bottom) * dpiRatio);

        double relX = (double)(visibleRect.Left - sourceWorkArea.Left) / srcW;
        double relY = (double)(visibleRect.Top - sourceWorkArea.Top) / srcH;
        double relW = (double)Math.Max(1, visibleRect.Width) / srcW;
        double relH = (double)Math.Max(1, visibleRect.Height) / srcH;

        int targetVisibleW = Math.Clamp((int)Math.Round(relW * dstW), 1, dstW);
        int targetVisibleH = Math.Clamp((int)Math.Round(relH * dstH), 1, dstH);

        int targetVisibleLeft = targetWorkArea.Left + (int)Math.Round(relX * dstW);
        int targetVisibleTop = targetWorkArea.Top + (int)Math.Round(relY * dstH);

        targetVisibleLeft = Math.Clamp(targetVisibleLeft, targetWorkArea.Left, targetWorkArea.Right - targetVisibleW);
        targetVisibleTop = Math.Clamp(targetVisibleTop, targetWorkArea.Top, targetWorkArea.Bottom - targetVisibleH);

        return new RectInt(
            targetVisibleLeft - insetLeft,
            targetVisibleTop - insetTop,
            targetVisibleLeft + targetVisibleW + insetRight,
            targetVisibleTop + targetVisibleH + insetBottom);
    }

    public static RectInt CalculateHalfSnapRect(
        RectInt windowRect,
        RectInt visibleRect,
        RectInt workArea,
        SnapSide side)
    {
        int insetLeft = visibleRect.Left - windowRect.Left;
        int insetTop = visibleRect.Top - windowRect.Top;
        int insetRight = windowRect.Right - visibleRect.Right;
        int insetBottom = windowRect.Bottom - visibleRect.Bottom;

        int halfWidth = workArea.Width / 2;
        int visibleLeft = side == SnapSide.Left ? workArea.Left : workArea.Left + halfWidth;
        int visibleRight = side == SnapSide.Left ? workArea.Left + halfWidth : workArea.Right;

        return new RectInt(
            visibleLeft - insetLeft,
            workArea.Top - insetTop,
            visibleRight + insetRight,
            workArea.Bottom + insetBottom);
    }

    public static RectInt CalculateRestoredRectOnTarget(
        RectInt normalRect,
        RectInt sourceWorkArea,
        RectInt targetWorkArea) =>
        CalculateTargetRect(normalRect, normalRect, sourceWorkArea, targetWorkArea);

    public static IReadOnlyList<MonitorStageItem> CalculateMonitorStageLayout(
        IReadOnlyList<MonitorDisplayInfo> monitors,
        double stageWidth,
        double stageHeight,
        double padding = 14)
    {
        if (monitors.Count == 0)
        {
            return [];
        }

        int minX = monitors.Min(m => m.MonitorBounds.Left);
        int minY = monitors.Min(m => m.MonitorBounds.Top);
        int maxX = monitors.Max(m => m.MonitorBounds.Right);
        int maxY = monitors.Max(m => m.MonitorBounds.Bottom);

        double totalW = Math.Max(1, maxX - minX);
        double totalH = Math.Max(1, maxY - minY);

        double availW = Math.Max(10, stageWidth - padding * 2);
        double availH = Math.Max(10, stageHeight - padding * 2);

        double scale = Math.Min(availW / totalW, availH / totalH);

        double contentW = totalW * scale;
        double contentH = totalH * scale;
        double offsetX = (stageWidth - contentW) / 2.0;
        double offsetY = (stageHeight - contentH) / 2.0;

        var items = new List<MonitorStageItem>(monitors.Count);
        foreach (MonitorDisplayInfo m in monitors)
        {
            double x = offsetX + (m.MonitorBounds.Left - minX) * scale;
            double y = offsetY + (m.MonitorBounds.Top - minY) * scale;
            double w = Math.Max(28, m.MonitorBounds.Width * scale);
            double h = Math.Max(28, m.MonitorBounds.Height * scale);
            items.Add(new MonitorStageItem(m, x, y, w, h));
        }

        return items;
    }

    private static RectInt ScaleRectCenterIntoWorkArea(RectInt rect, RectInt sourceWork, RectInt targetWork)
    {
        double relW = Math.Clamp((double)rect.Width / Math.Max(1, sourceWork.Width), 0.25, 0.9);
        double relH = Math.Clamp((double)rect.Height / Math.Max(1, sourceWork.Height), 0.25, 0.9);
        int w = Math.Max(300, (int)Math.Round(targetWork.Width * relW));
        int h = Math.Max(200, (int)Math.Round(targetWork.Height * relH));
        int left = targetWork.Left + (targetWork.Width - w) / 2;
        int top = targetWork.Top + (targetWork.Height - h) / 2;
        return new RectInt(left, top, left + w, top + h);
    }

    private static RectInt ClampRectInsideWorkArea(RectInt rect, RectInt workArea)
    {
        int w = Math.Clamp(rect.Width, 1, Math.Max(1, workArea.Width));
        int h = Math.Clamp(rect.Height, 1, Math.Max(1, workArea.Height));
        int left = Math.Clamp(rect.Left, workArea.Left, workArea.Right - w);
        int top = Math.Clamp(rect.Top, workArea.Top, workArea.Bottom - h);
        return new RectInt(left, top, left + w, top + h);
    }

    private static RectInt ClampOverflowToWorkArea(RectInt rawRect, RectInt visibleRect, RectInt workArea)
    {
        int insetLeft = visibleRect.Left - rawRect.Left;
        int insetTop = visibleRect.Top - rawRect.Top;
        int insetRight = rawRect.Right - visibleRect.Right;
        int insetBottom = rawRect.Bottom - visibleRect.Bottom;

        int vW = Math.Min(visibleRect.Width, workArea.Width);
        int vH = Math.Min(visibleRect.Height, workArea.Height);
        int vL = Math.Clamp(visibleRect.Left, workArea.Left, workArea.Right - vW);
        int vT = Math.Clamp(visibleRect.Top, workArea.Top, workArea.Bottom - vH);

        return new RectInt(vL - insetLeft, vT - insetTop, vL + vW + insetRight, vT + vH + insetBottom);
    }

    private static void ShiftNormalPlacementToTarget(IntPtr hwnd, RectInt sourceWork, RectInt targetWork)
    {
        var wp = new NativeMethods.WINDOWPLACEMENT { length = Marshal.SizeOf<NativeMethods.WINDOWPLACEMENT>() };
        if (!NativeMethods.GetWindowPlacement(hwnd, ref wp))
        {
            return;
        }

        RectInt normal = RectInt.FromNative(wp.rcNormalPosition);
        if (normal.Width <= 0 || normal.Height <= 0)
        {
            return;
        }

        int dx = targetWork.Left - sourceWork.Left;
        int dy = targetWork.Top - sourceWork.Top;
        wp.rcNormalPosition = new NativeMethods.RECT
        {
            Left = normal.Left + dx,
            Top = normal.Top + dy,
            Right = normal.Right + dx,
            Bottom = normal.Bottom + dy
        };
        wp.flags |= (int)NativeMethods.WPF_ASYNCWINDOWPLACEMENT;
        NativeMethods.SetWindowPlacement(hwnd, ref wp);
    }

    private static void WithDwmTransitionsDisabled(IntPtr hwnd, Action action)
    {
        int previousValue = 0;
        bool readOk = false;
        bool changed = false;

        try
        {
            readOk = NativeMethods.DwmGetWindowAttribute(
                hwnd,
                NativeMethods.DWMWA_TRANSITIONS_FORCEDISABLED,
                out previousValue,
                sizeof(int)) == 0;

            if (!readOk || previousValue == 0)
            {
                int disable = 1;
                changed = NativeMethods.DwmSetWindowAttribute(
                    hwnd,
                    NativeMethods.DWMWA_TRANSITIONS_FORCEDISABLED,
                    ref disable,
                    sizeof(int)) == 0;
            }
        }
        catch
        {
        }

        try
        {
            action();
        }
        finally
        {
            if (changed)
            {
                try
                {
                    int restore = 0;
                    NativeMethods.DwmSetWindowAttribute(
                        hwnd,
                        NativeMethods.DWMWA_TRANSITIONS_FORCEDISABLED,
                        ref restore,
                        sizeof(int));
                }
                catch
                {
                }
            }
        }
    }

    private static IntPtr GetNormalizedForegroundWindow()
    {
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return IntPtr.Zero;
        }

        IntPtr root = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOT);
        return root != IntPtr.Zero ? root : hwnd;
    }

    private static IntPtr GetCursorMonitorHandle()
    {
        if (NativeMethods.GetCursorPos(out NativeMethods.POINT pt))
        {
            return NativeMethods.MonitorFromPoint(pt, NativeMethods.MONITOR_DEFAULTTONEAREST);
        }

        return IntPtr.Zero;
    }

    private static IntPtr FindTopWindowOnMonitor(IntPtr monitorHandle)
    {
        IntPtr found = IntPtr.Zero;

        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (!NativeMethods.IsWindowVisible(hwnd) || IsCloaked(hwnd))
            {
                return true;
            }

            if (!IsMovableWindow(hwnd, allowMinimized: false))
            {
                return true;
            }

            if (NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST) == monitorHandle)
            {
                found = hwnd;
                return false;
            }

            return true;
        }, IntPtr.Zero);

        return found;
    }

    private static bool ShouldIgnoreWindow(
        IntPtr hwnd,
        bool ignoreFullscreen,
        IReadOnlyCollection<string>? excludedProcesses)
    {
        if (excludedProcesses is { Count: > 0 })
        {
            var cache = new Dictionary<uint, string>();
            string name = ResolveWindowProcessName(hwnd, cache, out _);
            if (!string.IsNullOrWhiteSpace(name) &&
                excludedProcesses.Any(p => string.Equals(p.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        if (!ignoreFullscreen)
        {
            return false;
        }

        try
        {
            if (NativeMethods.SHQueryUserNotificationState(out int state) == 0 &&
                state is NativeMethods.QUNS_RUNNING_D3D_FULL_SCREEN)
            {
                return true;
            }
        }
        catch
        {
        }

        IntPtr monHandle = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (NativeMethods.GetMonitorInfo(monHandle, ref info) &&
            NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT rawRect))
        {
            RectInt visible = TryGetExtendedFrameBounds(hwnd, out RectInt dwm) ? dwm : RectInt.FromNative(rawRect);
            if (IsBorderlessFullscreen(hwnd, visible, RectInt.FromNative(info.rcMonitor)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsBorderlessFullscreen(IntPtr hwnd, RectInt visibleRect, RectInt monitorBounds)
    {
        long style = NativeMethods.GetWindowLongPtrSafe(hwnd, NativeMethods.GWL_STYLE);
        bool hasCaptionOrThickFrame =
            (style & NativeMethods.WS_CAPTION) == NativeMethods.WS_CAPTION ||
            (style & NativeMethods.WS_THICKFRAME) != 0;

        if (hasCaptionOrThickFrame)
        {
            return false;
        }

        return Math.Abs(visibleRect.Left - monitorBounds.Left) <= BorderlessTolerancePx &&
               Math.Abs(visibleRect.Top - monitorBounds.Top) <= BorderlessTolerancePx &&
               Math.Abs(visibleRect.Right - monitorBounds.Right) <= BorderlessTolerancePx &&
               Math.Abs(visibleRect.Bottom - monitorBounds.Bottom) <= BorderlessTolerancePx;
    }

    private static RectInt GetNormalWindowRect(IntPtr hwnd, RectInt fallbackWorkArea)
    {
        var placement = new NativeMethods.WINDOWPLACEMENT
        {
            length = Marshal.SizeOf<NativeMethods.WINDOWPLACEMENT>()
        };

        if (NativeMethods.GetWindowPlacement(hwnd, ref placement))
        {
            RectInt rect = RectInt.FromNative(placement.rcNormalPosition);
            if (rect.Width > 0 && rect.Height > 0)
            {
                return rect;
            }
        }

        int w = Math.Max(300, (int)Math.Round(fallbackWorkArea.Width * 0.65));
        int h = Math.Max(200, (int)Math.Round(fallbackWorkArea.Height * 0.65));
        int left = fallbackWorkArea.Left + (fallbackWorkArea.Width - w) / 2;
        int top = fallbackWorkArea.Top + (fallbackWorkArea.Height - h) / 2;
        return new RectInt(left, top, left + w, top + h);
    }

    private static bool TryGetExtendedFrameBounds(IntPtr hwnd, out RectInt rect)
    {
        rect = default;
        int hr = NativeMethods.DwmGetWindowAttribute(
            hwnd,
            NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS,
            out NativeMethods.RECT dwmRect,
            Marshal.SizeOf<NativeMethods.RECT>());

        if (hr == 0 && dwmRect.Width > 0 && dwmRect.Height > 0)
        {
            rect = RectInt.FromNative(dwmRect);
            return true;
        }

        return false;
    }

    private static bool IsCloaked(IntPtr hwnd)
    {
        int hr = NativeMethods.DwmGetWindowAttribute(
            hwnd,
            NativeMethods.DWMWA_CLOAKED,
            out int cloaked,
            sizeof(int));

        return hr == 0 && cloaked != 0;
    }

    private static bool IsMovableWindow(IntPtr hwnd, bool allowMinimized)
    {
        if (hwnd == IntPtr.Zero)
        {
            return false;
        }

        bool isIconic = NativeMethods.IsIconic(hwnd);
        if (isIconic && !allowMinimized)
        {
            return false;
        }

        if (!isIconic && !NativeMethods.IsWindowVisible(hwnd))
        {
            return false;
        }

        long style = NativeMethods.GetWindowLongPtrSafe(hwnd, NativeMethods.GWL_STYLE);
        if ((style & NativeMethods.WS_CHILD) != 0)
        {
            return false;
        }

        long exStyle = NativeMethods.GetWindowLongPtrSafe(hwnd, NativeMethods.GWL_EXSTYLE);
        if ((exStyle & NativeMethods.WS_EX_TOOLWINDOW) != 0 && (exStyle & NativeMethods.WS_EX_APPWINDOW) == 0)
        {
            return false;
        }

        if ((exStyle & NativeMethods.WS_EX_NOACTIVATE) != 0 && (exStyle & NativeMethods.WS_EX_APPWINDOW) == 0)
        {
            return false;
        }

        IntPtr owner = NativeMethods.GetWindow(hwnd, NativeMethods.GW_OWNER);
        if (owner != IntPtr.Zero && (exStyle & NativeMethods.WS_EX_APPWINDOW) == 0)
        {
            return false;
        }

        string className = GetWindowClassName(hwnd);
        if (ShellWindowClasses.Contains(className))
        {
            return false;
        }

        if (!isIconic && NativeMethods.GetWindowRect(hwnd, out NativeMethods.RECT r))
        {
            if (r.Width <= 2 || r.Height <= 2)
            {
                return false;
            }
        }

        return true;
    }

    private static string ResolveWindowProcessName(
        IntPtr hwnd,
        Dictionary<uint, string> pidCache,
        out uint resolvedPid)
    {
        NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        resolvedPid = pid;
        if (pid == 0)
        {
            return string.Empty;
        }

        string name = GetProcessNameFast(pid, pidCache);
        if (string.Equals(name, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
        {
            uint childPid = 0;
            NativeMethods.EnumChildWindows(hwnd, (child, _) =>
            {
                NativeMethods.GetWindowThreadProcessId(child, out uint cpid);
                if (cpid != 0 && cpid != pid)
                {
                    childPid = cpid;
                    return false;
                }

                return true;
            }, IntPtr.Zero);

            if (childPid != 0)
            {
                string realName = GetProcessNameFast(childPid, pidCache);
                if (!string.IsNullOrWhiteSpace(realName))
                {
                    resolvedPid = childPid;
                    return realName;
                }
            }
        }

        return name;
    }

    private static string GetProcessNameFast(uint pid, Dictionary<uint, string> cache)
    {
        if (cache.TryGetValue(pid, out string? cached))
        {
            return cached;
        }

        string result = string.Empty;
        IntPtr hProcess = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProcess != IntPtr.Zero)
        {
            try
            {
                var buffer = new StringBuilder(512);
                uint size = (uint)buffer.Capacity;
                if (NativeMethods.QueryFullProcessImageNameW(hProcess, 0, buffer, ref size) && size > 0)
                {
                    result = Path.GetFileNameWithoutExtension(buffer.ToString(0, (int)size));
                }
            }
            finally
            {
                NativeMethods.CloseHandle(hProcess);
            }
        }

        cache[pid] = result;
        return result;
    }

    private static string GetWindowClassName(IntPtr hwnd)
    {
        var buffer = new StringBuilder(256);
        int length = NativeMethods.GetClassName(hwnd, buffer, buffer.Capacity);
        return length > 0 ? buffer.ToString() : string.Empty;
    }

    private static List<MonitorSnapshot> GetSortedMonitors()
    {
        var monitors = new List<MonitorSnapshot>();

        NativeMethods.EnumDisplayMonitors(
            IntPtr.Zero,
            IntPtr.Zero,
            (IntPtr hMonitor, IntPtr _, ref NativeMethods.RECT _, IntPtr _) =>
            {
                var info = new NativeMethods.MONITORINFO
                {
                    cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>()
                };

                if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
                {
                    (uint dpiX, uint dpiY) = NativeMethods.GetMonitorDpiSafe(hMonitor);
                    monitors.Add(new MonitorSnapshot(
                        hMonitor,
                        RectInt.FromNative(info.rcMonitor),
                        RectInt.FromNative(info.rcWork),
                        dpiX,
                        dpiY,
                        (info.dwFlags & NativeMethods.MONITORINFOF_PRIMARY) != 0));
                }

                return true;
            },
            IntPtr.Zero);

        monitors.Sort(static (a, b) =>
        {
            int cmp = a.MonitorBounds.Left.CompareTo(b.MonitorBounds.Left);
            return cmp != 0 ? cmp : a.MonitorBounds.Top.CompareTo(b.MonitorBounds.Top);
        });

        return monitors;
    }
}
