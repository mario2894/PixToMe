using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace PixToMe;

internal static class AppIcon
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    /// <summary>Draws the tray icon: a blue square with a white "T" inside selection corners.</summary>
    public static Icon Create()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var fill = new SolidBrush(Color.FromArgb(0, 120, 215));
            g.FillRectangle(fill, 1, 1, 30, 30);

            using var pen = new Pen(Color.White, 2);
            // Selection corners
            g.DrawLines(pen, new[] { new Point(5, 11), new Point(5, 5), new Point(11, 5) });
            g.DrawLines(pen, new[] { new Point(21, 5), new Point(27, 5), new Point(27, 11) });
            g.DrawLines(pen, new[] { new Point(5, 21), new Point(5, 27), new Point(11, 27) });
            g.DrawLines(pen, new[] { new Point(21, 27), new Point(27, 27), new Point(27, 21) });

            using var font = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("T", font, Brushes.White, new RectangleF(0, 0, 32, 32), format);
        }

        // Icon.FromHandle does not own the handle, so copy the icon and free the handle
        // (otherwise every Settings window leaks a GDI icon handle).
        IntPtr handle = bmp.GetHicon();
        try
        {
            using var borrowed = Icon.FromHandle(handle);
            return (Icon)borrowed.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }
}
