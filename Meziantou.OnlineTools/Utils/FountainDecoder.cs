namespace Meziantou.OnlineTools.Utils;

/// <summary>
/// Peeling decoder of the LT fountain code. Known chunks are removed from the received symbols;
/// a symbol that combines a single unknown chunk reveals it, which may reveal other chunks in turn.
/// All the chunks have the same length (the last chunk of the file is padded with zeros).
/// </summary>
public sealed class FountainDecoder
{
    private readonly int _chunkSize;
    private readonly byte[]?[] _chunks;
    private readonly List<Symbol>?[] _symbolsByChunk;

    public FountainDecoder(int chunkCount, int chunkSize)
    {
        _chunkSize = chunkSize;
        _chunks = new byte[chunkCount][];
        _symbolsByChunk = new List<Symbol>[chunkCount];
    }

    public int ChunkCount => _chunks.Length;
    public int KnownChunks { get; private set; }

    /// <summary>Number of symbols that combine two unknown chunks or more.</summary>
    public int PendingSymbols { get; private set; }

    public bool IsKnown(int index) => _chunks[index] != null;

    public ReadOnlySpan<byte> GetChunk(int index) => _chunks[index] ?? throw new InvalidOperationException($"Chunk {index} is unknown");

    /// <returns>The chunks revealed by this chunk, including itself</returns>
    public IReadOnlyList<int> AddChunk(int index, ReadOnlySpan<byte> data)
    {
        var resolved = new List<int>();
        if (_chunks[index] == null)
        {
            Resolve(index, Pad(data), resolved);
        }

        return resolved;
    }

    /// <returns>The chunks revealed by this symbol</returns>
    public IReadOnlyList<int> AddSymbol(int[] indices, ReadOnlySpan<byte> data)
    {
        var resolved = new List<int>();
        var buffer = Pad(data);
        var unknown = new HashSet<int>();
        foreach (var index in indices)
        {
            if (_chunks[index] is { } chunk)
            {
                Xor(buffer, chunk);
            }
            else
            {
                unknown.Add(index);
            }
        }

        if (unknown.Count == 1)
        {
            Resolve(unknown.First(), buffer, resolved);
        }
        else if (unknown.Count > 1)
        {
            var symbol = new Symbol(unknown, buffer);
            PendingSymbols++;
            foreach (var index in unknown)
            {
                (_symbolsByChunk[index] ??= []).Add(symbol);
            }
        }

        return resolved;
    }

    /// <summary>Forgets the chunks that do not match <paramref name="keep"/> and all the pending symbols, as they may be derived from invalid chunks.</summary>
    public void Reset(Func<int, bool> keep)
    {
        for (var i = 0; i < _chunks.Length; i++)
        {
            _symbolsByChunk[i] = null;
            if (_chunks[i] != null && !keep(i))
            {
                _chunks[i] = null;
                KnownChunks--;
            }
        }

        PendingSymbols = 0;
    }

    private void Resolve(int index, byte[] data, List<int> resolved)
    {
        var stack = new Stack<(int Index, byte[] Data)>();
        stack.Push((index, data));
        while (stack.TryPop(out var item))
        {
            if (_chunks[item.Index] != null)
                continue;

            _chunks[item.Index] = item.Data;
            KnownChunks++;
            resolved.Add(item.Index);

            var symbols = _symbolsByChunk[item.Index];
            _symbolsByChunk[item.Index] = null;
            if (symbols == null)
                continue;

            foreach (var symbol in symbols)
            {
                if (symbol.IsDone)
                    continue;

                Xor(symbol.Data, item.Data);
                symbol.Unknown.Remove(item.Index);
                if (symbol.Unknown.Count <= 1)
                {
                    symbol.IsDone = true;
                    PendingSymbols--;
                    if (symbol.Unknown.Count == 1)
                    {
                        stack.Push((symbol.Unknown.First(), symbol.Data));
                    }
                }
            }
        }
    }

    private byte[] Pad(ReadOnlySpan<byte> data)
    {
        if (data.Length > _chunkSize)
            throw new ArgumentException("The data is larger than a chunk", nameof(data));

        var result = new byte[_chunkSize];
        data.CopyTo(result);
        return result;
    }

    private static void Xor(Span<byte> destination, ReadOnlySpan<byte> source)
    {
        var vectorSize = System.Numerics.Vector<byte>.Count;
        var i = 0;
        for (; i <= destination.Length - vectorSize; i += vectorSize)
        {
            var value = new System.Numerics.Vector<byte>(destination[i..]) ^ new System.Numerics.Vector<byte>(source[i..]);
            value.CopyTo(destination[i..]);
        }

        for (; i < destination.Length; i++)
        {
            destination[i] ^= source[i];
        }
    }

    private sealed class Symbol(HashSet<int> unknown, byte[] data)
    {
        public HashSet<int> Unknown { get; } = unknown;
        public byte[] Data { get; } = data;
        public bool IsDone { get; set; }
    }
}
