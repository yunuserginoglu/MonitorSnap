using MonitorSnap;
using Xunit;

namespace MonitorSnap.Tests;

public class WindowGeometryTests
{
    [Fact]
    public void CalculateTargetRect_MixedDpi_PreservesRelativePositionAndSize()
    {
        var srcWork = new RectInt(0, 0, 1920, 1040);
        var dstWork = new RectInt(1920, 0, 4480, 1390);
        var window = new RectInt(480, 260, 1440, 780);

        var result = WindowMover.CalculateTargetRect(window, window, srcWork, dstWork, 96, 120);

        Assert.Equal(1920 + 640, result.Left);
        Assert.Equal(348, result.Top);
        Assert.Equal(1280, result.Width);
        Assert.Equal(695, result.Height);
    }

    [Fact]
    public void CalculateTargetRect_ClampsInsideTargetWorkArea_NoTaskbarOverlap()
    {
        var srcWork = new RectInt(0, 0, 1920, 1040);
        var dstWork = new RectInt(1920, 0, 3200, 720);
        var window = new RectInt(1200, 600, 1920, 1040);

        var result = WindowMover.CalculateTargetRect(window, window, srcWork, dstWork);

        Assert.True(result.Left >= dstWork.Left);
        Assert.True(result.Top >= dstWork.Top);
        Assert.True(result.Right <= dstWork.Right);
        Assert.True(result.Bottom <= dstWork.Bottom);
    }

    [Fact]
    public void CalculateTargetRect_OversizedWindow_ClampsToTargetWorkArea()
    {
        var srcWork = new RectInt(0, 0, 1920, 1040);
        var dstWork = new RectInt(1920, 0, 3200, 720);
        var window = new RectInt(-100, -50, 2100, 1200);

        var result = WindowMover.CalculateTargetRect(window, window, srcWork, dstWork);

        Assert.Equal(dstWork.Width, result.Width);
        Assert.Equal(dstWork.Height, result.Height);
        Assert.Equal(dstWork.Left, result.Left);
        Assert.Equal(dstWork.Top, result.Top);
    }

    [Fact]
    public void CalculateTargetRect_CompensatesAndScalesDwmInvisibleBordersForMixedDpi()
    {
        var srcWork = new RectInt(0, 0, 1920, 1040);
        var dstWork = new RectInt(1920, 0, 3840, 1040);

        // 100% DPI (96) invisible border: 7px left/right/bottom -> at 200% DPI (192) should scale to 14px
        var visible = new RectInt(100, 100, 900, 600);
        var raw = new RectInt(93, 100, 907, 607);

        var result = WindowMover.CalculateTargetRect(raw, visible, srcWork, dstWork, sourceDpi: 96, targetDpi: 192);

        Assert.Equal(1920 + 100 - 14, result.Left);
        Assert.Equal(100, result.Top);
        Assert.Equal(1920 + 900 + 14, result.Right);
        Assert.Equal(600 + 14, result.Bottom);
    }

    [Fact]
    public void CalculateTargetRect_NegativeCoordinateLeftMonitor_MapsCleanly()
    {
        var leftWork = new RectInt(-1920, 0, 0, 1040);
        var primaryWork = new RectInt(0, 0, 1920, 1040);
        var window = new RectInt(192, 104, 1152, 624);

        var result = WindowMover.CalculateTargetRect(window, window, primaryWork, leftWork);

        Assert.Equal(-1920 + 192, result.Left);
        Assert.Equal(104, result.Top);
        Assert.Equal(960, result.Width);
        Assert.Equal(520, result.Height);
    }

    [Fact]
    public void CalculateHalfSnapRect_LeftAndRight_CompensateDwmBorders()
    {
        var work = new RectInt(0, 0, 1920, 1032);
        var visible = new RectInt(100, 100, 900, 600);
        var raw = new RectInt(93, 100, 907, 607);

        var left = WindowMover.CalculateHalfSnapRect(raw, visible, work, SnapSide.Left);
        var right = WindowMover.CalculateHalfSnapRect(raw, visible, work, SnapSide.Right);

        Assert.Equal(-7, left.Left);
        Assert.Equal(0, left.Top);
        Assert.Equal(967, left.Right);
        Assert.Equal(1039, left.Bottom);

        Assert.Equal(953, right.Left);
        Assert.Equal(0, right.Top);
        Assert.Equal(1927, right.Right);
        Assert.Equal(1039, right.Bottom);
    }

    [Fact]
    public void CalculateMonitorStageLayout_VerticalMonitor_PreservesPortraitAspectRatio()
    {
        var monitors = new[]
        {
            new WindowMover.MonitorDisplayInfo(1, 1920, 1080, 100, true, new RectInt(0, 0, 1920, 1080), new RectInt(0, 0, 1920, 1032)),
            new WindowMover.MonitorDisplayInfo(2, 1080, 1920, 100, false, new RectInt(1920, -400, 3000, 1520), new RectInt(1920, -400, 3000, 1472))
        };

        var layout = WindowMover.CalculateMonitorStageLayout(monitors, 680, 108, padding: 10);

        Assert.Equal(2, layout.Count);
        Assert.True(layout[0].Width > layout[0].Height); // landscape
        Assert.True(layout[1].Height > layout[1].Width); // portrait preserved
    }

    [Fact]
    public void CalculateMonitorStageLayout_StackedMonitors_PositionsVertically()
    {
        var monitors = new[]
        {
            new WindowMover.MonitorDisplayInfo(1, 1920, 1080, 100, false, new RectInt(0, -1080, 1920, 0), new RectInt(0, -1080, 1920, -48)),
            new WindowMover.MonitorDisplayInfo(2, 1920, 1080, 100, true, new RectInt(0, 0, 1920, 1080), new RectInt(0, 0, 1920, 1032))
        };

        var layout = WindowMover.CalculateMonitorStageLayout(monitors, 680, 108, padding: 10);

        Assert.Equal(2, layout.Count);
        Assert.True(layout[0].Y < layout[1].Y);
    }

    [Fact]
    public void CalculateMaximizedTargetRect_SameSizeDual1080p_PreservesOverhang()
    {
        var srcWork = new RectInt(0, 0, 1920, 1032);
        var dstWork = new RectInt(1920, 0, 3840, 1032);
        var rawMax = new RectInt(-8, -8, 1928, 1040);

        var result = WindowMover.CalculateMaximizedTargetRect(rawMax, srcWork, dstWork);

        Assert.Equal(1912, result.Left);
        Assert.Equal(-8, result.Top);
        Assert.Equal(3848, result.Right);
        Assert.Equal(1040, result.Bottom);
    }

    [Fact]
    public void CalculateMaximizedTargetRect_ExcessiveOverhang_ClampsTo16Px()
    {
        var srcWork = new RectInt(0, 0, 1920, 1032);
        var dstWork = new RectInt(1920, 0, 3840, 1032);
        var rawMax = new RectInt(-40, -30, 1960, 1080);

        var result = WindowMover.CalculateMaximizedTargetRect(rawMax, srcWork, dstWork);

        Assert.Equal(1904, result.Left);
        Assert.Equal(-16, result.Top);
        Assert.Equal(3856, result.Right);
        Assert.Equal(1048, result.Bottom);
    }

    [Fact]
    public void GetNextMonitorIndex_CyclesForwardAndBackward()
    {
        Assert.Equal(1, WindowMover.GetNextMonitorIndex(0, 2, 1));
        Assert.Equal(0, WindowMover.GetNextMonitorIndex(1, 2, 1));
        Assert.Equal(1, WindowMover.GetNextMonitorIndex(0, 2, -1));
        Assert.Equal(2, WindowMover.GetNextMonitorIndex(0, 3, -1));
        Assert.Equal(0, WindowMover.GetNextMonitorIndex(2, 3, 1));
        Assert.Equal(0, WindowMover.GetNextMonitorIndex(0, 1, 1));
    }
}
