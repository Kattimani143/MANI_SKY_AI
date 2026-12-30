using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using ManiSkyAI.Core.Interfaces;

namespace ManiSkyAI.Services;

public sealed class ScreenCaptureService : IScreenCapturer
{
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    public ScreenFrame Capture(int maxWidth = 1280, int jpegQuality = 80)
    {
        var w = Math.Max(640, GetSystemMetrics(0)); // SM_CXSCREEN
        var h = Math.Max(480, GetSystemMetrics(1)); // SM_CYSCREEN

        using var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(0, 0, 0, 0, bmp.Size, CopyPixelOperation.SourceCopy);
        }

        Bitmap target = bmp;
        Bitmap? resized = null;
        if (maxWidth > 0 && w > maxWidth)
        {
            var nh = Math.Max(1, (int)Math.Round(h * (maxWidth / (double)w)));
            resized = new Bitmap(bmp, new Size(maxWidth, nh));
            target = resized;
        }

        try
        {
            using var ms = new MemoryStream();
            var encoder = ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);
            if (encoder is not null)
            {
                var ep = new EncoderParameters(1);
                ep.Param[0] = new EncoderParameter(Encoder.Quality, Math.Clamp(jpegQuality, 40, 95));
                target.Save(ms, encoder, ep);
            }
            else
            {
                target.Save(ms, ImageFormat.Jpeg);
            }
            return new ScreenFrame(ms.ToArray(), w, h, 0, 0);
        }
        finally
        {
            resized?.Dispose();
        }
    }

    public (int X, int Y) GetCursorPosition() =>
        GetCursorPos(out var pt) ? (pt.X, pt.Y) : (0, 0);

    public static BitmapImage ToBitmapImage(byte[] jpegBytes)
    {
        var img = new BitmapImage();
        using var ms = new MemoryStream(jpegBytes);
        img.BeginInit();
        img.CacheOption = BitmapCacheOption.OnLoad;
        img.StreamSource = ms;
        img.EndInit();
        img.Freeze();
        return img;
    }
}
