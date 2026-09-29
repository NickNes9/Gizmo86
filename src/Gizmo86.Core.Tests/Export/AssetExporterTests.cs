using System.Security.Cryptography;
using Gizmo86.Core.Archives;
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
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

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
    public void JpegExportRecordsAlphaDroppedWhenTransparencyExists()
    {
        WriteArchive("samples.arc", ("trans", Txfl(4, 4, writeAlpha: true), 3u));
        var artifacts = AssetExporter.Export(_data, _out, new ExportOptions(false, WriteJpeg: true, false, false), category: "samples");
        // Raw is always written, so the run produces two artifacts: select the jpeg one.
        var jpeg = artifacts.Single(a => a.Format == ExportConversions.FormatJpeg);
        Assert.Equal(ExportConversions.Jpeg, jpeg.Conversion);
        Assert.True(jpeg.AlphaDropped);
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

    // fixture helpers -------------------------------------------------------------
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
