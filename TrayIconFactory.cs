using System.Drawing;
using System.Drawing.Drawing2D;

namespace MonitorSnap;

internal static class TrayIconFactory
{
    public static Icon CreateDualMonitorIcon()
    {
        const int size = 32;
        using var bitmap = new Bitmap(size, size);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);

            using var bgBrush = new SolidBrush(Color.FromArgb(24, 28, 36));
            using var screenBrush = new SolidBrush(Color.FromArgb(46, 54, 68));
            using var borderPen = new Pen(Color.FromArgb(220, 228, 240), 2f);
            using var accentBrush = new SolidBrush(Color.FromArgb(64, 172, 255));
            using var arrowPen = new Pen(Color.FromArgb(64, 172, 255), 2.4f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };

            // Left monitor
            var leftRect = new Rectangle(2, 8, 12, 12);
            graphics.FillRectangle(bgBrush, leftRect);
            graphics.FillRectangle(screenBrush, Rectangle.Inflate(leftRect, -1, -1));
            graphics.DrawRectangle(borderPen, leftRect);

            // Right monitor (target highlight)
            var rightRect = new Rectangle(18, 8, 12, 12);
            graphics.FillRectangle(bgBrush, rightRect);
            graphics.FillRectangle(accentBrush, Rectangle.Inflate(rightRect, -2, -2));
            graphics.DrawRectangle(borderPen, rightRect);

            // Stands
            using var standPen = new Pen(Color.FromArgb(220, 228, 240), 2f);
            graphics.DrawLine(standPen, 8, 20, 8, 23);
            graphics.DrawLine(standPen, 5, 23, 11, 23);
            graphics.DrawLine(standPen, 24, 20, 24, 23);
            graphics.DrawLine(standPen, 21, 23, 27, 23);

            // Snap arrow across monitors
            graphics.DrawLine(arrowPen, 9, 14, 23, 14);
            graphics.DrawLine(arrowPen, 19, 10, 23, 14);
            graphics.DrawLine(arrowPen, 19, 18, 23, 14);
        }

        IntPtr hIcon = bitmap.GetHicon();
        try
        {
            using Icon temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }
}
