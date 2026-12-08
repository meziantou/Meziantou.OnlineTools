namespace Meziantou.OnlineTools.Utils;

/// <summary>
/// Metadata of the transferred data. <see cref="FileSize"/> and <see cref="FileHash"/> describe the bytes sent in the QR codes,
/// which are compressed when <see cref="Encoding"/> is set. <see cref="OriginalSize"/> is then the size of the file once decompressed.
/// </summary>
public sealed record QRTransferHeader(string TransferId, int TotalChunks, long FileSize, int ChunkSize, int HashInterval, string FileHash, string FileName, string ContentType, string? Encoding = null, long? OriginalSize = null)
    : QRTransferFrame(TransferId)
{
    public bool IsCompressed => Encoding != null;

    /// <summary>Size of the file once received and decompressed.</summary>
    public long DecodedSize => OriginalSize ?? FileSize;

    public bool IsValid()
    {
        if (TotalChunks <= 0 || ChunkSize <= 0 || HashInterval <= 0 || FileHash.Length != 64)
            return false;

        if (Encoding != null && (Encoding != QRTransferProtocol.DeflateEncoding || OriginalSize is not (> 0 and <= QRTransferProtocol.MaxFileSize)))
            return false;

        if (Encoding == null && OriginalSize != null)
            return false;

        // The last chunk contains between 1 and ChunkSize bytes
        var maxSize = (long)TotalChunks * ChunkSize;
        return FileSize > maxSize - ChunkSize && FileSize <= maxSize;
    }

    public int GetChunkLength(int sequence) => sequence == TotalChunks - 1 ? (int)(FileSize - ((long)(TotalChunks - 1) * ChunkSize)) : ChunkSize;
}
