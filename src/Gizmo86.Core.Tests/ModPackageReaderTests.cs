using System.IO.Compression;
using System.Text;
using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class ModPackageReaderTests : IDisposable
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"read_{Guid.NewGuid():N}.TNT");
    private readonly List<string> _temporary = [];

    public void Dispose()
    {
        foreach (string path in _temporary)
            if (File.Exists(path))
                File.Delete(path);
        if (File.Exists(_path))
            File.Delete(_path);
    }

    private static ModGameFingerprint Game() => new(Hash, Hash, [new ModArchiveFingerprint("textures.arc", 10, Hash)]);

    private static byte[] Bytes(byte value, int length) => Enumerable.Repeat(value, length).ToArray();

    [Fact]
    public void ReadsBackWhatWasBuilt()
    {
        var assets = new[]
        {
            new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 16)),
            new ModPackageAsset("textures", "two", Bytes(3, 8), Bytes(4, 24)),
        };
        ModManifest written = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);

        ModPackageContents contents = ModPackageReader.Read(_path);

        // Compared as serialised bytes, not as records: a record holding IReadOnlyList members
        // does not compare equal across instances, so record equality would fail for a reason
        // that has nothing to do with the reader.
        Assert.Equal(ModManifestJson.Serialize(written), ModManifestJson.Serialize(contents.Manifest));
        Assert.Equal(Bytes(2, 16), contents.PayloadFor(written.Assets[0]));
        Assert.Equal(Bytes(4, 24), contents.PayloadFor(written.Assets[1]));
    }

    [Fact]
    public void RejectsSomethingThatIsNotAZip()
    {
        string path = Path.Combine(Path.GetTempPath(), $"notzip_{Guid.NewGuid():N}.TNT");
        _temporary.Add(path);
        File.WriteAllText(path, "this is not a zip archive at all");

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("ZIP", error.Message);
    }

    [Fact]
    public void RejectsAMissingManifest()
    {
        string path = Hostile(archive => ModPackageTestZip.AddStored(archive, "payloads/" + Hash, Bytes(1, 4)));
        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("no manifest.json", error.Message);
    }

    [Fact]
    public void RejectsADuplicateManifest()
    {
        byte[] manifest = ModManifestJson.Serialize(ValidManifest());
        string path = Hostile(archive =>
        {
            ModPackageTestZip.AddStored(archive, "manifest.json", manifest);
            ModPackageTestZip.AddStored(archive, "manifest.json", manifest);
        });

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("more than one manifest.json", error.Message);
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("payloads/nothex")]
    [InlineData("payloads/")]
    [InlineData("manifest.json.bak")]
    [InlineData("other/thing.bin")]
    public void RejectsUnexpectedEntryPaths(string entryName)
    {
        byte[] manifest = ModManifestJson.Serialize(ValidManifest());
        string path = Hostile(archive =>
        {
            ModPackageTestZip.AddStored(archive, "manifest.json", manifest);
            ModPackageTestZip.AddStored(archive, entryName, Bytes(1, 4));
        });

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("Unexpected entry", error.Message);
        Assert.Contains(entryName, error.Message);
    }

    [Fact]
    public void RejectsAMissingPayload()
    {
        var manifest = ValidManifest(assets: [new ModAssetEntry("textures", "one", Hash, Hash, ModPackage.PayloadEntryName(Hash))]);
        byte[] bytes = ModManifestJson.Serialize(manifest);
        string path = Hostile(archive => ModPackageTestZip.AddStored(archive, "manifest.json", bytes));

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("payloads/" + Hash, error.Message);
    }

    [Fact]
    public void RejectsAnUnreferencedPayload()
    {
        byte[] manifest = ModManifestJson.Serialize(ValidManifest());
        string path = Hostile(archive =>
        {
            ModPackageTestZip.AddStored(archive, "manifest.json", manifest);
            ModPackageTestZip.AddStored(archive, "payloads/" + Hash, Bytes(1, 4));
        });

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("not referenced", error.Message);
    }

    [Fact]
    public void RejectsAPayloadThatWasAlteredAfterHashing()
    {
        var assets = new[] { new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 16)) };
        ModManifest written = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);
        ModAssetEntry entry = written.Assets[0];

        // Rebuild the archive with the manifest intact but the payload bytes changed, which is
        // what a tampered or truncated download looks like to the reader.
        string path = Hostile(archive =>
        {
            ModPackageTestZip.AddStored(archive, "manifest.json", ModManifestJson.Serialize(written));
            ModPackageTestZip.AddStored(archive, ModPackage.PayloadEntryName(entry.ReplacementSha256), Bytes(99, 16));
        });

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("hash", error.Message);
        Assert.Contains("textures/one", error.Message);
    }

    [Fact]
    public void RejectsAManifestThatFailsFieldValidation()
    {
        var manifest = ValidManifest() with { Title = "  " };
        byte[] bytes = ModManifestJson.Serialize(manifest);
        string path = Hostile(archive => ModPackageTestZip.AddStored(archive, "manifest.json", bytes));

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("title", error.Message);
    }

    private static ModManifest ValidManifest(IReadOnlyList<ModAssetEntry>? assets = null) =>
        new(
            ModPackage.SchemaVersion,
            "A mod",
            "Someone",
            "1.0.0",
            new ModGameFingerprint(Hash, Hash, []),
            assets ?? [],
            [],
            [],
            null);

    private string Hostile(Action<ZipArchive> populate)
    {
        string path = ModPackageTestZip.WriteTemporary(populate);
        _temporary.Add(path);
        return path;
    }
}
