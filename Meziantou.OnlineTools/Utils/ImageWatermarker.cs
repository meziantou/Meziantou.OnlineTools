using System.Text;
using Meziantou.Framework.Imaging;
using Meziantou.Framework.Imaging.Formats;
using Meziantou.Framework.Imaging.Typography;

namespace Meziantou.OnlineTools.Utils;

internal static class ImageWatermarker
{
    /// <param name="outputFormat">The name of the <see cref="ImageFormat" /> to write, or an empty string to keep the format of the input when it is JPEG, WebP, or GIF, and use PNG otherwise.</param>
    public static (byte[] Data, string ContentType, string Extension) AddWatermark(byte[] data, byte[] font, WatermarkSettings settings, string outputFormat)
    {
        // The HEIF reader of Meziantou.Framework.Imaging throws a NullReferenceException on WebAssembly
        var inputFormat = Image.DetectFormat(data);
        if (inputFormat is ImageFormat.Avif or ImageFormat.Heic)
            throw new NotSupportedException("AVIF and HEIC images are not supported.");

        var loadedFont = Font.Load(font);
        if (settings.Text.EnumerateRunes().Any(rune => !Rune.IsWhiteSpace(rune) && !Rune.IsControl(rune) && Rune.GetUnicodeCategory(rune) is not System.Globalization.UnicodeCategory.Format && !loadedFont.ContainsGlyph(rune)))
            throw new InvalidOperationException("The font does not contain all the characters of the text. Select another font file.");

        var (red, green, blue) = settings.GetColor();
        var options = new ImageWatermarkOptions(loadedFont)
        {
            Color = new Rgba32(red, green, blue),
            Opacity = settings.OpacityPercentage / 100d,
            Position = settings.GetPosition<WatermarkPosition>(),
            IsTiled = settings.IsTiled,
            FontSize = settings.FontSize,
            Rotation = settings.Rotation,
            Margin = settings.Margin,
            TileSpacing = settings.TileSpacing,
        };

        using var source = Load(data);
        using var converted = ConvertToColor(source);
        var image = converted ?? source;

        var format = string.IsNullOrEmpty(outputFormat) ? inputFormat : Enum.Parse<ImageFormat>(outputFormat);
        if (format is ImageFormat.Jpeg && image.IsAnimated)
            throw new InvalidOperationException("JPEG does not support animated images. Select another output format.");

        // The watermark must be placed relative to the image as it is displayed
        image.AutoOrient();
        image.AddWatermark(settings.Text, options);

        var (encoder, contentType, extension) = CreateEncoder(format);
        using var output = new MemoryStream();
        image.Save(output, encoder);
        return (output.ToArray(), contentType, extension);
    }

    private static Image Load(byte[] data)
    {
        return Image.Load(data, new ImageDecodeOptions { CmykConversion = CmykConversionOptions.Default });
    }

    /// <summary>Grayscale and low-depth pixels cannot store the color of the watermark.</summary>
    private static Image? ConvertToColor(Image image)
    {
        var options = new PixelConversionOptions { DiscardIncompatibleColorProfile = true };
        return image.PixelFormat switch
        {
            PixelFormat.Gray8 or PixelFormat.La16 or PixelFormat.A8 => image.CloneAs<Rgba32>(options),
            PixelFormat.Gray16 or PixelFormat.La32 => image.CloneAs<Rgba64>(options),
            PixelFormat.GrayFloat or PixelFormat.GrayHalf or PixelFormat.LaFloat or PixelFormat.LaHalf => image.CloneAs<RgbaFloat>(options),
            _ => null,
        };
    }

    private static (ImageEncoder Encoder, string ContentType, string Extension) CreateEncoder(ImageFormat format)
    {
        var floatingPointConversion = new PixelConversionOptions { OutOfRangeSamples = OutOfRangeSampleHandling.Clip };
        return format switch
        {
            ImageFormat.Jpeg => (new JpegEncoder
            {
                Quality = 90,
                BackgroundColor = new Rgba32(255, 255, 255),
                AllowBitDepthReduction = true,
                MetadataHandling = MetadataHandling.DiscardUnsupported,
                FloatingPointConversion = floatingPointConversion,
            }, "image/jpeg", ".jpg"),
            ImageFormat.WebP => (new WebPEncoder
            {
                Compression = WebPCompression.Lossy,
                Quality = 90,
                AllowBitDepthReduction = true,
                MetadataHandling = MetadataHandling.DiscardUnsupported,
                FloatingPointConversion = floatingPointConversion,
            }, "image/webp", ".webp"),
            ImageFormat.Gif => (new GifEncoder
            {
                MetadataHandling = MetadataHandling.DiscardUnsupported,
                FloatingPointConversion = floatingPointConversion,
            }, "image/gif", ".gif"),
            _ => (new PngEncoder
            {
                MetadataHandling = MetadataHandling.DiscardUnsupported,
                FloatingPointConversion = floatingPointConversion,
            }, "image/png", ".png"),
        };
    }
}
