using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace CopyTextFromPictures;

internal static class OcrService
{
    private static readonly OcrEngine? Engine = OcrEngine.TryCreateFromUserProfileLanguages();

    public static async Task<string> RecognizeAsync(Bitmap image)
    {
        if (Engine is null)
        {
            throw new InvalidOperationException(
                "Windows OCR is unavailable for your configured languages. Install an OCR-capable language pack in Windows Settings > Time & language > Language & region, then restart the app.");
        }

        await using var pngStream = new MemoryStream();
        image.Save(pngStream, ImageFormat.Png);
        var pngBytes = pngStream.ToArray();

        using var randomAccessStream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(randomAccessStream))
        {
            writer.WriteBytes(pngBytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }

        randomAccessStream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(randomAccessStream);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied);

        var result = await Engine.RecognizeAsync(softwareBitmap);
        return string.Join(
            Environment.NewLine,
            result.Lines.Select(line => line.Text));
    }
}