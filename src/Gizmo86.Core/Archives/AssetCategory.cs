namespace Gizmo86.Core.Archives;

// The one place that knows which archive holds which category.
//
// The game truncates archive names to eight characters, so this mapping cannot be derived: it is
// "Animations" -> animatio.arc by dropping the trailing s and taking eight letters, and "Fonts" ->
// fonts.arc by keeping the plural and all five. Every consumer needs the same table, and two
// copies of it would drift, so it lives here rather than in the CLI.
public static class AssetCategory
{
    private static readonly (string Name, string Archive)[] Pairs =
    [
        ("Levels", "levels.arc"),
        ("QuickDatas", "quickdat.arc"),
        ("Characters", "characte.arc"),
        ("Models", "models.arc"),
        ("Animations", "animatio.arc"),
        ("Fonts", "fonts.arc"),
        ("Movies", "movies.arc"),
        ("ParticleTypes", "particle.arc"),
        ("Shaders", "shaders.arc"),
        ("Textures", "textures.arc"),
        ("Sounds", "sounds.arc"),
        ("Binaries", "binaries.arc"),
        ("Samples", "samples.arc"),
        ("AudioStreams", "audiostr.arc"),
        ("Scripts", "scripts.arc"),
        ("Datasets", "datasets.arc"),
    ];

    public static IReadOnlyList<(string Name, string Archive)> All => Pairs;

    // Accepts a file name or a bare stem, with or without the .arc extension, and any casing,
    // because the four platform trees disagree on all three: the GameCube writes ANIMATIO.ARC and
    // the Wii writes f_textur.arc for a language variant of the same category.
    public static string? ForArchiveFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return null;

        string stem = Path.GetFileNameWithoutExtension(fileName);
        if (stem.Length == 0)
            return null;

        // The Wii's language variants truncate a second time: f_datase.arc is f_ plus the first
        // six letters of datasets, so the total stays eight. Stripping the prefix leaves a prefix
        // of the real stem rather than the whole of it, so the remainder is matched as one. No
        // known stem is a prefix of another, so the match is unambiguous.
        if (stem.Length > 1 && char.IsLetter(stem[0]) && stem.Contains('_') && !Known(stem))
        {
            string remainder = stem[2..];
            foreach ((string name, string archive) in Pairs)
            {
                if (Path.GetFileNameWithoutExtension(archive).StartsWith(remainder, StringComparison.OrdinalIgnoreCase))
                    return name;
            }

            return null;
        }

        foreach ((string name, string archive) in Pairs)
        {
            if (string.Equals(stem, Path.GetFileNameWithoutExtension(archive), StringComparison.OrdinalIgnoreCase))
                return name;
        }

        return null;

        static bool Known(string candidate) =>
            Pairs.Any(pair => string.Equals(candidate, Path.GetFileNameWithoutExtension(pair.Archive), StringComparison.OrdinalIgnoreCase));
    }

    public static string? ArchiveFileNameFor(string? category)
    {
        if (string.IsNullOrWhiteSpace(category))
            return null;

        foreach ((string name, string archive) in Pairs)
        {
            if (string.Equals(name, category, StringComparison.OrdinalIgnoreCase))
                return archive;
        }

        return null;
    }
}
