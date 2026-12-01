using System.Security.Cryptography;
using Meziantou.Framework.Pdf;

namespace Meziantou.OnlineTools.Utils;

internal static class PdfWatermarker
{
    /// <param name="firstPage">The 1-based number of the first page, or <see langword="null" /> for the first page of the document.</param>
    /// <param name="lastPage">The 1-based number of the last page, or <see langword="null" /> for the last page of the document.</param>
    public static byte[] AddWatermark(byte[] data, byte[] font, WatermarkSettings settings, bool underContent, int? firstPage, int? lastPage)
    {
        // The standard security handlers need algorithms (MD5, AES) that are not available in the browser
        PdfDocument document;
        try
        {
            document = PdfDocument.Open(data);
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or CryptographicException)
        {
            throw new NotSupportedException("Encrypted PDF files are not supported in the browser. Remove the protection and try again.", ex);
        }

        var first = firstPage ?? 1;
        if (first > document.Pages.Count)
            throw new InvalidOperationException($"The first page ({first}) is after the last page of the document ({document.Pages.Count}).");

        var pdfFont = PdfFont.Load(font);
        if (!pdfFont.CanEncode(settings.Text))
            throw new InvalidOperationException("The font does not contain all the characters of the text. Select another font file.");

        var (red, green, blue) = settings.GetColor();
        var options = new PdfWatermarkOptions
        {
            Font = pdfFont,
            Color = PdfColor.FromRgb24(red, green, blue),
            Opacity = settings.OpacityPercentage / 100d,
            Position = settings.GetPosition<PdfWatermarkPosition>(),
            IsTiled = settings.IsTiled,
            FontSize = settings.FontSize,
            Rotation = settings.Rotation,
            Margin = settings.Margin ?? PdfWatermarkOptions.Default.Margin,
            TileSpacing = settings.TileSpacing,
            Placement = underContent ? PdfContentPlacement.Under : PdfContentPlacement.Over,
            FirstPageIndex = first - 1,
            LastPageIndex = lastPage - 1,
        };

        document.AddWatermark(settings.Text, options);
        return document.ToByteArray();
    }
}
