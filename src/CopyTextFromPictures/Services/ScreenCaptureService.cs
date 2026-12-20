using System.Drawing;
using System.Drawing.Imaging;

namespace CopyTextFromPictures;

internal static class ScreenCaptureService
{
    public static byte[] CapturePng(Rectangle region)
    {
        if (region.Width < 2 || region.Height < 2)
            throw new ArgumentException("Select a larger screen area.", nameof(region));

        using var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(
                region.Left,
                region.Top,
                0,
                0,
                region.Size,
                CopyPixelOperation.SourceCopy);
        }

        using var output = new MemoryStream();
        bitmap.Save(output, ImageFormat.Png);
        return output.ToArray();
    }
}
