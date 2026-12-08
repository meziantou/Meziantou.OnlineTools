namespace Meziantou.OnlineTools.Utils;

/// <summary>
/// LT (Luby transform) fountain code: each encoded symbol is the XOR of a random set of chunks, chosen from a seed.
/// The sender and the receiver must compute the same chunks for a seed, so the generator is implemented here
/// instead of using <see cref="Random"/> whose algorithm may change.
/// </summary>
public sealed class LubyTransform
{
    // Parameters of the robust soliton distribution
    private const double C = 0.05;
    private const double Delta = 0.5;

    private readonly double[] _cumulativeDistribution;

    public LubyTransform(int sourceCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sourceCount, 1);
        SourceCount = sourceCount;
        _cumulativeDistribution = CreateRobustSolitonDistribution(sourceCount);
    }

    public int SourceCount { get; }

    /// <summary>Gets the indices of the chunks combined in the symbol generated from <paramref name="seed"/>.</summary>
    public int[] GetIndices(int seed)
    {
        var random = new SplitMix64((ulong)(uint)seed);
        var degree = GetDegree(random.NextDouble());
        var result = new int[degree];
        if (degree * 2 <= SourceCount)
        {
            var selected = new HashSet<int>();
            for (var i = 0; i < degree;)
            {
                var index = random.Next(SourceCount);
                if (selected.Add(index))
                {
                    result[i++] = index;
                }
            }
        }
        else
        {
            // Partial Fisher-Yates shuffle
            var indices = new int[SourceCount];
            for (var i = 0; i < indices.Length; i++)
            {
                indices[i] = i;
            }

            for (var i = 0; i < degree; i++)
            {
                var j = i + random.Next(SourceCount - i);
                (indices[i], indices[j]) = (indices[j], indices[i]);
                result[i] = indices[i];
            }
        }

        return result;
    }

    private int GetDegree(double value)
    {
        var index = Array.BinarySearch(_cumulativeDistribution, value);
        if (index < 0)
        {
            index = ~index;
        }

        return Math.Min(index, SourceCount - 1) + 1;
    }

    private static double[] CreateRobustSolitonDistribution(int k)
    {
        var probabilities = new double[k]; // probabilities[d - 1] is the probability of degree d
        if (k == 1)
            return [1];

        // Ideal soliton distribution
        probabilities[0] = 1d / k;
        for (var d = 2; d <= k; d++)
        {
            probabilities[d - 1] = 1d / (d * (d - 1d));
        }

        // Robust part: more low-degree symbols, and a spike to cover all the chunks
        var r = C * Math.Log(k / Delta) * Math.Sqrt(k);
        var spike = Math.Clamp((int)Math.Floor(k / r), 1, k);
        for (var d = 1; d < spike; d++)
        {
            probabilities[d - 1] += r / (d * (double)k);
        }

        probabilities[spike - 1] += r * Math.Log(r / Delta) / k;

        var sum = 0d;
        var result = new double[k];
        for (var i = 0; i < k; i++)
        {
            sum += Math.Max(0, probabilities[i]);
            result[i] = sum;
        }

        for (var i = 0; i < k; i++)
        {
            result[i] /= sum;
        }

        return result;
    }

    private struct SplitMix64(ulong state)
    {
        private ulong _state = state;

        private ulong NextUInt64()
        {
            var z = _state += 0x9E3779B97F4A7C15;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
            return z ^ (z >> 31);
        }

        public double NextDouble() => (NextUInt64() >> 11) * (1d / (1UL << 53));

        public int Next(int maxValue) => (int)(NextUInt64() % (ulong)maxValue);
    }
}
