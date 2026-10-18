using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Export;
using Gizmo86.Core.Images;

namespace Gizmo86.Core.Tests.Export;

// What "the export preserved the game" has to mean, stated as assertions rather than as a claim:
// a whole-game export is re-read from disk and compared to the install, one asset at a time, and
// every difference is reported. The fixture is synthetic and tiny so the four outcomes can each be
// produced on purpose; the install itself is covered by the [GameFact] at the bottom.
public sealed class PreservationVerifierTests : IDisposable
{
    private readonly string _root;
    private readonly string _data;
    private readonly string _out;

    // Two archive entries and all four non-archives, so the counts below are 2 + 4 = 6 assets and
    // the four codec round trips have something to run against. The two entries deliberately share
    // one storedCrc: storedCrc is a global asset identity, not a checksum, and a verifier that
    // keyed on it would merge these two into one and report the other as extra.
    private const int ExpectedAssets = 6;
    private const int ExpectedStandaloneImages = 4;

    public PreservationVerifierTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "gizmo-verify-" + Guid.NewGuid().ToString("N"));
        _data = Path.Combine(_root, "data");
        _out = Path.Combine(_root, "out");
        Directory.CreateDirectory(_data);
        WriteArchive("textures.arc",
            ("body", 0x0BADF00Du, Payload(0x11, 64)),
            ("head", 0x0BADF00Du, Payload(0x22, 32)));
        WriteBitmap("brush.arc", 4, 4);
        WriteBitmap("Splash.arc", 4, 4);
        WriteGreyscale("damp.arc", 4, 4, 0x33);
        WriteGreyscale("fade.arc", 4, 4, 0x44);
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    [Fact]
    public void AFreshExportOfEveryGameAssetIsReportedMatched()
    {
        PreservationReport report = ExportThenVerify();

        Assert.Equal(ExpectedAssets, report.Total);
        Assert.Equal(ExpectedAssets, report.Matched);
        Assert.Equal(0, report.Mismatched);
        Assert.Equal(0, report.Missing);
        Assert.Equal(0, report.Extra);
        Assert.Equal(ExpectedStandaloneImages, report.RoundTripsChecked);
        Assert.Empty(report.Problems);
        Assert.True(report.IsClean);

        // matched + mismatched + missing partitions the install, so a count that does not add up
        // would mean a file was compared against nothing and still counted.
        Assert.Equal(report.Total, report.Matched + report.Mismatched + report.Missing);
    }

    [Fact]
    public void AFlippedByteInAnExportedEntryIsReportedMismatchedByName()
    {
        Export();
        FlipOneByte(Path.Combine(_out, "Textures", "body"));

        PreservationReport report = PreservationVerifier.Verify(_data, _out);

        PreservationProblem problem = Assert.Single(report.Problems);
        Assert.Equal(PreservationProblemKind.Mismatched, problem.Kind);
        Assert.Equal("Textures/body", problem.File);
        Assert.NotNull(problem.ExpectedSha256);
        Assert.NotNull(problem.ActualSha256);
        Assert.NotEqual(problem.ExpectedSha256, problem.ActualSha256);
        Assert.Equal(1, report.Mismatched);
        Assert.Equal(ExpectedAssets - 1, report.Matched);
        Assert.False(report.IsClean);
    }

    [Fact]
    public void EveryDifferenceIsReportedRatherThanOnlyTheFirst()
    {
        // The point of collecting problems instead of throwing on the first one: a run that stops
        // at the first difference tells the user one problem when there are two, and the second is
        // the one they would then have to re-run to find.
        Export();
        FlipOneByte(Path.Combine(_out, "Textures", "body"));
        FlipOneByte(Path.Combine(_out, "Images", "brush.arc"));

        var notes = new List<string>();
        PreservationReport report = PreservationVerifier.Verify(_data, _out, notes.Add);

        Assert.Equal(2, report.Mismatched);
        Assert.Equal(new[] { "Images/brush.arc", "Textures/body" },
            report.Problems.Select(p => p.File).Order(StringComparer.Ordinal).ToArray());
        // The exporter's own channel, reused rather than a second reporting path invented here.
        Assert.Equal(2, notes.Count(n => n.Contains("MISMATCH", StringComparison.Ordinal)));
        Assert.Contains(notes, n => n.Contains("Textures/body", StringComparison.Ordinal));
        Assert.Contains(notes, n => n.Contains("Images/brush.arc", StringComparison.Ordinal));
    }

    [Fact]
    public void ADeletedExportedFileIsReportedMissingRatherThanMismatched()
    {
        // Three states a user has to be able to tell apart: present and different, absent, and
        // present without a game file behind it. A deletion reported as a mismatch would send them
        // looking for a corrupted file that is not there.
        Export();
        File.Delete(Path.Combine(_out, "Textures", "head"));

        PreservationReport report = PreservationVerifier.Verify(_data, _out);

        PreservationProblem problem = Assert.Single(report.Problems);
        Assert.Equal(PreservationProblemKind.Missing, problem.Kind);
        Assert.Equal("Textures/head", problem.File);
        Assert.NotNull(problem.ExpectedSha256);
        Assert.Null(problem.ActualSha256);
        Assert.Equal(1, report.Missing);
        Assert.Equal(0, report.Mismatched);
        Assert.Equal(0, report.Extra);
    }

    [Fact]
    public void AGameFileTheExportNeverProducedIsReportedMissing()
    {
        // The other half of "missing", and the one the pre-preservation exporter actually hit: the
        // file is in the install, the manifest has no row for it, so nothing on disk was ever
        // compared against anything. A verifier that only walked the export could not see this.
        Export();
        string manifestPath = Path.Combine(_out, "manifest.json");
        ExportManifest manifest = ExportManifestJson.Deserialize(File.ReadAllBytes(manifestPath));
        manifest = manifest with { Artifacts = manifest.Artifacts.Where(a => a.EntryName != "brush.arc").ToArray() };
        File.WriteAllBytes(manifestPath, ExportManifestJson.Serialize(manifest));

        PreservationReport report = PreservationVerifier.Verify(_data, _out);

        PreservationProblem problem = Assert.Single(report.Problems);
        Assert.Equal(PreservationProblemKind.Missing, problem.Kind);
        Assert.Equal("Images/brush.arc", problem.File);
        Assert.Equal(1, report.Missing);
    }

    [Fact]
    public void AFileInTheExportThatNoGameAssetClaimsIsReportedExtra()
    {
        Export();
        string stray = Path.Combine(_out, "Textures", "leftover.bin");
        File.WriteAllBytes(stray, Payload(0x55, 16));

        PreservationReport report = PreservationVerifier.Verify(_data, _out);

        PreservationProblem problem = Assert.Single(report.Problems);
        Assert.Equal(PreservationProblemKind.Extra, problem.Kind);
        Assert.Equal("Textures/leftover.bin", problem.File);
        Assert.Null(problem.ExpectedSha256);
        Assert.Equal(Sha256File(stray), problem.ActualSha256);
        Assert.Equal(1, report.Extra);
        // The exporter's own bookkeeping file is not a game file, and flagging it would make a
        // clean run permanently non-clean.
        Assert.DoesNotContain(report.Problems, p => p.File == "manifest.json");
    }

    [Fact]
    public void TwoEntriesThatShareOneStoredCrcAreVerifiedIndependently()
    {
        // storedCrc has two meanings and only one of them is a checksum. On an archive-entry row it
        // is the entry's CRC as the archive table records it, which is a global asset identity and
        // is not reproducible from the payload. The fixture's two entries share one value, so a
        // verifier that compared, grouped or looked anything up by storedCrc would collapse them.
        // This test is the guard: the comparison is by SHA-256 of two independently read files.
        PreservationReport report = ExportThenVerify();

        Assert.Equal(ExpectedAssets, report.Matched);
        Assert.Empty(report.Problems);
    }

    [Fact]
    public void AFileTheCodecCannotReproduceIsReportedAsARoundTripFailure()
    {
        // The file itself is still preserved - a raw copy, byte for byte - so this is a codec
        // failure and not a preservation failure, and the report has to keep the two apart. Width
        // 3 is chosen because it is the smallest width whose row needs padding: BmpWriter zero-
        // fills the padding it writes and BmpImage.Decode skips the padding it reads, so a
        // non-zero padding byte is exactly the kind of file the codec cannot reproduce.
        WriteBitmap("Splash.arc", 3, 3, dirtyRowPadding: true);

        PreservationReport report = ExportThenVerify();

        PreservationProblem problem = Assert.Single(report.Problems);
        Assert.Equal(PreservationProblemKind.CodecRoundTrip, problem.Kind);
        Assert.Equal("Images/Splash.arc", problem.File);
        // The byte comparison passed, so the asset is counted matched and the export is still
        // faithful; only the codec round trip failed.
        Assert.Equal(ExpectedAssets, report.Matched);
        Assert.Equal(0, report.Mismatched);
        Assert.False(report.IsClean);
    }

    [Fact]
    public void AVerifyRunNeedsTheManifestThatSaysWhichFileAnswersForWhichAsset()
    {
        Export();
        File.Delete(Path.Combine(_out, "manifest.json"));

        FileNotFoundException error = Assert.Throws<FileNotFoundException>(
            () => PreservationVerifier.Verify(_data, _out));
        Assert.Contains("manifest.json", error.Message);
    }

    // Scoped to what this repository reads: the 16,322 entries of the sixteen archives plus the
    // four non-archives. Game\data also holds 2,137 files outside that scope - 2,061 .geb under
    // Geb\, 68 .dee under Dee\, 6 .smo under smo\, plus index.ind and an .ico, 338 MB in all. The
    // walk is deliberately non-recursive over top-level .arc files, so none of those is exported
    // or verified. Naming the scope in the fact name keeps it from reading as a claim about the
    // whole directory.
    [GameFact]
    public void EveryArchivedAssetAndNonArchiveMatchesTheInstallAndTheFourNonArchivesRoundTrip()
    {
        // The acceptance criterion, against the real bytes. 16,326 is 16,322 archive entries plus
        // the four files the game keeps behind .arc names; if this returns 16,322 the exporter is
        // still dropping them. The install is opened read-only throughout and everything written
        // lands under the temp root.
        var fixture = GameFixture.Discover();
        string dataDirectory = Path.Combine(fixture.Root!, "Game", "data");
        string exportDirectory = Path.Combine(Path.GetTempPath(), "gizmo-live-verify-" + Guid.NewGuid().ToString("N"));
        try
        {
            AssetExporter.Export(dataDirectory, exportDirectory, new ExportOptions(false, false, WriteManifest: true), cancellationToken: TestContext.Current.CancellationToken);

            PreservationReport report = PreservationVerifier.Verify(dataDirectory, exportDirectory);

            Assert.Equal(16_326, report.Total);
            Assert.Equal(16_326, report.Matched);
            Assert.Equal(0, report.Mismatched);
            Assert.Equal(0, report.Missing);
            Assert.Equal(0, report.Extra);
            Assert.Equal(4, report.RoundTripsChecked);
            Assert.True(report.IsClean, string.Join("; ", report.Problems.Select(p => p.Detail)));
        }
        finally
        {
            if (Directory.Exists(exportDirectory)) Directory.Delete(exportDirectory, recursive: true);
        }
    }

    // fixture helpers -------------------------------------------------------------

    private PreservationReport ExportThenVerify()
    {
        Export();
        return PreservationVerifier.Verify(_data, _out);
    }

    private void Export() =>
        AssetExporter.Export(_data, _out, new ExportOptions(WritePng: false, WriteDds: false, WriteManifest: true), cancellationToken: TestContext.Current.CancellationToken);

    private void WriteArchive(string name, params (string Name, uint Crc, byte[] Payload)[] items)
    {
        using var destination = File.Create(Path.Combine(_data, name));
        ArcArchiveWriter.Write(destination,
            items.Select(x => new ArcWriteEntry(x.Name, x.Payload.Length, x.Crc, 0)).ToArray(),
            blockSize: 1,
            entryName => new MemoryStream(items.Single(x => x.Name == entryName).Payload, writable: false));
    }

    // Built through the repository's own writer, so the fixture is a file the codec accepts rather
    // than a claim that it does. dirtyRowPadding overwrites the bytes between a row's last pixel
    // and the next four-byte boundary, which is the one part of a bitmap this codec cannot carry.
    private void WriteBitmap(string name, int width, int height, bool dirtyRowPadding = false)
    {
        var rgba = new byte[width * height * 4];
        for (int pixel = 0; pixel < width * height; pixel++)
        {
            rgba[pixel * 4] = (byte)(pixel * 37);
            rgba[pixel * 4 + 1] = (byte)(pixel * 91);
            rgba[pixel * 4 + 2] = (byte)(pixel * 13);
            rgba[pixel * 4 + 3] = 0xFF;
        }

        byte[] file = BmpWriter.Write24(BmpImage.Create(width, height, rgba));
        if (dirtyRowPadding)
        {
            int stride = BmpWriter.RowStride(width);
            for (int at = BmpWriter.PixelOffset + (width * 3); at < BmpWriter.PixelOffset + stride; at++)
                file[at] = 0xAB;
        }

        File.WriteAllBytes(Path.Combine(_data, name), file);
    }

    private void WriteGreyscale(string name, int width, int height, byte seed)
    {
        var levels = new byte[width * height];
        for (int i = 0; i < levels.Length; i++)
            levels[i] = (byte)(seed + i);

        File.WriteAllBytes(Path.Combine(_data, name), GreyscaleWriter.Write(GreyscaleImage.Create(width, height, levels)));
    }

    private static byte[] Payload(byte seed, int length)
    {
        var bytes = new byte[length];
        for (int i = 0; i < length; i++)
            bytes[i] = (byte)(seed + i * 7);
        return bytes;
    }

    private static string Sha256File(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static void FlipOneByte(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        bytes[0] ^= 0xFF;
        File.WriteAllBytes(path, bytes);
    }
}
