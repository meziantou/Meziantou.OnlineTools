using Meziantou.Framework.Imaging;
using Meziantou.Framework.Imaging.Barcodes;

namespace Meziantou.OnlineTools.Utils;

/// <summary>
/// Decodes QR codes from camera frames when the browser does not provide <c>BarcodeDetector</c>.
/// The assemblies are lazy-loaded, so this type must not be used before loading them.
/// </summary>
public static class QRCodeFrameDecoder
{
    /// <param name="grayscale">8-bit grayscale pixels, row by row, without padding</param>
    /// <param name="maximumResults">The sender can show several QR codes at once</param>
    public static string[] Decode(byte[] grayscale, int width, int height, int maximumResults)
    {
        using var image = Image.WrapMemory<Gray8>(grayscale, width, height, width);
        var results = QRCodeImageReader.ReadQRCodes(image, new QRCodeReadingOptions { MaximumResults = maximumResults });
        return [.. results.Select(result => result.Text).Where(text => !string.IsNullOrEmpty(text))];
    }
}
