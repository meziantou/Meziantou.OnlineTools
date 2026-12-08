namespace Meziantou.OnlineTools.Utils;

public sealed record QRTransferHeader(string TransferId, int TotalChunks, long FileSize, int ChunkSize, int HashInterval, string FileHash, string FileName, string ContentType)
    : QRTransferFrame(TransferId)
{
    public bool IsValid()
    {
        if (TotalChunks <= 0 || ChunkSize <= 0 || HashInterval <= 0 || FileHash.Length != 64)
            return false;

        // The last chunk contains between 1 and ChunkSize bytes
        var maxSize = (long)TotalChunks * ChunkSize;
        return FileSize > maxSize - ChunkSize && FileSize <= maxSize;
    }

    public int GetChunkLength(int sequence) => sequence == TotalChunks - 1 ? (int)(FileSize - ((long)(TotalChunks - 1) * ChunkSize)) : ChunkSize;
}
