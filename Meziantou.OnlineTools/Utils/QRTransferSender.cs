using System.Security.Cryptography;

namespace Meziantou.OnlineTools.Utils;

/// <summary>
/// Produces the frames to display: the data chunks in order with a hash after each block, and fountain symbols
/// (when enabled) so that any frame helps the receiver complete the file. The header is repeated periodically.
/// <see cref="RestartAt"/> sends the chunks in order from the given one, then fountain symbols again.
/// </summary>
public sealed class QRTransferSender
{
    public const int HeaderInterval = 20;

    // With few chunks, the fountain code has a large overhead, so the chunks are sent as-is first.
    // With more chunks, fountain symbols are more efficient from the start (measured with simulated frame losses).
    private const int MinChunksForFountainFirst = 100;

    private readonly byte[] _data;
    private readonly string[] _blockHashes;
    private readonly LubyTransform _lubyTransform;
    private int _framesSinceHeader;
    private int? _pendingBlock;
    private int _symbolsSinceHash;
    private int _nextHashBlock;

    public QRTransferSender(byte[] data, string fileName, string contentType, int chunkSize, int hashInterval, bool useFountainCode)
    {
        if (data.Length == 0)
            throw new ArgumentException("The file is empty.", nameof(data));

        ArgumentOutOfRangeException.ThrowIfLessThan(chunkSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(hashInterval, 1);

        _data = data;
        UseFountainCode = useFountainCode;
        var fileHash = SHA256.HashData(data);
        var totalChunks = (int)((data.LongLength + chunkSize - 1) / chunkSize);
        Header = new QRTransferHeader(
            QRTransferProtocol.ComputeTransferId(fileHash),
            totalChunks,
            data.LongLength,
            chunkSize,
            hashInterval,
            Convert.ToHexStringLower(fileHash),
            fileName,
            string.IsNullOrEmpty(contentType) ? "application/octet-stream" : contentType);

        _lubyTransform = new LubyTransform(totalChunks);
        _blockHashes = new string[(totalChunks + hashInterval - 1) / hashInterval];
        for (var block = 0; block < _blockHashes.Length; block++)
        {
            var (start, length) = GetBlockRange(block);
            _blockHashes[block] = QRTransferProtocol.ComputeBlockHash(_data.AsSpan(start, length));
        }

        RestartAt(0);
        IsSendingFountainSymbols = useFountainCode && totalChunks >= MinChunksForFountainFirst;
    }

    public QRTransferHeader Header { get; }

    public bool UseFountainCode { get; }

    /// <summary>Indicates whether the chunks are all sent, and fountain symbols are sent instead.</summary>
    public bool IsSendingFountainSymbols { get; private set; }

    /// <summary>Sequence number of the next data chunk to display.</summary>
    public int NextSequence { get; private set; }

    /// <summary>Number of times all the chunks have been displayed.</summary>
    public int CompletedLoops { get; private set; }

    /// <summary>Seed of the next fountain symbol. Seeds are never reused, so every symbol brings new information.</summary>
    public int NextSeed { get; private set; }

    public void RestartAt(int sequence)
    {
        NextSequence = Math.Clamp(sequence, 0, Header.TotalChunks - 1);
        IsSendingFountainSymbols = false;
        _pendingBlock = null;
        _framesSinceHeader = HeaderInterval; // Show the header first
    }

    public QRTransferSenderFrame NextFrame()
    {
        if (_framesSinceHeader >= HeaderInterval)
        {
            _framesSinceHeader = 0;
            return new QRTransferSenderFrame(QRTransferProtocol.BuildHeader(Header), "Header", Sequence: null);
        }

        _framesSinceHeader++;
        if (_pendingBlock is int block)
        {
            _pendingBlock = null;
            return CreateHashFrame(block);
        }

        if (IsSendingFountainSymbols)
            return CreateFountainFrame();

        var sequence = NextSequence;
        var offset = (int)((long)sequence * Header.ChunkSize);
        var text = QRTransferProtocol.BuildData(Header.TransferId, sequence, _data.AsSpan(offset, Header.GetChunkLength(sequence)));

        if ((sequence + 1) % Header.HashInterval == 0 || sequence == Header.TotalChunks - 1)
        {
            _pendingBlock = sequence / Header.HashInterval;
        }

        NextSequence = sequence + 1;
        if (NextSequence >= Header.TotalChunks)
        {
            NextSequence = 0;
            CompletedLoops++;
            IsSendingFountainSymbols = UseFountainCode && Header.TotalChunks > 1;
        }

        return new QRTransferSenderFrame(text, $"Chunk {sequence} / {Header.TotalChunks - 1}", sequence);
    }

    private QRTransferSenderFrame CreateFountainFrame()
    {
        // The receiver needs the hashes to verify the chunks it reconstructs
        _symbolsSinceHash++;
        if (_symbolsSinceHash > Header.HashInterval)
        {
            _symbolsSinceHash = 0;
            var block = _nextHashBlock;
            _nextHashBlock = (_nextHashBlock + 1) % _blockHashes.Length;
            return CreateHashFrame(block);
        }

        var seed = NextSeed;
        NextSeed = seed == int.MaxValue ? 0 : seed + 1;

        var symbol = new byte[Header.ChunkSize];
        foreach (var index in _lubyTransform.GetIndices(seed))
        {
            var chunk = _data.AsSpan((int)((long)index * Header.ChunkSize), Header.GetChunkLength(index));
            for (var i = 0; i < chunk.Length; i++)
            {
                symbol[i] ^= chunk[i];
            }
        }

        return new QRTransferSenderFrame(QRTransferProtocol.BuildFountain(Header.TransferId, seed, symbol), $"Fountain symbol {seed}", Sequence: null);
    }

    private QRTransferSenderFrame CreateHashFrame(int block)
    {
        var first = block * Header.HashInterval;
        var last = Math.Min(first + Header.HashInterval, Header.TotalChunks) - 1;
        return new QRTransferSenderFrame(QRTransferProtocol.BuildHash(Header.TransferId, first, last, _blockHashes[block]), $"Hash {first}–{last}", Sequence: null);
    }

    private (int Start, int Length) GetBlockRange(int block)
    {
        var firstSequence = block * Header.HashInterval;
        var lastSequence = Math.Min(firstSequence + Header.HashInterval, Header.TotalChunks) - 1;
        var start = (int)((long)firstSequence * Header.ChunkSize);
        var end = (int)((long)lastSequence * Header.ChunkSize) + Header.GetChunkLength(lastSequence);
        return (start, end - start);
    }
}
