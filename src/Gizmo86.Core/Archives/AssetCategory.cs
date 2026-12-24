namespace Gizmo86.Core.Archives;

// The one place that knows which archive holds which category, and which file in the data
// directory is not an archive at all.
//
// The game truncates archive names to eight characters, so the archive mapping cannot be derived:
// it is "Animations" -> animatio.arc by dropping the trailing s and taking eight letters, and
// "Fonts" -> fonts.arc by keeping the plural and all five. Every consumer needs the same table,
// and two copies of it would drift, so it lives here rather than in the CLI.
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

    // The data directory also holds four files that are not archives: two 24-bit Windows bitmaps
    // and two 8-bit Targa 2.0 images, each wearing the .arc extension the game loads them through.
    // They are matched by name rather than sniffed, because an .arc opens with a little-endian
    // entry count and no leading bytes rule out a file that merely begins "BM"; a recogniser that
    // can tell them apart belongs with the codecs that read them, and a name that is wrong here
    // costs a file rather than a decode. These are the names the PC install ships: Splash.arc is
    // capitalised and the other three are not, so the match folds case the way the archive
    // table's does.
    private static readonly string[] StandaloneImages =
        ["brush.arc", "Splash.arc", "damp.arc", "fade.arc"];
    private static readonly IReadOnlyList<string> ReadOnlyStandaloneImages = Array.AsReadOnly(StandaloneImages);

    // One category for all four, not one per format. A category here says what a file is inside
    // the game, and these four are the game's own standalone display images; which codec reads
    // one is a separate question, and the artifact already records what the exporter wrote. A
    // category per format would split four files across two nearly empty directories and give
    // the exporter two names for the same thing.
    public const string ImagesCategory = "Images";

    public static IReadOnlyList<string> StandaloneImageFileNames => ReadOnlyStandaloneImages;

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

    // Accepts a file name or a bare stem, as ForArchiveFileName does, so a caller can name one of
    // the four the same way it names an archive. Null for everything else, including every one of
    // the sixteen archives: a file the game does not ship as a standalone image has no category
    // here, which is what keeps a corrupt .arc out of the export rather than filed as an image.
    public static string? ForStandaloneImageFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return null;

        string stem = Path.GetFileNameWithoutExtension(fileName);
        if (stem.Length == 0)
            return null;

        foreach (string image in StandaloneImages)
        {
            if (string.Equals(fileName, image, StringComparison.OrdinalIgnoreCase)
                || string.Equals(stem, Path.GetFileNameWithoutExtension(image), StringComparison.OrdinalIgnoreCase))
                return ImagesCategory;
        }

        return null;
    }
}
