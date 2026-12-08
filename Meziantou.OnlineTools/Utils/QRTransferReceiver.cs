using System.Security.Cryptography;

namespace Meziantou.OnlineTools.Utils;

/// <summary>Assembles the file from the QR codes read by the camera, in any order.</summary>
public sealed class QRTransferReceiver
{
    // Bound the memory used before the header is known
    private const int MaxFramesBeforeHeader = 10_000;

    private readonly List<QRTransferFrame> _framesBeforeHeader = [];
    private readonly Dictionary<int, string> _blockHashes = [];
    private readonly HashSet<int> _verifiedBlocks = [];
    private readonly HashSet<int> _receivedSeeds = [];
    private FountainDecoder? _decoder;
    private LubyTransform? _lubyTransform;
    private byte[]? _result;

    public string? TransferId { get; private set; }
    public QRTransferHeader? Header { get; private set; }
    public int ReceivedChunks => _decoder?.KnownChunks ?? _framesBeforeHeader.OfType<QRTransferDataFrame>().Select(frame => frame.Sequence).Distinct().Count();
    public int PendingFountainSymbols => _decoder?.PendingSymbols ?? 0;
    public int CorruptedBlocks { get; private set; }
    public int DecodedFrames { get; private set; }
    public int IgnoredFrames { get; private set; }

    /// <summary>Set when QR codes of another file are read. Call <see cref="Reset"/> to receive it.</summary>
    public string? OtherTransferId { get; private set; }
    public string? ErrorMessage { get; private set; }

    public bool IsCompleted => _result != null;

    public int TotalBlocks => Header is null ? 0 : (Header.TotalChunks + Header.HashInterval - 1) / Header.HashInterval;

    // The hash of the whole file is verified when the transfer is completed
    public int VerifiedBlocks => IsCompleted ? TotalBlocks : _verifiedBlocks.Count;

    public byte[]? GetResult() => _result;

    public void Reset()
    {
        _framesBeforeHeader.Clear();
        _blockHashes.Clear();
        _verifiedBlocks.Clear();
        _receivedSeeds.Clear();
        _decoder = null;
        _lubyTransform = null;
        _result = null;
        TransferId = null;
        Header = null;
        CorruptedBlocks = 0;
        DecodedFrames = 0;
        IgnoredFrames = 0;
        OtherTransferId = null;
        ErrorMessage = null;
    }

    /// <returns><see langword="true"/> when the state changed</returns>
    public bool Process(string text)
    {
        DecodedFrames++;
        var frame = QRTransferProtocol.Parse(text);
        if (frame is null)
        {
            IgnoredFrames++;
            return true;
        }

        TransferId ??= frame.TransferId;
        if (frame.TransferId != TransferId)
        {
            OtherTransferId = frame.TransferId;
            IgnoredFrames++;
            return true;
        }

        if (IsCompleted)
            return false;

        if (frame is QRTransferHeader header)
        {
            if (Header is not null)
                return false;

            Header = header;
            _decoder = new FountainDecoder(header.TotalChunks, header.ChunkSize);
            _lubyTransform = new LubyTransform(header.TotalChunks);
            foreach (var bufferedFrame in _framesBeforeHeader)
            {
                ProcessFrame(bufferedFrame);
            }

            _framesBeforeHeader.Clear();
            TryComplete();
            return true;
        }

        if (Header is null)
        {
            // The frames cannot be validated without the header, so keep them for later
            if (_framesBeforeHeader.Count < MaxFramesBeforeHeader)
            {
                _framesBeforeHeader.Add(frame);
                return true;
            }

            return false;
        }

        var changed = ProcessFrame(frame);
        TryComplete();
        return changed;
    }

    /// <summary>Ranges of the chunks not received yet (inclusive).</summary>
    public IReadOnlyList<(int First, int Last)> GetMissingRanges()
    {
        var result = new List<(int, int)>();
        if (Header is null || _decoder is null)
            return result;

        var start = -1;
        for (var i = 0; i < Header.TotalChunks; i++)
        {
            var missing = !_decoder.IsKnown(i);
            if (missing && start < 0)
            {
                start = i;
            }
            else if (!missing && start >= 0)
            {
                result.Add((start, i - 1));
                start = -1;
            }
        }

        if (start >= 0)
        {
            result.Add((start, Header.TotalChunks - 1));
        }

        return result;
    }

    private bool ProcessFrame(QRTransferFrame frame)
    {
        if (Header is null || _decoder is null || _lubyTransform is null)
            return false;

        switch (frame)
        {
            case QRTransferDataFrame data:
                if (data.Sequence < 0 || data.Sequence >= Header.TotalChunks || data.Data.Length != Header.GetChunkLength(data.Sequence))
                {
                    IgnoredFrames++;
                    return true;
                }

                if (_decoder.IsKnown(data.Sequence))
                    return false;

                VerifyBlocks(_decoder.AddChunk(data.Sequence, data.Data.Span));
                return true;

            case QRTransferFountainFrame symbol:
                if (symbol.Data.Length != Header.ChunkSize)
                {
                    IgnoredFrames++;
                    return true;
                }

                if (!_receivedSeeds.Add(symbol.Seed))
                    return false;

                VerifyBlocks(_decoder.AddSymbol(_lubyTransform.GetIndices(symbol.Seed), symbol.Data.Span));
                return true;

            case QRTransferHashFrame hash:
                var block = hash.FirstSequence / Header.HashInterval;
                if (hash.FirstSequence != block * Header.HashInterval || block >= TotalBlocks || _blockHashes.ContainsKey(block))
                    return false;

                _blockHashes[block] = hash.Hash;
                VerifyBlock(block);
                return true;
        }

        return false;
    }

    private void VerifyBlocks(IReadOnlyList<int> resolvedChunks)
    {
        if (Header is null)
            return;

        foreach (var block in resolvedChunks.Select(chunk => chunk / Header.HashInterval).Distinct().ToArray())
        {
            VerifyBlock(block);
        }
    }

    private void VerifyBlock(int block)
    {
        if (Header is null || _decoder is null || _verifiedBlocks.Contains(block) || !_blockHashes.TryGetValue(block, out var expectedHash))
            return;

        var first = block * Header.HashInterval;
        var last = Math.Min(first + Header.HashInterval, Header.TotalChunks) - 1;
        using var ms = new MemoryStream();
        for (var i = first; i <= last; i++)
        {
            if (!_decoder.IsKnown(i))
                return; // Not complete yet

            ms.Write(_decoder.GetChunk(i)[..Header.GetChunkLength(i)]);
        }

        if (string.Equals(QRTransferProtocol.ComputeBlockHash(ms.GetBuffer().AsSpan(0, (int)ms.Length)), expectedHash, StringComparison.OrdinalIgnoreCase))
        {
            _verifiedBlocks.Add(block);
        }
        else
        {
            // An invalid chunk may have been used to reconstruct other chunks, so only keep the verified chunks
            CorruptedBlocks++;
            ForgetUnverifiedChunks();
        }
    }

    private void ForgetUnverifiedChunks()
    {
        if (Header is null || _decoder is null)
            return;

        var hashInterval = Header.HashInterval;
        _decoder.Reset(chunk => _verifiedBlocks.Contains(chunk / hashInterval));
        _receivedSeeds.Clear();
    }

    private void TryComplete()
    {
        if (Header is null || _decoder is null || _decoder.KnownChunks != Header.TotalChunks)
            return;

        var data = new byte[Header.FileSize];
        for (var i = 0; i < Header.TotalChunks; i++)
        {
            _decoder.GetChunk(i)[..Header.GetChunkLength(i)].CopyTo(data.AsSpan((int)((long)i * Header.ChunkSize)));
        }

        if (string.Equals(Convert.ToHexStringLower(SHA256.HashData(data)), Header.FileHash, StringComparison.OrdinalIgnoreCase))
        {
            _result = data;
            ErrorMessage = null;
        }
        else
        {
            // Read the unverified chunks again, or all of them if every block was verified (should not happen)
            ErrorMessage = "The file hash does not match. The chunks are read again.";
            if (_verifiedBlocks.Count == TotalBlocks)
            {
                _verifiedBlocks.Clear();
            }

            ForgetUnverifiedChunks();
        }
    }
}
