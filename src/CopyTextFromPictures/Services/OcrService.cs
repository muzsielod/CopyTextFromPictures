using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace CopyTextFromPictures;

internal static class OcrService
{
    public static async Task<string> RecognizePngAsync(byte[] pngBytes, string? languageTag)
    {
        if (pngBytes is null || pngBytes.Length == 0)
            throw new ArgumentException("The selected screen area was empty.", nameof(pngBytes));

        var engine = string.IsNullOrWhiteSpace(languageTag)
            ? OcrEngine.TryCreateFromUserProfileLanguages()
            : OcrEngine.TryCreateFromLanguage(new Language(languageTag));

        if (engine is null)
        {
            var requested = string.IsNullOrWhiteSpace(languageTag) ? "your preferred Windows languages" : languageTag;
            throw new InvalidOperationException(
                $"Windows does not have an OCR language pack available for {requested}. Install the language's OCR/basic typing features in Windows Settings, then try again.");
        }

        using var randomAccessStream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(randomAccessStream))
        {
            writer.WriteBytes(pngBytes);
            await writer.StoreAsync();
            writer.DetachStream();
        }

        randomAccessStream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(randomAccessStream);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied);

        var result = await engine.RecognizeAsync(softwareBitmap);
        return result.Text.Trim();
    }
}
