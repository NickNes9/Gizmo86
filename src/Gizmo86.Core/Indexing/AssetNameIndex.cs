using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Indexing;

// One platform's view of an asset's name, keyed by the field that is stable across platforms.
//
// Only 33 of the 16,322 PC entry names contain a dot, and the four platform builds disagree
// about both case and wording, so a name cannot be derived from an entry and cannot be trusted
// to be unique. What is stable is storedCrc: it is identical on PC, PlayStation 2, GameCube and
// Wii for every entry that exists on both, which makes it an exact join key rather than a fuzzy
// one. See docs/formats/platforms.md and docs/formats/assets.md.
public sealed record AssetName(uint StoredCrc, string Platform, string Category, string Name);

// How one platform's own naming compares with the merged naming of the same assets.
// Shared is the number of assets that platform carries and the merge also resolved - the join is
// exact, so a difference in this count means the platforms hold different assets rather than that
// a lookup failed. Differing is how many of that platform's names the merge would replace.
// WonByOthers is how many of the merged names came from a different platform, which is the count
// of entries that platform is not the source for.
public sealed record AssetNameComparison(int Shared, int Differing, int WonByOthers);

public static class AssetNameIndex
{
    // Measured against the four trees, and the reason a single global preference would be wrong:
    // the GameCube restores authored case on sounds and characte where the PC build lower-cased
    // them, while the PC build is the one that keeps the case on shaders and samples that both
    // console builds lower-case. The PlayStation 2 is the worst source for every category and is
    // deliberately absent.
    private static readonly Dictionary<string, string[]> PreferredByCategory = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Sounds"] = ["GC", "Wii", "PC"],
        ["Characters"] = ["GC", "Wii", "PC"],
        ["Models"] = ["Wii", "GC", "PC"],
        ["Animations"] = ["Wii", "GC", "PC"],
        ["AudioStreams"] = ["Wii", "GC", "PC"],
        ["Datasets"] = ["Wii", "GC", "PC"],
        ["Levels"] = ["Wii", "GC", "PC"],
        ["ParticleTypes"] = ["Wii", "GC", "PC"],
        ["Scripts"] = ["PC", "Wii", "GC"],
        ["Shaders"] = ["PC", "Wii", "GC"],
        ["Samples"] = ["PC", "Wii", "GC"],
        ["Textures"] = ["PC", "Wii", "GC"],
        ["QuickDatas"] = ["PC", "Wii", "GC"],
        ["Fonts"] = ["PC", "Wii", "GC"],
        ["Binaries"] = ["PC", "Wii", "GC"],
        ["Movies"] = ["Wii", "GC", "PC"],
    };

    // Builds one platform's index from a parsed archive. A category is passed explicitly rather
    // than derived from the file name, because the game truncates archive names to eight
    // characters and the mapping is not a rule - see KnownArchiveForCategory in the CLI.
    public static IReadOnlyList<AssetName> FromArchive(string platform, string category, ArcArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentException.ThrowIfNullOrEmpty(platform);
        ArgumentException.ThrowIfNullOrEmpty(category);

        return archive.Entries
            .Select(entry => new AssetName(entry.StoredCrc, platform, category, entry.Name))
            .ToArray();
    }

    // Merges several platforms' indexes into one, choosing per asset. The winner is the first
    // platform in the category's preference list that carries the asset, so input order does not
    // decide the result - listing the GameCube first must not make it win for shaders.
    public static IReadOnlyList<AssetName> Merge(IEnumerable<IReadOnlyList<AssetName>> indexes)
    {
        ArgumentNullException.ThrowIfNull(indexes);

        var sources = indexes.ToArray();
        var byCrc = new Dictionary<uint, List<AssetName>>();
        foreach (var source in sources)
        {
            foreach (AssetName asset in source)
            {
                if (!byCrc.TryGetValue(asset.StoredCrc, out var list)) byCrc[asset.StoredCrc] = list = [];
                list.Add(asset);
            }
        }

        var merged = new List<AssetName>(byCrc.Count);
        foreach ((uint crc, List<AssetName> candidates) in byCrc)
            merged.Add(Choose(crc, candidates));

        merged.Sort(static (a, b) => a.StoredCrc.CompareTo(b.StoredCrc));
        return merged;
    }

    // Looks one asset up in an already-merged index, or in a set of unmerged ones. Returns null
    // rather than an empty name when no platform carries it: an unnamed asset and a missing one
    // are different facts, and a caller showing a name must be able to tell.
    public static AssetName? Resolve(uint storedCrc, IReadOnlyList<AssetName> index) =>
        index.FirstOrDefault(asset => asset.StoredCrc == storedCrc);

    public static AssetName? Resolve(uint storedCrc, IEnumerable<IReadOnlyList<AssetName>> indexes) =>
        Resolve(storedCrc, Merge(indexes));

    // Reports how much one platform's naming would change. Shared is the number of assets both
    // sides carry - the join is exact, so a difference in this count means the platforms really
    // hold different assets rather than that a lookup failed.
    public static AssetNameComparison Compare(IReadOnlyList<IReadOnlyList<AssetName>> indexes, string platform)
    {
        ArgumentNullException.ThrowIfNull(indexes);

        var theirs = new Dictionary<uint, string>();
        foreach (var source in indexes)
        {
            foreach (AssetName asset in source)
            {
                if (string.Equals(asset.Platform, platform, StringComparison.OrdinalIgnoreCase))
                    theirs.TryAdd(asset.StoredCrc, asset.Name);
            }
        }

        var mine = Merge(indexes);
        int shared = 0, differing = 0, wonByOthers = 0;
        foreach (AssetName asset in mine)
        {
            if (!theirs.TryGetValue(asset.StoredCrc, out string? theirName))
                continue;

            shared++;
            if (!string.Equals(theirName, asset.Name, StringComparison.Ordinal))
                differing++;
            if (!string.Equals(asset.Platform, platform, StringComparison.OrdinalIgnoreCase))
                wonByOthers++;
        }

        return new AssetNameComparison(shared, differing, wonByOthers);
    }

    private static AssetName Choose(uint crc, List<AssetName> candidates)
    {
        if (candidates.Count == 1)
            return candidates[0];

        string[] preference = PreferredByCategory.TryGetValue(candidates[0].Category, out string[]? order)
            ? order
            : [];

        foreach (string platform in preference)
        {
            foreach (AssetName candidate in candidates)
            {
                if (string.Equals(candidate.Platform, platform, StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }
        }

        // A category with no measured preference still has assets, and dropping them would be a
        // worse answer than picking one. Candidates keep their input order, so the result is at
        // least stable and explainable rather than arbitrary.
        return candidates[0];
    }
}
