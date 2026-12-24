internal sealed record OverviewLevelArea(string Id, uint Crc, IReadOnlyCollection<string> MapSets);

/// <summary>Resolves a live level CRC to one of the four researched map areas without guessing on ambiguity.</summary>
internal static class OverviewAreaBackdropIndex
{
    static readonly HashSet<string> SupportedSets = new(StringComparer.OrdinalIgnoreCase) { "A", "B", "C", "S" };

    public static IReadOnlyDictionary<uint, string> Build(IEnumerable<OverviewLevelArea> levels)
    {
        var result = new Dictionary<uint, string>();
        foreach (IGrouping<uint, OverviewLevelArea> group in levels.Where(level => level.Crc != 0).GroupBy(level => level.Crc))
        {
            string?[] candidates = group.Select(level => Resolve(level.Id, level.MapSets)).ToArray();
            string[] distinct = candidates.Where(candidate => candidate is not null)
                .Select(candidate => candidate!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (candidates.All(candidate => candidate is not null) && distinct.Length == 1)
                result[group.Key] = distinct[0];
        }
        return result;
    }

    static string? Resolve(string levelId, IEnumerable<string> mapSets)
    {
        string[] sets = mapSets.Where(SupportedSets.Contains)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (sets.Length == 1) return sets[0].ToUpperInvariant();
        if (sets.Length < 2 || string.IsNullOrWhiteSpace(levelId)) return null;

        string prefixSet = char.ToUpperInvariant(levelId[0]).ToString();
        return SupportedSets.Contains(prefixSet) && sets.Contains(prefixSet, StringComparer.OrdinalIgnoreCase)
            ? prefixSet : null;
    }
}
