using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ScreenTranslator.Capture;

public static class ScreenCapture
{
    /// <summary>
    /// Captures a rectangle given in virtual-screen physical pixels (same space as
    /// System.Windows.Forms.SystemInformation.VirtualScreen / Screen.AllScreens bounds).
    /// Uses BitBlt (via Graphics.CopyFromScreen) which works well for borderless and
    /// windowed games; exclusive-fullscreen games that bypass DWM may show a black
    /// capture area - see README for how to avoid that (use borderless/windowed mode).
    /// </summary>
    public static Bitmap CaptureRegion(Rectangle region)
    {
        var bitmap = new Bitmap(Math.Max(1, region.Width), Math.Max(1, region.Height), PixelFormat.Format32bppArgb);
        try
        {
            using var g = Graphics.FromImage(bitmap);
            g.CopyFromScreen(region.Left, region.Top, 0, 0, region.Size, CopyPixelOperation.SourceCopy);
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    /// <summary>Samples the color of a single screen pixel, given in virtual-screen physical pixels. Used by the eyedropper color picker.</summary>
    public static Color SamplePixel(int x, int y)
    {
        using var bitmap = new Bitmap(1, 1, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.CopyFromScreen(x, y, 0, 0, new Size(1, 1), CopyPixelOperation.SourceCopy);
        return bitmap.GetPixel(0, 0);
    }

    /// <summary>
    /// Cheap perceptual hash used to detect "did the on-screen text actually change" so the
    /// pipeline can skip OCR + translation (the expensive/slow steps) on unchanged frames -
    /// this is the main lever for keeping perceived delay low without hammering CPU or APIs.
    /// Samples an adaptive grid directly via LockBits without allocating a resized Bitmap.
    /// </summary>
    public static long QuickHash(Bitmap bitmap)
    {
        int gridW = Math.Clamp(bitmap.Width / 6, 24, 320);
        int gridH = Math.Clamp(bitmap.Height / 6, 8, 180);
        var width = bitmap.Width;
        var height = bitmap.Height;
        if (width <= 0 || height <= 0) return 0;

        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var rowBuffer = new byte[width * 4];
            var stride = data.Stride;
            var scan0 = data.Scan0;
            long hash = 17;

            for (var gy = 0; gy < gridH; gy++)
            {
                var sy = Math.Min(height - 1, (gy * height + height / 2) / gridH);
                Marshal.Copy(IntPtr.Add(scan0, sy * stride), rowBuffer, 0, rowBuffer.Length);

                for (var gx = 0; gx < gridW; gx++)
                {
                    var sx = Math.Min(width - 1, (gx * width + width / 2) / gridW);
                    var offset = sx * 4; // BGRA32
                    var luminance = (rowBuffer[offset] + rowBuffer[offset + 1] + rowBuffer[offset + 2]) / 3 / 16;
                    hash = hash * 31 + luminance;
                }
            }
            return hash;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
