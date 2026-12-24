using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace PixToMe;

/// <summary>Reads text from an image with the OCR engine built into Windows (offline).</summary>
internal static class OcrService
{
    public static async Task<string> RecognizeAsync(Bitmap image, string? languageTag)
    {
        OcrEngine? engine = null;
        if (!string.IsNullOrEmpty(languageTag) && Language.IsWellFormed(languageTag))
        {
            var language = new Language(languageTag);
            if (OcrEngine.IsLanguageSupported(language))
                engine = OcrEngine.TryCreateFromLanguage(language);
        }
        engine ??= OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine == null)
        {
            throw new InvalidOperationException(
                "Windows has no text recognition language installed. Open Windows Settings > Time & language > " +
                "Language & region, choose a language and make sure \"Optical character recognition\" is installed.");
        }

        using var prepared = Prepare(image);
        using var softwareBitmap = await ToSoftwareBitmapAsync(prepared);
        OcrResult result = await engine.RecognizeAsync(softwareBitmap);
        return string.Join(Environment.NewLine, result.Lines.Select(line => line.Text)).Trim();
    }

    /// <summary>
    /// Enlarges the picture and adds a margin around it. Screen text is small (often 10–14 px tall),
    /// and the Windows OCR engine is much more accurate on larger text that does not touch the edges.
    /// </summary>
    private static Bitmap Prepare(Bitmap source)
    {
        double scale = source.Height <= 150 ? 3.0 : 2.0;   // single lines get the biggest boost
        const int padding = 20;
        double maxSide = OcrEngine.MaxImageDimension - 2 * padding;
        double longest = Math.Max(source.Width, source.Height);
        if (longest * scale > maxSide) scale = maxSide / longest;

        int width = Math.Max(1, (int)Math.Round(source.Width * scale));
        int height = Math.Max(1, (int)Math.Round(source.Height * scale));

        var result = new Bitmap(width + 2 * padding, height + 2 * padding, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(result);
        g.Clear(source.GetPixel(0, 0));   // fill the margin with the background colour
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.DrawImage(source, new Rectangle(padding, padding, width, height),
            new Rectangle(0, 0, source.Width, source.Height), GraphicsUnit.Pixel);
        return result;
    }

    private static async Task<SoftwareBitmap> ToSoftwareBitmapAsync(Bitmap bitmap)
    {
        byte[] png;
        using (var memory = new MemoryStream())
        {
            bitmap.Save(memory, ImageFormat.Png);
            png = memory.ToArray();
        }

        using var stream = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(stream.GetOutputStreamAt(0)))
        {
            writer.WriteBytes(png);
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
        }
        stream.Seek(0);

        BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream);
        return await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
    }
}
