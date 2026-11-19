using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Gizmo86.Core.Gameplay;

/// <summary>
/// Stable seed handling for randomizer plans. Version 1 is independent of
/// System.Random so a saved seed remains reproducible across .NET updates.
/// </summary>
public static class RandomizerSeededOrder
{
    public const int AlgorithmVersion = 1;

    public static string GenerateSeed() => $"G86-{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}";

    public static string NormalizeSeed(string seed)
    {
        ArgumentNullException.ThrowIfNull(seed);
        string normalized = seed.Trim().ToUpperInvariant();
        if (normalized.Length is < 1 or > 64 ||
            normalized.Any(character => !(character is >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '_')))
        {
            throw new ArgumentException("A seed must contain 1–64 letters, digits, hyphens, or underscores.", nameof(seed));
        }

        return normalized;
    }

    /// <summary>
    /// Returns a deterministic Fisher–Yates ordering. Input items are sorted
    /// by their stable key first, so an unordered source collection does not
    /// change a fixed seed's result. The stream name separates independent
    /// categories such as levels, items, or checks.
    /// </summary>
    public static IReadOnlyList<T> Shuffle<T>(IEnumerable<T> values, string seed,
        Func<T, string> stableKey, string streamName)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(stableKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(streamName);

        string canonicalSeed = NormalizeSeed(seed);
        var keyed = values.Select(value =>
        {
            string key = stableKey(value) ?? throw new ArgumentException("Stable keys cannot be null.", nameof(stableKey));
            return (Value: value, Key: key);
        }).OrderBy(entry => entry.Key, StringComparer.Ordinal).ToArray();

        for (int index = 1; index < keyed.Length; index++)
        {
            if (string.Equals(keyed[index - 1].Key, keyed[index].Key, StringComparison.Ordinal))
                throw new ArgumentException("Stable keys must be unique.", nameof(stableKey));
        }

        var shuffled = keyed.Select(entry => entry.Value).ToArray();
        var random = new StableHashStream(canonicalSeed, streamName);
        for (int index = shuffled.Length - 1; index > 0; index--)
        {
            int other = (int)random.NextBounded((ulong)index + 1);
            (shuffled[index], shuffled[other]) = (shuffled[other], shuffled[index]);
        }

        return shuffled;
    }

    private sealed class StableHashStream
    {
        private readonly byte[] _root;
        private ulong _counter;

        public StableHashStream(string seed, string streamName)
        {
            string scope = streamName.Trim();
            if (scope.Length is < 1 or > 128 || scope.Any(char.IsControl))
                throw new ArgumentException("A stream name must be 1–128 printable characters.", nameof(streamName));

            _root = SHA256.HashData(Encoding.UTF8.GetBytes($"Gizmo86.Randomizer.Seed.v{AlgorithmVersion}\n{seed}\n{scope}"));
        }

        public ulong NextBounded(ulong upperBound)
        {
            if (upperBound == 0) throw new ArgumentOutOfRangeException(nameof(upperBound));

            // Reject the small biased tail instead of using a modulo-only range reduction.
            ulong threshold = unchecked(0UL - upperBound) % upperBound;
            while (true)
            {
                byte[] input = new byte[_root.Length + sizeof(ulong)];
                _root.CopyTo(input, 0);
                BinaryPrimitives.WriteUInt64BigEndian(input.AsSpan(_root.Length), _counter++);
                ulong value = BinaryPrimitives.ReadUInt64BigEndian(SHA256.HashData(input));
                if (value >= threshold) return value % upperBound;
            }
        }
    }
}
