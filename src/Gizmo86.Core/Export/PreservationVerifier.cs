using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Images;

namespace Gizmo86.Core.Export;

// The four ways one export can fail to be a faithful mirror of an install, kept apart because
// they mean different things to whoever has to fix them.
public enum PreservationProblemKind
{
    // Present in both, different bytes.
    Mismatched,

    // The install has it and the export did not produce it: no artifact, or no file at the path the
    // artifact names.
    Missing,

    // In the export with no game file behind it.
    Extra,

    // The file is preserved byte for byte, but decoding and re-encoding it through the codec this
    // repository would use to write it back does not reproduce the install. A codec failure, not a
    // preservation failure, and the two are counted apart on purpose.
    CodecRoundTrip,
}

// One difference, named. ExpectedSha256 is the install's own bytes and ActualSha256 is the file the
// export wrote; either is null where there is nothing on that side to hash, which is what tells a
// missing file apart from a mismatched one and an extra file apart from a missing one.
public sealed record PreservationProblem(
    PreservationProblemKind Kind,
    string File,
    string? ExpectedSha256,
    string? ActualSha256,
    string Detail);

// Total is the install's own count: the assets the game has. Matched, mismatched and missing
// partition it, because every one of those assets was either compared and agreed, compared and
// disagreed, or never appeared. Extra counts files in the export that no game asset claims, so it
// sits outside the partition - an extra file is not an install asset that went wrong. IsClean is the
// one question a caller has, and it is asked of the problems rather than of the counts so that a
// codec round-trip failure cannot hide behind a full set of matched files.
public sealed record PreservationReport(
    int Total,
    int Matched,
    int Mismatched,
    int Missing,
    int Extra,
    int RoundTripsChecked,
    IReadOnlyList<PreservationProblem> Problems)
{
    public bool IsClean => Problems.Count == 0;
}

// Proves an export is a faithful mirror of an install, by re-reading both sides and comparing them.
//
// It does not export. It compares an export that has already been written, which is what makes it
// able to report a tampered, truncated or incomplete one: a verifier that produced the export it
// then checked could only ever confirm itself. The `gizmo86 verify` verb calls this on an existing export. Tests create their
// exports separately before checking or deliberately corrupting them.
//
// The comparison is by SHA-256 of two independently read files, and never by an artifact's
// storedCrc. That column has two meanings and only one of them is a checksum: on an archive-entry
// row it is the entry's CRC as the archive table records it, a global asset identity that is not
// reproducible from the payload, and on the four whole-file rows it is CRC-32/ISO-HDLC of the
// file. Reading it as a checksum would be right for 16,322 rows and wrong for the four that matter
// most, so this type does not read it at all. The same two-meanings note is in ExportManifestJson
// and in docs/formats/arc.md, and the two have to agree with each other.
//
// Every difference is collected rather than thrown, because a run that stops at the first one
// reports a problem the user then has to re-run to find the rest of.
public static class PreservationVerifier
{
    private const string ManifestFileName = "manifest.json";

    public static PreservationReport Verify(string dataDirectory, string exportDirectory, Action<string>? note = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);

        ExportManifest manifest = ReadManifest(exportDirectory);

        // The install, re-read here rather than taken from the manifest: the manifest is the
        // exporter's own account of the run, and a verifier that believed it could not catch an
        // exporter that hashed the wrong bytes. Every archive is streamed end to end on every call,
        // the largest being datasets.arc at 508,971,491 bytes and models.arc at 236,917,119, so
        // this is the expensive half and the honest one.
        var expected = new List<ExpectedAsset>();
        var standalone = new List<string>();
        ReadInstall(dataDirectory, expected, standalone);

        var problems = new List<PreservationProblem>();
        int matched = 0, mismatched = 0, missing = 0, extra = 0;
        Dictionary<(string Category, string EntryName), ExportArtifact> written = RawArtifacts(manifest, exportDirectory, problems, note, ref extra);

        var installed = new HashSet<(string Category, string EntryName)>();
        foreach (ExpectedAsset asset in expected)
        {
            installed.Add(asset.Key);
            if (!written.TryGetValue(asset.Key, out ExportArtifact? artifact))
            {
                missing++;
                Report(problems, note, new PreservationProblem(
                    PreservationProblemKind.Missing, $"{asset.Key.Category}/{asset.Key.EntryName}",
                    asset.Sha256, null,
                    "the install holds this asset and the export recorded no raw file for it"));
                continue;
            }

            string path = Path.Combine(exportDirectory, artifact.RelativePath);
            if (!File.Exists(path))
            {
                missing++;
                Report(problems, note, new PreservationProblem(
                    PreservationProblemKind.Missing, artifact.RelativePath, asset.Sha256, null,
                    "the manifest records this file and no file is at that path"));
                continue;
            }

            string actual = Sha256(path);
            if (string.Equals(actual, asset.Sha256, StringComparison.Ordinal))
            {
                matched++;
                continue;
            }

            mismatched++;
            Report(problems, note, new PreservationProblem(
                PreservationProblemKind.Mismatched, artifact.RelativePath, asset.Sha256, actual,
                "the exported bytes are not the bytes in the install"));
        }

        foreach (ExportArtifact artifact in written.Values.Where(a => !installed.Contains((a.Category, a.EntryName))))
        {
            extra++;
            Report(problems, note, new PreservationProblem(
                PreservationProblemKind.Extra, artifact.RelativePath, null, Sha256IfPresent(Path.Combine(exportDirectory, artifact.RelativePath)),
                "the export wrote a raw file for an asset the install does not hold"));
        }

        extra += ReportUnrecordedFiles(exportDirectory, manifest, expected, problems, note);
        int roundTrips = CheckCodecRoundTrips(dataDirectory, standalone, problems, note);

        return new PreservationReport(expected.Count, matched, mismatched, missing, extra, roundTrips, problems);
    }

    // The export's raw files, keyed by the asset each answers for. Decoded artifacts are left out
    // entirely rather than counted as extra: a PNG is not a game file, but it is a declared product
    // of the same run, and a verify pointed at a png export should not drown in derivatives.
    private static Dictionary<(string Category, string EntryName), ExportArtifact> RawArtifacts(
        ExportManifest manifest, string exportDirectory, List<PreservationProblem> problems, Action<string>? note, ref int extra)
    {
        var written = new Dictionary<(string Category, string EntryName), ExportArtifact>();
        foreach (ExportArtifact artifact in manifest.Artifacts)
        {
            if (!string.Equals(artifact.Format, ExportConversions.FormatRaw, StringComparison.Ordinal))
                continue;

            if (written.TryAdd((artifact.Category, artifact.EntryName), artifact))
                continue;

            // Two raw rows for one asset means the run recorded the same file twice. The first row
            // keeps the pairing and the second is a file the install cannot account for.
            extra++;
            Report(problems, note, new PreservationProblem(
                PreservationProblemKind.Extra, artifact.RelativePath, null, Sha256IfPresent(Path.Combine(exportDirectory, artifact.RelativePath)),
                $"a second raw artifact claims {artifact.Category}/{artifact.EntryName}, which the first row already claims"));
        }

        return written;
    }

    // A file under the export that no artifact claims, which for a raw export means a file the
    // install does not hold - except when it is where a game asset's own file belongs. Those two
    // conditions have to stay disjoint, because a manifest row that was never written describes one
    // file that is simultaneously the install's asset with no export and a file nothing claims, and
    // reporting it under both labels would be the same problem counted twice with opposite wording.
    // The install's expected path is the exporter's Category/entryName, which is exact except for an
    // entry whose name collided in its category directory and took a _2 suffix - and such a file is
    // claimed by its own row, so it never reaches this loop.
    //
    // Compared through a fold rather than the literal name, because the exporter writes some entry
    // names verbatim and a filesystem that drops a trailing space or dot stores them under the
    // stripped spelling; see docs/formats/arc.md on entry names and the filesystem. The fold is only
    // ever used to decide whether a file is accounted for - the bytes compared are read through the
    // artifact's own literal path, which is the path the exporter wrote and the only one that
    // resolves on every platform.
    private static int ReportUnrecordedFiles(
        string exportDirectory, ExportManifest manifest, List<ExpectedAsset> expected,
        List<PreservationProblem> problems, Action<string>? note)
    {
        if (!Directory.Exists(exportDirectory))
            return 0;

        var claimed = new HashSet<string>(manifest.Artifacts.Select(a => Fold(a.RelativePath)), StringComparer.Ordinal);
        var owned = new HashSet<string>(
            expected.Select(a => Fold($"{a.Key.Category}/{a.Key.EntryName}")), StringComparer.Ordinal);
        int extra = 0;
        foreach (string file in Directory.EnumerateFiles(exportDirectory, "*", SearchOption.AllDirectories))
        {
            // '/' on every platform, because that is the manifest's own convention and the only
            // spelling that compares the two sides identically on Windows and on Linux.
            string relative = Path.GetRelativePath(exportDirectory, file)
                .Replace('\\', '/')
                .Replace(Path.DirectorySeparatorChar, '/');

            // The manifest is the exporter's own record of the run, not a game asset. At the root
            // only: a category file that happens to be called manifest.json is somebody's data.
            if (string.Equals(relative, ManifestFileName, StringComparison.OrdinalIgnoreCase) && !relative.Contains('/'))
                continue;

            if (claimed.Contains(Fold(relative)) || owned.Contains(Fold(relative)))
                continue;

            extra++;
            Report(problems, note, new PreservationProblem(
                PreservationProblemKind.Extra, relative, null, Sha256(file),
                "the export directory holds this file and no game asset accounts for it"));
        }

        return extra;
    }

    // Every file the game keeps behind an .arc name, decoded and written back through the codec this
    // repository would use to save a replacement, compared to the install byte for byte. The
    // codecs reproduce the header fields the file declares rather than recomputing them, because
    // the game is inconsistent about them, so this check is over the whole file and not just the
    // pixels.
    //
    // It cannot settle the greyscale row order. A decoder and a writer that agreed on the wrong
    // order would round-trip exactly, so a green result here is evidence the codec is lossless and
    // nothing at all about which way up the game draws those rows. That stays an open question in
    // docs/formats/arc.md; the origin bit in the descriptor is the only evidence either way.
    private static int CheckCodecRoundTrips(
        string dataDirectory, List<string> standalone, List<PreservationProblem> problems, Action<string>? note)
    {
        int checkedCount = 0;
        foreach (string name in standalone)
        {
            checkedCount++;
            string file = $"{AssetCategory.ImagesCategory}/{name}";
            byte[] original = File.ReadAllBytes(Path.Combine(dataDirectory, name));

            byte[] reEncoded;
            try
            {
                reEncoded = ReEncode(original);
            }
            catch (Exception error) when (error is BmpFormatException or GreyscaleFormatException or ArgumentException)
            {
                Report(problems, note, new PreservationProblem(
                    PreservationProblemKind.CodecRoundTrip, file, Sha256(original), null,
                    $"the codec would not read it: {error.Message}"));
                continue;
            }

            if (original.AsSpan().SequenceEqual(reEncoded))
                continue;

            Report(problems, note, new PreservationProblem(
                PreservationProblemKind.CodecRoundTrip, file, Sha256(original), Sha256(reEncoded),
                $"decoding and re-encoding it does not reproduce the file: {Difference(original, reEncoded)}"));
        }

        return checkedCount;
    }

    // Which codec a non-archive needs is read off its own first two bytes rather than off its name,
    // so a fifth non-archive the game ever ships is classified by what it is instead of by a list
    // this type would have to be taught. "BM" is the bitmap magic; everything else the exporter
    // filed under Images is the greyscale shape, and GreyscaleImage refuses anything that is not it.
    private static byte[] ReEncode(byte[] file)
    {
        if (file.Length >= 2 && file[0] == (byte)'B' && file[1] == (byte)'M')
        {
            BmpImage bitmap = BmpImage.Decode(file);
            return BmpWriter.Write24(bitmap);
        }

        GreyscaleImage greyscale = GreyscaleImage.Decode(file);
        return GreyscaleWriter.Write(greyscale);
    }

    // The install, read here rather than through the exporter. An .arc that reads is walked entry by
    // entry and each payload hashed where it sits; an .arc that does not read is a non-archive, and
    // it is hashed whole only when AssetCategory names it - the same rule the exporter applies, so a
    // corrupt .arc neither side files is skipped here rather than becoming a game asset.
    private static void ReadInstall(string dataDirectory, List<ExpectedAsset> expected, List<string> standalone)
    {
        foreach (string path in Directory.EnumerateFiles(dataDirectory, "*.arc").OrderBy(path => path, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(path);
            if (name is null)
                continue;

            try
            {
                using var file = File.OpenRead(path);
                var reader = new ArcArchiveReader(file);
                ArcArchive archive = reader.Read(name);
                string category = AssetCategory.ForArchiveFileName(name) ?? Path.GetFileNameWithoutExtension(name);
                foreach (ArcEntry entry in archive.Entries)
                {
                    string sha;
                    using (Stream payload = reader.OpenEntry(entry))
                        sha = Sha256(payload);
                    expected.Add(new ExpectedAsset((category, entry.Name), sha));
                }
            }
            // The same set GameDataCatalog catches, because this is the same read of the same
            // directory: a file the archive reader refuses is a non-archive or a corrupt archive,
            // and the two are told apart by the name check below rather than by the exception.
            catch (Exception error) when (error is ArcFormatException or ArgumentException or IOException or UnauthorizedAccessException or EndOfStreamException)
            {
                if (AssetCategory.ForStandaloneImageFileName(name) is null)
                    continue;

                expected.Add(new ExpectedAsset((AssetCategory.ImagesCategory, name), Sha256(path)));
                standalone.Add(name);
            }
        }
    }

    // A precondition rather than a difference: without the manifest there is no way to tell which
    // file on disk answers for which game asset, because the mirror layout is the exporter's naming
    // and a name is not its own identity - a trailing space in an entry name is one the filesystem
    // may have dropped on the way in. Reporting that as 16,326 missing files would be a confident
    // answer to a question nobody asked.
    private static ExportManifest ReadManifest(string exportDirectory)
    {
        string path = Path.Combine(exportDirectory, ManifestFileName);
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                $"{path} does not exist, so there is nothing to verify. verify compares an export that has already been written, and the manifest is what says which file answers for which game asset; export into {exportDirectory} without --no-manifest first.",
                path);
        }

        return ExportManifestJson.Deserialize(File.ReadAllBytes(path));
    }

    // Problems are collected and reported through the exporter's own note channel rather than
    // through a logging framework, so a caller that already prints the exporter's notes prints these
    // too. The report is still the authority: the channel is for showing a difference the moment it
    // is found, which matters on a run that streams the whole install twice.
    private static void Report(List<PreservationProblem> problems, Action<string>? note, PreservationProblem problem)
    {
        problems.Add(problem);
        note?.Invoke(Describe(problem));
    }

    private static string Describe(PreservationProblem problem)
    {
        string kind = problem.Kind switch
        {
            PreservationProblemKind.Mismatched => "MISMATCH",
            PreservationProblemKind.Missing => "MISSING",
            PreservationProblemKind.Extra => "EXTRA",
            PreservationProblemKind.CodecRoundTrip => "ROUNDTRIP",
            _ => problem.Kind.ToString().ToUpperInvariant(),
        };

        string hashes = (problem.ExpectedSha256, problem.ActualSha256) switch
        {
            (not null, not null) => $" install {problem.ExpectedSha256} / export {problem.ActualSha256}",
            (not null, null) => $" install {problem.ExpectedSha256} / export none",
            (null, not null) => $" install none / export {problem.ActualSha256}",
            _ => string.Empty,
        };

        return $"{kind} {problem.File}:{hashes} - {problem.Detail}";
    }

    // Case and a trailing space or dot, folded for one purpose only: deciding whether a file the
    // export directory lists is one an artifact already claims. Never used to open a file, and never
    // used to build a name - the artifact's own relativePath is the path the bytes are read through.
    private static string Fold(string relativePath) => relativePath.TrimEnd(' ', '.').ToUpperInvariant();

    private static string Sha256(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
    }

    private static string Sha256(Stream stream) =>
        Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();

    private static string Sha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static string? Sha256IfPresent(string path) => File.Exists(path) ? Sha256(path) : null;

    // Where two files stop agreeing, named so the message says which kind of difference it is. A
    // codec that returns a different number of bytes fails differently from one that returns the
    // same number with a different one, and "byte N differs" would be false in the first case.
    private static string Difference(byte[] left, byte[] right)
    {
        for (int i = 0; i < Math.Min(left.Length, right.Length); i++)
            if (left[i] != right[i]) return $"byte {i} is 0x{left[i]:X2} and we wrote 0x{right[i]:X2}";

        return $"we wrote {right.Length} bytes and the file is {left.Length}";
    }

    private sealed record ExpectedAsset((string Category, string EntryName) Key, string Sha256);
}
