using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Meziantou.OnlineTools.Utils;

/// <summary>
/// Text format of the QR codes used to transfer a file. Every frame starts with <c>QFT1|&lt;kind&gt;|&lt;transfer id&gt;</c>.
/// <list type="bullet">
/// <item><c>QFT1|H|id|totalChunks|fileSize|chunkSize|hashInterval|sha256|name|contentType[|encoding|originalSize]</c>: metadata of the file.
/// When <c>encoding</c> is set (<c>deflate</c>), the chunks contain the compressed file, and <c>fileSize</c> and <c>sha256</c> describe the compressed data.</item>
/// <item><c>QFT1|D|id|sequence|base64</c>: one chunk of the file</item>
/// <item><c>QFT1|K|id|firstSequence|lastSequence|hash</c>: hash of a block of <c>hashInterval</c> chunks</item>
/// <item><c>QFT1|F|id|seed|base64</c>: fountain symbol, the XOR of the chunks given by <see cref="LubyTransform.GetIndices"/> (the last chunk is padded with zeros)</item>
/// </list>
/// </summary>
public static class QRTransferProtocol
{
    public const string Prefix = "QFT1";
    public const string DeflateEncoding = "deflate";
    public const long MaxFileSize = 10 * 1024 * 1024;
    private const char Separator = '|';

    /// <summary>Compresses the data using Deflate. The result may be larger than the data when it is not compressible.</summary>
    public static byte[] Compress(ReadOnlySpan<byte> data)
    {
        using var ms = new MemoryStream();
        using (var deflate = new DeflateStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflate.Write(data);
        }

        return ms.ToArray();
    }

    /// <summary>Decompresses the data, which must decompress to exactly <paramref name="expectedSize"/> bytes.</summary>
    public static byte[]? Decompress(byte[] data, long expectedSize)
    {
        if (expectedSize is <= 0 or > MaxFileSize)
            return null;

        try
        {
            var result = new byte[expectedSize];
            using var deflate = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress);
            deflate.ReadExactly(result);

            // Ensure there is no more data
            return deflate.ReadByte() == -1 ? result : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
        catch (EndOfStreamException)
        {
            return null;
        }
    }

    public static string ComputeTransferId(ReadOnlySpan<byte> fileHash) => Convert.ToHexStringLower(fileHash[..4]);

    public static string ComputeBlockHash(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data).AsSpan(0, 8));

    public static string BuildHeader(QRTransferHeader header)
    {
        var text = string.Join(Separator,
            Prefix,
            "H",
            header.TransferId,
            header.TotalChunks.ToString(CultureInfo.InvariantCulture),
            header.FileSize.ToString(CultureInfo.InvariantCulture),
            header.ChunkSize.ToString(CultureInfo.InvariantCulture),
            header.HashInterval.ToString(CultureInfo.InvariantCulture),
            header.FileHash,
            Uri.EscapeDataString(header.FileName),
            Uri.EscapeDataString(header.ContentType));

        if (header.Encoding != null)
        {
            text = string.Join(Separator, text, header.Encoding, (header.OriginalSize ?? 0).ToString(CultureInfo.InvariantCulture));
        }

        return text;
    }

    public static string BuildData(string transferId, int sequence, ReadOnlySpan<byte> data)
    {
        return string.Join(Separator, Prefix, "D", transferId, sequence.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(data));
    }

    public static string BuildHash(string transferId, int firstSequence, int lastSequence, string hash)
    {
        return string.Join(Separator, Prefix, "K", transferId, firstSequence.ToString(CultureInfo.InvariantCulture), lastSequence.ToString(CultureInfo.InvariantCulture), hash);
    }

    public static string BuildFountain(string transferId, int seed, ReadOnlySpan<byte> data)
    {
        return string.Join(Separator, Prefix, "F", transferId, seed.ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(data));
    }

    public static QRTransferFrame? Parse(string text)
    {
        if (string.IsNullOrEmpty(text) || !text.StartsWith(Prefix + Separator, StringComparison.Ordinal))
            return null;

        var parts = text.Split(Separator);
        if (parts.Length < 3 || string.IsNullOrEmpty(parts[2]))
            return null;

        var transferId = parts[2];
        try
        {
            switch (parts[1])
            {
                case "H" when parts.Length is 10 or 12:
                    var header = new QRTransferHeader(
                        transferId,
                        ParseInt(parts[3]),
                        long.Parse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture),
                        ParseInt(parts[5]),
                        ParseInt(parts[6]),
                        parts[7],
                        Uri.UnescapeDataString(parts[8]),
                        Uri.UnescapeDataString(parts[9]),
                        parts.Length == 12 ? parts[10] : null,
                        parts.Length == 12 ? long.Parse(parts[11], NumberStyles.None, CultureInfo.InvariantCulture) : null);
                    return header.IsValid() ? header : null;

                case "D" when parts.Length == 5:
                    return new QRTransferDataFrame(transferId, ParseInt(parts[3]), Convert.FromBase64String(parts[4]));

                case "F" when parts.Length == 5:
                    return new QRTransferFountainFrame(transferId, ParseInt(parts[3]), Convert.FromBase64String(parts[4]));

                case "K" when parts.Length == 6:
                    var first = ParseInt(parts[3]);
                    var last = ParseInt(parts[4]);
                    return last >= first ? new QRTransferHashFrame(transferId, first, last, parts[5]) : null;
            }
        }
        catch (FormatException)
        {
        }
        catch (OverflowException)
        {
        }

        return null;
    }

    private static int ParseInt(string value) => int.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture);
}
