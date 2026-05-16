using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;

namespace AITextHook.Capture;

/// <summary>
/// Captures a region of the screen as a <see cref="Bitmap"/>.
/// </summary>
public static class ScreenCapture
{
    /// <summary>
    /// Captures the given screen rectangle and returns it as a GDI+ Bitmap.
    /// </summary>
    public static Bitmap CaptureRegion(Int32Rect region)
    {
        var bmp = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(region.X, region.Y, 0, 0,
            new System.Drawing.Size(region.Width, region.Height),
            CopyPixelOperation.SourceCopy);
        return bmp;
    }

    /// <summary>
    /// Converts a GDI+ Bitmap to a PNG byte array (used for WinRT interop).
    /// </summary>
    public static byte[] BitmapToPngBytes(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    /// <summary>
    /// Returns a simple hash of the bitmap pixels for change detection.
    /// Only samples every Nth pixel for speed.
    /// </summary>
    public static long QuickHash(Bitmap bmp)
    {
        var data = bmp.LockBits(
            new Rectangle(0, 0, bmp.Width, bmp.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);

        long hash = 17;
        unsafe
        {
            var ptr = (int*)data.Scan0;
            int total = bmp.Width * bmp.Height;
            int step = Math.Max(1, total / 512); // sample ~512 pixels
            for (int i = 0; i < total; i += step)
                hash = hash * 31 + ptr[i];
        }

        bmp.UnlockBits(data);
        return hash;
    }
}
