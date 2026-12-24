using System.Buffers.Binary;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Catalog;
using Gizmo86.Core.Export;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Tests.Export;

public sealed class AssetExporterTests : IDisposable
{
    private readonly string _root;
    private readonly string _data;
    private readonly string _out;

    public AssetExporterTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "gizmo-export-" + Guid.NewGuid().ToString("N"));
        _data = Path.Combine(_root, "data");
        _out = Path.Combine(_root, "out");
        Directory.CreateDirectory(_data);
        WriteArchive("textures.arc", ("quickclaw_body", Txfl(8, 8, writeAlpha: false), 0x5BD8A6CCu));
        WriteArchive("fonts.arc", ("systemfont", new byte[] { 9, 8, 7 }, 2u));
        // The real movies.arc is 0 bytes and reads as an empty archive, so the fixture carries
        // that case too: a category that exists, reads fine, and holds nothing. It contributes no
        // artifact to any other test here, so nothing above changes meaning.
        WriteArchive("movies.arc");
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    // The category the empty archive is filed under, read back out of the catalog rather than
    // written here: the name comes from AssetCategory's table, and hardcoding "Movies" would make
    // the tests below fail (or worse, pass for the wrong reason) if that table ever changes.
    // "Read without a note" is what separates it from a file the catalog could not read: one of
    // those also holds no entries, and it holds none because it is not an archive at all.
    private string EmptyCategory => GameDataCatalog.Discover(_data)
        .Single(d => d.Note is null && !d.IsStandaloneImage && d.Entries.Count == 0).Category!;

    private static byte[] Txfl(int w, int h, bool writeAlpha)
    {
        var rgba = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            rgba[i * 4] = (byte)((i * 37) % 256);
            rgba[i * 4 + 1] = (byte)((i * 91) % 256);
            rgba[i * 4 + 2] = (byte)((i * 13) % 256);
            rgba[i * 4 + 3] = writeAlpha && i % 3 == 0 ? (byte)0 : byte.MaxValue;
        }
        return TxflCodec.EncodeDxt1(rgba, w, h, "probe", writeAlpha);
    }

    [Fact]
    public void ExistingDestinationIsNeverOverwritten()
    {
        Directory.CreateDirectory(_out);
        string sentinel = Path.Combine(_out, "keep.txt");
        File.WriteAllText(sentinel, "original");
        Assert.Throws<IOException>(() => AssetExporter.Export(_data, _out, new(false, false), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("original", File.ReadAllText(sentinel));
        Assert.Single(Directory.EnumerateFiles(_out));
    }

    [Fact]
    public void ExistingExportCollisionRequiresExplicitConfirmation()
    {
        string target = Path.Combine(_out, "Textures", "quickclaw_body");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, "original user file");

        IReadOnlyList<string>? presented = null;
        Assert.Throws<IOException>(() => AssetExporter.Export(_data, _out,
            new ExportOptions(false, false), category: "Textures", allowExistingDestination: true,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("original user file", File.ReadAllText(target));

        Assert.Throws<OperationCanceledException>(() => AssetExporter.Export(_data, _out,
            new ExportOptions(false, false), category: "Textures", allowExistingDestination: true,
            confirmOverwrite: paths => { presented = paths; return false; },
            cancellationToken: TestContext.Current.CancellationToken));

        Assert.NotNull(presented);
        Assert.Equal(new[] { "Textures/quickclaw_body" }, presented);
        Assert.Equal("original user file", File.ReadAllText(target));
        Assert.Empty(Directory.EnumerateDirectories(_root, ".gizmo-export-*"));
    }

    [Fact]
    public void ConfirmedExportCollisionReplacesOnlyAfterApproval()
    {
        string target = Path.Combine(_out, "Textures", "quickclaw_body");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, "original user file");

        IReadOnlyList<ExportArtifact> artifacts = AssetExporter.Export(_data, _out,
            new ExportOptions(false, false), category: "Textures", allowExistingDestination: true,
            confirmOverwrite: paths =>
            {
                Assert.Equal(new[] { "Textures/quickclaw_body" }, paths);
                return true;
            },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Single(artifacts);
        Assert.Equal(ExtractQuickclaw(File.ReadAllBytes(Path.Combine(_data, "textures.arc"))), File.ReadAllBytes(target));
        Assert.Empty(Directory.EnumerateDirectories(_root, ".gizmo-export-*"));
    }

    [Fact]
    public void CancellationDuringExportLeavesNoPublishedOrStagedFiles()
    {
        using var cancellation = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => AssetExporter.Export(_data, _out, new(false, false),
            cancellationToken: cancellation.Token,
            progress: update => { if (update.Completed == 1) cancellation.Cancel(); }));
        Assert.False(Directory.Exists(_out));
        Assert.Empty(Directory.EnumerateDirectories(_root, ".gizmo-export-*"));
    }

    [Fact]
    public void MissingEntryDoesNotPublishPartialExport()
    {
        Assert.Throws<ArgumentException>(() => AssetExporter.Export(_data, _out, new(false, false), "Textures", "missing", cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(_out));
        Assert.Empty(Directory.EnumerateDirectories(_root, ".gizmo-export-*"));
    }

    [Fact]
    public void ExportCannotWriteIntoSourceData()
    {
        Assert.Throws<ArgumentException>(() => AssetExporter.Export(_data, Path.Combine(_data, "export"), new(false, false), cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(Path.Combine(_data, "export")));
    }

    [Fact]
    public void RawExportWritesMirrorLayoutAndRecordsSha()
    {
        // Scoped to Textures: the fixture writes two archives, so an unfiltered run yields a
        // Fonts artifact too and Assert.Single would see two.
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false),
            category: "Textures", cancellationToken: TestContext.Current.CancellationToken);
        var artifact = Assert.Single(artifacts);
        Assert.Equal(ExportConversions.FormatRaw, artifact.Format);
        Assert.Equal("Textures/quickclaw_body", artifact.RelativePath);
        Assert.Null(artifact.Conversion);
        Assert.False(artifact.AlphaDropped);
        Assert.Equal("5BD8A6CC", artifact.StoredCrc);

        byte[] written = File.ReadAllBytes(Path.Combine(_out, "Textures", "quickclaw_body"));
        Assert.Equal(ExtractQuickclaw(File.ReadAllBytes(Path.Combine(_data, "textures.arc"))), written);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(written)).ToLowerInvariant(), artifact.Sha256);
    }

    [Fact]
    public void CharacterEntriesExportAsStandaloneRigFbxAlongsideRawBytes()
    {
        byte[] payload = TinyCharacterRig();
        WriteArchive("characte.arc", ("TestRig", payload, 0x1234u));
        var notes = new List<string>();

        var artifacts = AssetExporter.Export(_data, _out,
            new ExportOptions(false, false, WriteFbx: true), category: "Characters",
            note: notes.Add, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, artifacts.Count);
        ExportArtifact raw = Assert.Single(artifacts, artifact => artifact.Format == ExportConversions.FormatRaw);
        ExportArtifact fbx = Assert.Single(artifacts, artifact => artifact.Format == ExportConversions.FormatFbx);
        Assert.Equal("Characters/TestRig", raw.RelativePath);
        Assert.Equal("Characters/TestRig.fbx", fbx.RelativePath);
        Assert.Equal(payload.Length, raw.Size);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant(), raw.Sha256);
        string text = File.ReadAllText(Path.Combine(_out, fbx.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
        Assert.Contains("Model::TestRig_skeleton", text);
        Assert.Contains("Model::Root", text);
        Assert.Contains("Model::Hand", text);
        Assert.DoesNotContain("    Geometry:", text);
        Assert.Empty(notes);
    }

    [Fact]
    public void LevelExportKeepsRawPayloadAndAddsBoundedJbspJsonTextBlockAndPartitionObj()
    {
        byte[] payload = PcJbspLevelReaderTests.BuildPartitionPayload();
        WriteArchive("levels.arc", ("test_level", payload, 0x87654321u));

        IReadOnlyList<ExportArtifact> artifacts = AssetExporter.Export(_data, _out,
            new ExportOptions(false, false, WriteJson: true, WriteText: true, WriteJbsp: true),
            category: "Levels", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(5, artifacts.Count);
        ExportArtifact raw = Assert.Single(artifacts, artifact => artifact.Format == ExportConversions.FormatRaw);
        ExportArtifact json = Assert.Single(artifacts, artifact => artifact.Format == ExportConversions.FormatJson);
        ExportArtifact text = Assert.Single(artifacts, artifact => artifact.Format == ExportConversions.FormatText);
        ExportArtifact jbsp = Assert.Single(artifacts, artifact => artifact.Format == ExportConversions.FormatJbsp);
        ExportArtifact obj = Assert.Single(artifacts, artifact => artifact.Format == ExportConversions.FormatObj);
        Assert.Equal("87654321", raw.StoredCrc);
        Assert.Equal(ExportConversions.PcJbspLevelBlock, jbsp.Conversion);
        Assert.Equal("Levels/test_level.jbsp", jbsp.RelativePath);
        Assert.Equal("Levels/test_level.jbsp.obj", obj.RelativePath);
        Assert.Equal(ExportConversions.PcJbspPartitionObj, obj.Conversion);

        Assert.Equal(payload, File.ReadAllBytes(Path.Combine(_out, raw.RelativePath)));
        PcJbspLevelMap map = PcJbspLevelReader.Read(payload, TestContext.Current.CancellationToken);
        Assert.Equal(payload.AsSpan(map.BlockOffset, map.BlockByteLength).ToArray(),
            File.ReadAllBytes(Path.Combine(_out, jbsp.RelativePath)));
        string objText = File.ReadAllText(Path.Combine(_out, obj.RelativePath));
        Assert.Contains("g jbsp_partition_0", objText, StringComparison.Ordinal);
        Assert.Contains("v 0 0 0", objText, StringComparison.Ordinal);
        Assert.Contains("f 1//1 2//2 3//3", objText, StringComparison.Ordinal);

        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(_out, json.RelativePath)));
        Assert.Equal("pcJbspLevelBlockMap", document.RootElement.GetProperty("kind").GetString());
        Assert.Equal(map.BlockOffset, document.RootElement.GetProperty("map").GetProperty("blockOffset").GetInt32());
        Assert.Equal(5, document.RootElement.GetProperty("map").GetProperty("arrays").GetArrayLength());
        Assert.Contains("full level surface", File.ReadAllText(Path.Combine(_out, text.RelativePath)), StringComparison.Ordinal);
    }

    [Fact]
    public void EmptyJbspLevelStillExportsExactBlockWithoutInventingObjGeometry()
    {
        byte[] payload = PcJbspLevelReaderTests.BuildPayload();
        WriteArchive("levels.arc", ("empty_level", payload, 0x87654322u));
        var notes = new List<string>();

        IReadOnlyList<ExportArtifact> artifacts = AssetExporter.Export(_data, _out,
            new ExportOptions(false, false, WriteJbsp: true), category: "Levels",
            note: notes.Add, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Single(artifacts, artifact => artifact.Format == ExportConversions.FormatRaw);
        Assert.Single(artifacts, artifact => artifact.Format == ExportConversions.FormatJbsp);
        Assert.DoesNotContain(artifacts, artifact => artifact.Format == ExportConversions.FormatObj);
        Assert.Contains(notes, note => note.StartsWith("SKIP jbsp OBJ Levels/empty_level:", StringComparison.Ordinal));
    }

    [Fact]
    public void SameCaseTimestampIsNeverAName()
    {
        // The manifest must carry the real stored name; storedCrc is separate. Scoped to
        // Textures so the single artifact really is the textures one - alphabetically
        // fonts.arc sorts first, so an unfiltered run would put Fonts at index 0.
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false),
            category: "Textures", cancellationToken: TestContext.Current.CancellationToken);
        Assert.All(artifacts, a => Assert.Contains(a.EntryName, a.RelativePath));
        Assert.Equal("Textures", artifacts[0].Category);
    }

    [Fact]
    public void CaseVariantEntriesNeverOverwriteEachOther()
    {
        WriteArchive("characte.arc", ("Head", byte2(1), 1u), ("head", byte2(2), 2u));
        // "characte" is the eight-character archive stem, not the category: AssetCategory
        // maps characte.arc to "Characters", so this filter only matches on the stem.
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false), category: "characte", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, artifacts.Count);
        Assert.Equal(2, artifacts.Select(a => a.RelativePath).Distinct(StringComparer.Ordinal).Count());
        string dir = Path.Combine(_out, "Characters");
        Assert.Equal(2, Directory.EnumerateFiles(dir).Count());   // observed listing: two files, never one clobbered
        // Each file's bytes are intact (proves no overwrite lost a payload).
        var payloads = new List<byte[]>();
        foreach (string file in Directory.EnumerateFiles(dir))
            payloads.Add(File.ReadAllBytes(file));
        Assert.Contains(payloads, p => p.SequenceEqual(new byte[] { 1, 1 }));
        Assert.Contains(payloads, p => p.SequenceEqual(new byte[] { 2, 2 }));
    }

    [Fact]
    public void PngExportMatchesTheDecodedTexturePixels()
    {
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(WritePng: true, false), cancellationToken: TestContext.Current.CancellationToken);
        var png = artifacts.Single(a => a.Format == ExportConversions.FormatPng);
        Assert.Equal("Textures/quickclaw_body.png", png.RelativePath);
        Assert.Equal(ExportConversions.Raster, png.Conversion);
        var texture = TxflCodec.Decode(quickclawBytes());
        var (w, h, decoded) = TestPngReader.Read(Path.Combine(_out, "Textures", "quickclaw_body.png"));
        Assert.Equal((8, 8), (w, h));
        Assert.Equal(texture.Rgba32, decoded);   // PNG is lossless: pixel-exact
    }

    [Fact]
    public void EveryWrittenFormatIsOneOfRawPngDds()
    {
        // The tool writes raw, PNG and DDS only. A format creeping back in would show up
        // here as a fourth value, which is the point: this is a guard on the shape of the
        // output, not on any particular encoder.
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(WritePng: true, WriteDds: true), category: "Textures", cancellationToken: TestContext.Current.CancellationToken);

        var formats = artifacts.Select(a => a.Format).Distinct().OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { ExportConversions.FormatDds, ExportConversions.FormatPng, ExportConversions.FormatRaw }, formats);
    }

    [Fact]
    public void TheExporterExposesExactlyItsDeclaredFormatsAndOptions()
    {
        // The output-level guard above only sees formats that are written, so a re-added
        // output flag would pass it as long as nothing requested that format. This pins the
        // shape: adding an option or a format id is a deliberate edit, not a byproduct of
        // another one.
        var options = typeof(ExportOptions)
            .GetProperties()
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "FbxFlipTextureV", "FbxIncludeAnimations", "FbxOptions", "FbxOrientBonesForBlender", "FbxScale", "FbxYupToZup", "JpegFlattenOntoBlack", "JpegQuality", "WriteDds", "WriteFbx", "WriteJbsp", "WriteJpeg", "WriteJson", "WriteManifest", "WritePng", "WriteRaw", "WriteText", "WriteWav" }, options);

        var ids = typeof(ExportConversions)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .OrderBy(v => v, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[]
        {
            "dds", "fbx", "gizmo86-dds-1", "gizmo86-fbx-1", "gizmo86-image-1", "gizmo86-jpeg-1",
            "gizmo86-pc-audio-stream-map-1", "gizmo86-pc-audio-stream-wave-1", "gizmo86-pc-dataset-sections-1", "gizmo86-pc-font-atlas-png-1",
            "gizmo86-pc-font-metadata-1", "gizmo86-pc-jbsp-level-block-1", "gizmo86-pc-jbsp-level-map-1",
            "gizmo86-pc-jbsp-partition-obj-1",
            "gizmo86-pc-quickdata-structure-map-1", "gizmo86-pc-sample-wave-1", "gizmo86-pc-sound-cue-map-1", "gizmo86-pc-sound-cue-wave-1",
            "gizmo86-pc-structured-text-1", "jpeg", "jbsp", "json", "obj", "png", "raw", "txt", "wav"
        }.Order(StringComparer.Ordinal).ToArray(), ids);
    }

    [Fact]
    public void NonTextureEntriesSkipDecodedButStillExportRaw()
    {
        var notes = new List<string>();
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(WritePng: true, false), category: "fonts", note: notes.Add, cancellationToken: TestContext.Current.CancellationToken);
        var raw = Assert.Single(artifacts);
        Assert.Equal(ExportConversions.FormatRaw, raw.Format);
        Assert.Contains(notes, n => n.Contains("SKIP png Fonts/systemfont", StringComparison.Ordinal)
            && n.Contains("measured PC pitfall_harry and systemfont", StringComparison.Ordinal));
    }

    [Fact]
    public void ManifestIsOptIn()
    {
        AssetExporter.Export(_data, _out, new ExportOptions(false, false), cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(File.Exists(Path.Combine(_out, "manifest.json")));

        string other = Path.Combine(_root, "out2");
        AssetExporter.Export(_data, other, new ExportOptions(false, false, WriteManifest: true), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(File.Exists(Path.Combine(other, "manifest.json")));
    }

    [Fact]
    public void EntryNameFilterRequiresTheEntryToExist()
    {
        Assert.Throws<ArgumentException>(() => AssetExporter.Export(_data, _out, new ExportOptions(false, false), category: "Textures", entryName: "missing", cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void EntryNameFilterRequiresCategory()
    {
        // The entry name is matched inside a category directory, so a bare entry filter has no
        // directory to search. Refused before the catalog is read, so nothing is written.
        Assert.Throws<ArgumentException>(() => AssetExporter.Export(_data, _out, new ExportOptions(false, false), entryName: "quickclaw_body", cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(_out));
    }

    [Fact]
    public void DdsExportWritesDdsArtifactForDxtTexture()
    {
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, WriteDds: true),
            category: "Textures", cancellationToken: TestContext.Current.CancellationToken);
        var dds = Assert.Single(artifacts, a => a.Format == ExportConversions.FormatDds);
        Assert.Equal(ExportConversions.Dds, dds.Conversion);
        Assert.Equal("Textures/quickclaw_body.dds", dds.RelativePath);
        Assert.False(dds.AlphaDropped);

        byte[] written = File.ReadAllBytes(Path.Combine(_out, "Textures", "quickclaw_body.dds"));
        // The "DDS " magic, then the 128-byte header the writer emits, then the TXFL DXT1 body
        // verbatim: 8x8 is four blocks of eight bytes. Passthrough, so no re-encoding is possible.
        Assert.Equal(new byte[] { 0x44, 0x44, 0x53, 0x20 }, written.Take(4));
        Assert.Equal(128 + 8 * 8 / 2, written.Length);
    }

    [Fact]
    public void DdsExportNotesNonDxtAndMipmapped()
    {
        // Both skip notes are decided from header fields alone, so the payloads behind them are
        // never read: a zero body is enough to reach the guard, and nothing here can be
        // mistaken for a real texture.
        WriteArchive("probe.arc",
            ("rgba_probe", TxflBytes(new TxflHeader("rgba_probe", TxflPixelFormat.Rgba32, 4, 4, 0, 0, 0),
                new byte[4 * 4 * 4]), 1u),
            ("mip_probe", TxflBytes(new TxflHeader("mip_probe", TxflPixelFormat.Dxt1, 8, 8, 0, 0x20, 1),
                new byte[8 * 8 / 2]), 2u));
        var notes = new List<string>();
        // "probe" is neither a canonical category nor an archive file name; it matches the stem,
        // the same third clause the "characte" test above pins.
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, WriteDds: true),
            category: "probe", note: notes.Add, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, artifacts.Count);   // raw only: neither probe produced a .dds
        Assert.All(artifacts, a => Assert.Equal(ExportConversions.FormatRaw, a.Format));
        Assert.Contains(notes, n => n.Contains("SKIP dds probe/rgba_probe") && n.Contains("Rgba32") && n.Contains("PNG only"));
        Assert.Contains(notes, n => n.Contains("SKIP dds probe/mip_probe") && n.Contains("mipmapped"));
    }

    [Fact]
    public void DdsExportCatchesInvalidBodyAsANote()
    {
        // A header TxflHeader.Parse accepts and DdsWriter.BuildDds refuses: 8x8 DXT1 wants a
        // 32-byte body. DdsWriter guards with ArgumentException, not TxflException, so this is
        // the case a catch (TxflException) alone lets out of Export and kills the run.
        WriteArchive("badbody.arc", ("badbody",
            TxflBytes(new TxflHeader("badbody", TxflPixelFormat.Dxt1, 8, 8, 0, 0, 0), new byte[] { 0xAA }), 1u));
        var notes = new List<string>();
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, WriteDds: true),
            category: "badbody", note: notes.Add, cancellationToken: TestContext.Current.CancellationToken);
        var raw = Assert.Single(artifacts);   // the run finished: raw only, no .dds half-written
        Assert.Equal(ExportConversions.FormatRaw, raw.Format);
        Assert.Equal("badbody/badbody", raw.RelativePath);
        Assert.Contains(notes, n => n.Contains("SKIP dds badbody/badbody") && n.Contains("must be 32 bytes"));
    }

    [Fact]
    public void AReadableButEmptyCategoryExportsAsAnEmptyDirectory()
    {
        // A category that reads and holds nothing is a real category, not a missing one. Reporting
        // it as "not found" made the failure message a false statement about the catalog it was
        // describing, and left the only way to name that category to be --dry-run.
        string empty = EmptyCategory;

        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false),
            category: empty, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(artifacts);
        Assert.True(Directory.Exists(Path.Combine(_out, empty)));
        Assert.False(File.Exists(Path.Combine(_out, "manifest.json")));
    }

    [Fact]
    public void TheUnknownCategoryMessageNamesEveryCategoryIncludingTheEmptyOne()
    {
        const string prefix = "Category 'nosuchcategory' not found. The catalog holds: ";
        // Written before the export, because the message is built from the directory the export
        // read and the expectation is a second scan of the same one.
        WriteTheFourNonArchiveImages();
        var error = Assert.Throws<ArgumentException>(() => AssetExporter.Export(_data, _out,
            new ExportOptions(false, false), category: "nosuchcategory", cancellationToken: TestContext.Current.CancellationToken));

        // The whole list, not a prefix of it: this is the sentence a user reads to learn what the
        // tool can export, so an archive that was dropped from it is a category they cannot name.
        // Distinct, because the sentence is a list of names a caller can pass to --category and the
        // four non-archive images share one: printing it once per file would say "Images" four
        // times and read as four categories.
        string expected = string.Join(", ", GameDataCatalog.Discover(_data)
            .Select(d => d.Category ?? AssetCategory.ForStandaloneImageFileName(d.Archive))
            .OfType<string>()
            .Distinct()
            .Order(StringComparer.Ordinal));
        Assert.StartsWith(prefix, error.Message);
        // ArgumentException appends "(Parameter 'category')" to Message, so the list ends there
        // rather than at the end of the string.
        string listed = error.Message[prefix.Length..];
        Assert.Equal(expected, listed[..listed.IndexOf(" (Parameter", StringComparison.Ordinal)].TrimEnd('.'));
        Assert.Contains(EmptyCategory, error.Message);
    }

    [Fact]
    public void AnUnfilteredExportCreatesTheEmptyCategoryDirectoryToo()
    {
        string empty = EmptyCategory;
        Assert.False(Directory.Exists(Path.Combine(_out, empty)));

        AssetExporter.Export(_data, _out, new ExportOptions(false, false), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(Directory.Exists(Path.Combine(_out, empty)));
    }

    [Fact]
    public void ADataDirectoryWithNoReadableArchivesIsStillRefused()
    {
        // The guard on the widened filter: a directory of unparseable archives has no category to
        // name and no file to write, so it must not become an empty success. The bytes below are
        // five long, so the reader rejects the header table offset long before the table.
        string junk = Path.Combine(_root, "junkdata");
        string junkOut = Path.Combine(_root, "junkout");
        Directory.CreateDirectory(junk);
        File.WriteAllBytes(Path.Combine(junk, "junk.arc"), [0x01, 0x02, 0x03, 0x04, 0x05]);

        var error = Assert.Throws<ArgumentException>(() =>
            AssetExporter.Export(junk, junkOut, new ExportOptions(false, false), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("No readable archives were found", error.Message);
        Assert.False(Directory.Exists(junkOut));
    }

    [Fact]
    public void TheGamesFourNonArchiveImagesLandInAnUnfilteredExport()
    {
        // The data directory holds four files that are not archives: brush.arc and Splash.arc are
        // 24-bit BMPs, damp.arc and fade.arc are 8-bit Targa 2.0. The catalog cannot read them as
        // archives, so it gives them no category, and the exporter's category filter dropped them:
        // a whole-game raw export wrote 16,322 files and none of these four were among them. All
        // four are pinned here rather than only the two BMPs, because the other two are a
        // different format and the point of the test is that neither format is lost.
        WriteTheFourNonArchiveImages();

        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false), cancellationToken: TestContext.Current.CancellationToken);

        // Ordinal, so "Splash.arc" sorts ahead of the three lower-case names.
        Assert.Equal(["Splash.arc", "brush.arc", "damp.arc", "fade.arc"],
            artifacts.Where(a => a.Category == "Images")
                     .Select(a => a.Archive)
                     .Order(StringComparer.Ordinal)
                     .ToArray());
    }

    [Fact]
    public void ANonArchiveImageIsCopiedExactlyAndDecodedToPngWhenRequested()
    {
        WriteTheFourNonArchiveImages();
        // The measured BMP and greyscale Targa layouts support PNG conversion. DDS is a
        // texture-container wrapper and must stay unavailable for these standalone images.
        var notes = new List<string>();

        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(WritePng: true, WriteDds: true),
            category: "Images", note: notes.Add, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(4, notes.Count);
        Assert.All(notes, n => Assert.StartsWith("SKIP DDS ", n, StringComparison.Ordinal));
        Assert.DoesNotContain(notes, n => n.StartsWith("SKIP image conversion ", StringComparison.Ordinal));
        Assert.Equal(8, artifacts.Count);
        var rawArtifacts = artifacts.Where(a => a.Format == ExportConversions.FormatRaw).ToArray();
        var pngArtifacts = artifacts.Where(a => a.Format == ExportConversions.FormatPng).ToArray();
        Assert.Equal(4, rawArtifacts.Length);
        Assert.Equal(4, pngArtifacts.Length);
        Assert.All(rawArtifacts, a => Assert.Null(a.Conversion));
        Assert.All(artifacts, a => Assert.False(a.AlphaDropped));
        Assert.All(pngArtifacts, artifact =>
        {
            Assert.Equal(ExportConversions.Raster, artifact.Conversion);
            Assert.EndsWith(".png", artifact.RelativePath, StringComparison.Ordinal);
            var (width, height, rgba) = TestPngReader.Read(Path.Combine(_out, artifact.RelativePath));
            Assert.Equal((2, 2), (width, height));
            Assert.Equal(16, rgba.Length);
        });

        var brush = Assert.Single(rawArtifacts, a => a.Archive == "brush.arc");
        // The file is its own archive and its own entry: the bytes came from brush.arc, and the
        // only name that file has is brush.arc.
        Assert.Equal("brush.arc", brush.EntryName);
        Assert.Equal("Images/brush.arc", brush.RelativePath);
        Assert.Equal("Images", brush.Category);

        byte[] source = File.ReadAllBytes(Path.Combine(_data, "brush.arc"));
        byte[] written = File.ReadAllBytes(Path.Combine(_out, "Images", "brush.arc"));
        Assert.Equal(source, written);                       // verbatim: no re-encode of any kind
        Assert.Equal(source.Length, brush.Size);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant(), brush.Sha256);
    }

    [Fact]
    public void CorruptKnownStandaloneImageIsSkippedWithAFormatSpecificNote()
    {
        WriteTheFourNonArchiveImages();
        File.WriteAllBytes(Path.Combine(_data, "damp.arc"), [0x00, 0x00, 0x03, 0xFF]);
        var notes = new List<string>();

        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(WritePng: true, WriteDds: false),
            category: "Images", note: notes.Add, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(6, artifacts.Count); // the three remaining valid images, raw and PNG
        Assert.DoesNotContain(artifacts, artifact => artifact.Archive == "damp.arc");
        Assert.Contains(notes, note => note.Contains("damp.arc", StringComparison.Ordinal) &&
                                       note.Contains("corrupt or unsupported", StringComparison.Ordinal) &&
                                       note.Contains("Targa", StringComparison.Ordinal));
        Assert.False(File.Exists(Path.Combine(_out, "Images", "damp.arc")));
    }

    [Fact]
    public void ANonArchiveImageCrcIsTheFilesOwnCrcNotAnArchiveStoredCrc()
    {
        // A non-archive has no entry table, so the archive CRC the column normally carries does
        // not exist for it. The column is not nullable and the manifest's reader gate requires
        // eight uppercase hex, so what goes there is the CRC-32 of the file's own bytes. It is
        // pinned here because a value in that column is read as an archive's, and the only thing
        // that stops it being mistaken for one is that it is a CRC of the file, not of an entry.
        WriteTheFourNonArchiveImages();

        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false),
            category: "Images", cancellationToken: TestContext.Current.CancellationToken);

        foreach (var artifact in artifacts)
        {
            byte[] source = File.ReadAllBytes(Path.Combine(_data, artifact.Archive));
            Assert.Equal(StandardCrc32(source).ToString("X8"), artifact.StoredCrc);
        }
    }

    [Fact]
    public void TheCrcTheNonArchiveColumnCarriesIsTheStandardCrc32()
    {
        // "CRC-32" on its own names more than one algorithm, and this column is read as an
        // archive's. The published check vector for CRC-32/ISO-HDLC is what makes the value below
        // the standard one rather than merely a consistent one.
        Assert.Equal(0xCBF43926u, StandardCrc32("123456789"u8.ToArray()));
    }

    [Fact]
    public void AFileThatIsNeitherAnArchiveNorAGameImageIsStillSkipped()
    {
        // The other side of the same boundary. The four images are named in AssetCategory, so they
        // can be filed; this file is not, so it has no category to file it under and it is dropped
        // exactly as before. Copying every unreadable .arc would turn a corrupt archive into a
        // raw file with a made-up category and no note, which is the one outcome worse than
        // losing it: a whole-game export that quietly claims to have preserved everything.
        WriteNonArchive("junk.arc", [0x01, 0x02, 0x03, 0x04, 0x05]);

        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false), cancellationToken: TestContext.Current.CancellationToken);

        Assert.DoesNotContain(artifacts, a => a.Archive == "junk.arc");
        Assert.Equal(2, artifacts.Count);   // the fixture's two archives, one entry each
        Assert.False(File.Exists(Path.Combine(_out, "junk.arc")));
        Assert.False(Directory.Exists(Path.Combine(_out, "junk")));
    }

    // fixture helpers -------------------------------------------------------------

    // Save emits the exact wire header, so a probe that is "a header Parse accepts, with a body
    // the encoder would never have produced" is one line instead of a hand-counted byte array.
    private static byte[] TxflBytes(TxflHeader header, byte[] payload)
    {
        byte[] saved = header.Save(header.Name);
        var result = new byte[saved.Length + payload.Length];
        saved.CopyTo(result, 0);
        payload.CopyTo(result, saved.Length);
        return result;
    }

    private static byte[] TinyCharacterRig()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        WriteCString("TestRig");
        writer.Write(2);
        WriteBone(-1, [1], "Root", 0, 0, 0);
        WriteBone(0, [], "Hand", 0, 1, 0);
        writer.Flush();
        return stream.ToArray();

        void WriteBone(int parent, int[] children, string name, float x, float y, float z)
        {
            writer.Write(parent);
            writer.Write(children.Length);
            foreach (int child in children) writer.Write(child);
            writer.Write(x); writer.Write(y); writer.Write(z);
            writer.Write(0f); writer.Write(0f); writer.Write(0f); writer.Write(1f);
            writer.Write((byte)0);
            for (int matrix = 0; matrix < 2; matrix++)
                for (int row = 0; row < 4; row++)
                    for (int column = 0; column < 4; column++)
                        writer.Write(row == column ? 1f : 0f);
            WriteCString(name);
        }

        void WriteCString(string value)
        {
            writer.Write(Encoding.ASCII.GetBytes(value));
            writer.Write((byte)0);
        }
    }

    private void WriteArchive(string name, params (string EntryName, byte[] Payload, uint Crc)[] items)
    {
        using var destination = File.Create(Path.Combine(_data, name));
        ArcArchiveWriter.Write(destination,
            items.Select(x => new ArcWriteEntry(x.EntryName, x.Payload.Length, x.Crc, 0)).ToArray(),
            blockSize: 1, entryName => new MemoryStream(items.Single(x => x.EntryName == entryName).Payload, writable: false));
    }

    // The exporter's four non-archive files, at 2x2 so the fixture stays small. The category comes
    // from the file name, so the bytes are not what makes them land - these builders exist so the
    // fixture is not a lie about what the four names mean, and so a future recogniser that reads
    // the leading bytes still classifies them as the shapes they claim to be.
    private void WriteTheFourNonArchiveImages()
    {
        WriteNonArchive("brush.arc", Bmp24(2, 2));
        WriteNonArchive("Splash.arc", Bmp24(2, 2));
        WriteNonArchive("damp.arc", Targa8(2, 2));
        WriteNonArchive("fade.arc", Targa8(2, 2));
    }

    private void WriteNonArchive(string name, byte[] content)
        => File.WriteAllBytes(Path.Combine(_data, name), content);

    // 14-byte file header, 40-byte BITMAPINFOHEADER, then the rows, each padded up to a four-byte
    // boundary as a BMP requires, so the pixel offset is 54 and the rows begin where the header
    // ends. Brush and Splash are BI_RGB and uncompressed, so the header says so.
    private static byte[] Bmp24(int width, int height)
    {
        int rowBytes = (width * 3 + 3) & ~3;
        int pixelBytes = rowBytes * height;
        var bytes = new byte[14 + 40 + pixelBytes];
        bytes[0] = (byte)'B';
        bytes[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(2), bytes.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(10), 14 + 40);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18), width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(22), height);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), 1);      // planes
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), 24);     // bits per pixel
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(30), 0);       // BI_RGB
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(34), pixelBytes);
        return bytes;
    }

    // 18-byte header, the rows, then a footer carrying the 17-byte TRUEVISION-XFILE. signature
    // plus its NUL, which lands at length-18 - the same offset it is at in both damp.arc and
    // fade.arc as installed, and it is absent from brush.arc and Splash.arc. The signature, not
    // the .arc extension, is what tells these two apart.
    private static byte[] Targa8(int width, int height)
    {
        var bytes = new byte[18 + width * height + 26];
        // Type 3, not 2: image type 3 is "uncompressed, black-and-white" in the Truevision
        // table, so it AGREES with the pixel_depth 8 both installed files declare and the header
        // is self-consistent. Type 2 would be uncompressed true-colour, three bytes a pixel. The
        // decoder validates this value, so the fixture must match what the game ships.
        bytes[2] = 3;                                                       // as installed, not 2
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(12), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(14), (ushort)height);
        bytes[16] = 8;                                                      // bits per pixel
        Encoding.ASCII.GetBytes("TRUEVISION-XFILE.").CopyTo(bytes, bytes.Length - 18);
        return bytes;
    }

    // Reflected CRC-32 over 0xEDB88320 with the initial and final complement, written out here
    // rather than shared with the exporter. Sharing it would make the comparison below true by
    // construction; the published check vector is what makes it a comparison.
    private static uint StandardCrc32(byte[] data)
    {
        uint value = 0xFFFFFFFF;
        foreach (byte b in data)
        {
            value ^= b;
            for (int bit = 0; bit < 8; bit++)
                value = (value & 1) != 0 ? (value >> 1) ^ 0xEDB88320u : value >> 1;
        }
        return value ^ 0xFFFFFFFF;
    }

    private static byte[] byte2(byte b) => new[] { b, b };

    private static byte[] ExtractQuickclaw(byte[] arcBytes)  // returns the single entry's payload
    {
        using var ms = new MemoryStream(arcBytes);
        var reader = new ArcArchiveReader(ms);
        var entry = reader.Read("textures.arc").Entries.Single();
        using var payload = reader.OpenEntry(entry);
        using var buffer = new MemoryStream();
        payload.CopyTo(buffer);
        return buffer.ToArray();
    }

    private byte[] quickclawBytes() => ArcEntries(Path.Combine(_data, "textures.arc")).Single();

    private static IReadOnlyList<byte[]> ArcEntries(string path)
    {
        using var ms = new MemoryStream(File.ReadAllBytes(path));
        var reader = new ArcArchiveReader(ms);
        var archive = reader.Read(Path.GetFileName(path));
        var rows = new List<byte[]>();
        foreach (var entry in archive.Entries) { using var s = reader.OpenEntry(entry); using var b = new MemoryStream(); s.CopyTo(b); rows.Add(b.ToArray()); }
        return rows;
    }
}
