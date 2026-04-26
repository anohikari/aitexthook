using System.Drawing;
using System.IO;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace AITextHook.Ocr;

/// <summary>
/// Wraps the Windows.Media.Ocr API for Japanese (or any language) recognition.
/// </summary>
public sealed class WindowsOcrEngine
{
    private readonly OcrEngine _engine;

    public WindowsOcrEngine(string languageTag = "ja")
    {
        var language = new Language(languageTag);
        if (!OcrEngine.IsLanguageSupported(language))
            throw new NotSupportedException(
                $"OCR language '{languageTag}' is not installed on this system. " +
                "Install it via Settings → Time & Language → Language.");

        _engine = OcrEngine.TryCreateFromLanguage(language)
            ?? throw new InvalidOperationException("Failed to create OcrEngine.");
    }

    /// <summary>
    /// Runs OCR on the provided GDI+ Bitmap and returns the recognised text.
    /// </summary>
    public async Task<string> RecognizeAsync(Bitmap bmp)
    {
        // Convert GDI+ Bitmap → PNG bytes → WinRT SoftwareBitmap
        byte[] pngBytes = BitmapToPng(bmp);

        using var ras = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(ras))
        {
            writer.WriteBytes(pngBytes);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }
        ras.Seek(0);

        var decoder = await BitmapDecoder.CreateAsync(ras);
        var softwareBitmap = await decoder.GetSoftwareBitmapAsync();

        var result = await _engine.RecognizeAsync(softwareBitmap);

        // Join all lines; preserve line breaks so callers can choose how to handle them
        return string.Join("\n", result.Lines.Select(l => l.Text)).Replace(" ", "");
    }

    private static byte[] BitmapToPng(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        return ms.ToArray();
    }
}
