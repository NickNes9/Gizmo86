using System.Reflection;
using System.Security.Cryptography;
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
    private string EmptyCategory => GameDataCatalog.Discover(_data)
        .Single(d => d.Entries.Count == 0).Category!;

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
    public void RawExportWritesMirrorLayoutAndRecordsSha()
    {
        // Scoped to Textures: the fixture writes two archives, so an unfiltered run yields a
        // Fonts artifact too and Assert.Single would see two.
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false),
            category: "Textures");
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
    public void SameCaseTimestampIsNeverAName()
    {
        // The manifest must carry the real stored name; storedCrc is separate. Scoped to
        // Textures so the single artifact really is the textures one - alphabetically
        // fonts.arc sorts first, so an unfiltered run would put Fonts at index 0.
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false),
            category: "Textures");
        Assert.All(artifacts, a => Assert.Contains(a.EntryName, a.RelativePath));
        Assert.Equal("Textures", artifacts[0].Category);
    }

    [Fact]
    public void CaseVariantEntriesNeverOverwriteEachOther()
    {
        WriteArchive("characte.arc", ("Head", byte2(1), 1u), ("head", byte2(2), 2u));
        // "characte" is the eight-character archive stem, not the category: AssetCategory
        // maps characte.arc to "Characters", so this filter only matches on the stem.
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false), category: "characte");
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
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(WritePng: true, false, false, false));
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
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(WritePng: true, WriteDds: true), category: "Textures");

        var formats = artifacts.Select(a => a.Format).Distinct().OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { ExportConversions.FormatDds, ExportConversions.FormatPng, ExportConversions.FormatRaw }, formats);
    }

    [Fact]
    public void TheExporterExposesExactlyPngAndDds()
    {
        // The output-level guard above only sees formats that are written, so a re-added
        // WriteBmp flag would pass it as long as nothing requested BMP. This pins the shape:
        // adding an option or a format id is a deliberate edit, not a byproduct of another one.
        var options = typeof(ExportOptions)
            .GetProperties()
            .Select(p => p.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "WriteDds", "WriteManifest", "WritePng" }, options);

        var ids = typeof(ExportConversions)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral && f.FieldType == typeof(string))
            .Select(f => (string)f.GetRawConstantValue()!)
            .OrderBy(v => v, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "dds", "gizmo86-dds-1", "gizmo86-image-1", "png", "raw" }, ids);
    }

    [Fact]
    public void NonTextureEntriesSkipDecodedButStillExportRaw()
    {
        var notes = new List<string>();
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(WritePng: true, false, false, false), category: "fonts", note: notes.Add);
        var raw = Assert.Single(artifacts);
        Assert.Equal(ExportConversions.FormatRaw, raw.Format);
        Assert.Contains(notes, n => n.Contains("SKIP decode"));
    }

    [Fact]
    public void ManifestIsWrittenUnlessDisabled()
    {
        AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false));
        Assert.True(File.Exists(Path.Combine(_out, "manifest.json")));

        string other = Path.Combine(_root, "out2");
        AssetExporter.Export(_data, other, new ExportOptions(false, false, false, false, WriteManifest: false));
        Assert.False(File.Exists(Path.Combine(other, "manifest.json")));
    }

    [Fact]
    public void EntryNameFilterRequiresTheEntryToExist()
    {
        Assert.Throws<ArgumentException>(() => AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false), category: "Textures", entryName: "missing"));
    }

    [Fact]
    public void EntryNameFilterRequiresCategory()
    {
        // The entry name is matched inside a category directory, so a bare entry filter has no
        // directory to search. Refused before the catalog is read, so nothing is written.
        Assert.Throws<ArgumentException>(() => AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false), entryName: "quickclaw_body"));
        Assert.False(Directory.Exists(_out));
    }

    [Fact]
    public void DdsExportWritesDdsArtifactForDxtTexture()
    {
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, WriteDds: true),
            category: "Textures");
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
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, WriteDds: true),
            category: "probe", note: notes.Add);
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
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, WriteDds: true),
            category: "badbody", note: notes.Add);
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

        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false),
            category: empty);

        Assert.Empty(artifacts);
        Assert.True(Directory.Exists(Path.Combine(_out, empty)));
        Assert.True(File.Exists(Path.Combine(_out, "manifest.json")));
    }

    [Fact]
    public void TheUnknownCategoryMessageNamesEveryCategoryIncludingTheEmptyOne()
    {
        const string prefix = "Category 'nosuchcategory' not found. The catalog holds: ";
        var error = Assert.Throws<ArgumentException>(() => AssetExporter.Export(_data, _out,
            new ExportOptions(false, false, false, false), category: "nosuchcategory"));

        // The whole list, not a prefix of it: this is the sentence a user reads to learn what the
        // tool can export, so an archive that was dropped from it is a category they cannot name.
        string expected = string.Join(", ", GameDataCatalog.Discover(_data)
            .Where(d => d.Category is not null)
            .Select(d => d.Category)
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

        AssetExporter.Export(_data, _out, new ExportOptions(false, false, false, false));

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
            AssetExporter.Export(junk, junkOut, new ExportOptions(false, false, false, false)));

        Assert.Contains("No readable archives were found", error.Message);
        Assert.False(Directory.Exists(junkOut));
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

    private void WriteArchive(string name, params (string EntryName, byte[] Payload, uint Crc)[] items)
    {
        using var destination = File.Create(Path.Combine(_data, name));
        ArcArchiveWriter.Write(destination,
            items.Select(x => new ArcWriteEntry(x.EntryName, x.Payload.Length, x.Crc, 0)).ToArray(),
            blockSize: 1, entryName => new MemoryStream(items.Single(x => x.EntryName == entryName).Payload, writable: false));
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
