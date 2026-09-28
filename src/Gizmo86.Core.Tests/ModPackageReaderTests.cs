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
    public void ReadsBackAPackageWhoseAssetsShareOnePayload()
    {
        // The writer stores identical replacement bytes once, and the validator forces each
        // asset's payload name to be the entry name for its replacement hash. So two assets with
        // the same replacement bytes name the same payload by construction - the spec's dedup
        // shape, not a conflict. This fact is here because a reader that treats a repeated
        // payload reference as an error rejects the writer's own output, and no other fact in
        // this file builds a deduplicated package.
        byte[] shared = Bytes(7, 16);
        var assets = new[]
        {
            new ModPackageAsset("textures", "one", Bytes(1, 8), shared),
            new ModPackageAsset("textures", "two", Bytes(2, 8), shared),
        };

        ModManifest written = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);
        ModPackageContents contents = ModPackageReader.Read(_path);

        Assert.Equal(2, contents.Manifest.Assets.Count);
        Assert.Single(contents.Payloads);
        Assert.Equal(shared, contents.PayloadFor(contents.Manifest.Assets[0]));
        Assert.Equal(shared, contents.PayloadFor(contents.Manifest.Assets[1]));
    }

    [Fact]
    public void RejectsSomethingThatIsNotAZip()
    {
        string path = Path.Combine(Path.GetTempPath(), $"notzip_{Guid.NewGuid():N}.TNT");
        _temporary.Add(path);
        File.WriteAllText(path, "this is not a zip archive at all");

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));

        // The constructor guard's own wording, not the word "ZIP": the read-phase guard's message
        // also says ZIP ("...its ZIP structure is damaged"), so a loose substring would be
        // satisfied by a guard that this fact is not about. This fixture is a text file and
        // cannot reach the read phase, so the two are never both live - which is exactly why the
        // assertion has to name its own guard rather than rely on the fixture to.
        Assert.Contains("not a readable ZIP archive", error.Message);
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
        // Two *different* manifests, not two copies of one. Byte-identical copies would prove
        // only that the count is checked; the case worth protecting is a package offering the
        // reader a choice between two disagreeing manifests.
        byte[] manifest = ModManifestJson.Serialize(ValidManifest());
        byte[] other = ModManifestJson.Serialize(ValidManifest() with { Title = "A different mod" });
        string path = Hostile(archive =>
        {
            ModPackageTestZip.AddStored(archive, "manifest.json", manifest);
            ModPackageTestZip.AddStored(archive, "manifest.json", other);
        });

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("more than one manifest.json", error.Message);
    }

    [Fact]
    public void RejectsADuplicatePayloadEntry()
    {
        // Two entries with one name. GetEntry honours the first, so without an explicit refusal
        // which copy is authoritative would be the archive author's choice - the same ambiguity
        // the duplicate-manifest guard exists to prevent, and the same rule ArcArchiveLayout
        // applies. The entry bytes are irrelevant: the name check runs before any hash.
        var manifest = ValidManifest(assets: [new ModAssetEntry("textures", "one", Hash, Hash, ModPackage.PayloadEntryName(Hash))]);
        byte[] bytes = ModManifestJson.Serialize(manifest);
        string path = Hostile(archive =>
        {
            ModPackageTestZip.AddStored(archive, "manifest.json", bytes);
            ModPackageTestZip.AddStored(archive, "payloads/" + Hash, Bytes(1, 4));
            ModPackageTestZip.AddStored(archive, "payloads/" + Hash, Bytes(1, 4));
        });

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(path));
        Assert.Contains("more than one entry named", error.Message);
        Assert.Contains("payloads/" + Hash, error.Message);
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

        // "no such entry" rather than the bare path: the unreferenced-payload message at the end of
        // the read also contains "payloads/<hash>", so the path alone would not identify which of
        // the two guards fired. This fixture has no payload entry at all, so the sweep cannot
        // reach - but a fact should say which guard it means, not rely on the fixture to rule the
        // other one out.
        Assert.Contains("no such entry", error.Message);
        Assert.Contains("textures/one", error.Message);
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
    public void RejectsAPackageWhoseEntryDataIsDamaged()
    {
        var assets = new[] { new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 16)) };
        ModManifest written = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);
        string payload = ModPackage.PayloadEntryName(written.Assets[0].ReplacementSha256);

        // Built by the writer, so the package is valid in every respect and its payload is
        // referenced - no other guard can produce a failure here, which is what makes the
        // assertion about the *type* of failure meaningful. Then corrupt it: one entry's central
        // directory record now claims more compressed bytes than the entry holds, so the archive
        // still opens, the entry list is still correct, and the damage surfaces only at
        // ZipArchiveEntry.Open(), which validates the local header against the central
        // directory. That is the shape a constructor-only guard cannot catch.
        ModPackageTestZip.InflateEntryCompressedSizeInCentralDirectory(_path, payload);

        var error = Assert.Throws<ModPackageException>(() => ModPackageReader.Read(_path));
        Assert.Contains("ZIP structure is damaged", error.Message);

        // The framework exception is captured rather than leaked, and kept for diagnosis. Pinned
        // to InvalidDataException deliberately: this fixture is deterministic, and a fact that
        // stayed vague about which exception arrived would keep passing after the framework
        // changed underneath it. If this ever fails on a different type, the framework moved and
        // the guard's `when` filter needs re-checking - that is the fact doing its job.
        Assert.IsType<InvalidDataException>(error.InnerException);
    }

    [Fact]
    public void ReadsBackAPackageWhoseEntryDataIsIntact()
    {
        // The permanent control for RejectsAPackageWhoseEntryDataIsDamaged. Deleting that fact's
        // corruption call makes it fail with "No exception was thrown" while this one stays
        // green, so the corruption is the sole and sufficient cause - and until now that pairing
        // existed only in a throwaway file. What it does NOT pin is the reader's check order:
        // moving the unreferenced sweep ahead of the payload reads leaves both facts green,
        // because this package's payload is referenced and the sweep is a no-op either way.
        // Pinning the order needs a package damaged two ways at once, which no fact builds.
        var assets = new[] { new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 16)) };
        ModManifest written = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);

        ModPackageContents contents = ModPackageReader.Read(_path);

        // Serialised bytes rather than records, for the reason given in ReadsBackWhatWasBuilt.
        Assert.Equal(ModManifestJson.Serialize(written), ModManifestJson.Serialize(contents.Manifest));
        Assert.Equal(Bytes(2, 16), contents.PayloadFor(Assert.Single(contents.Manifest.Assets)));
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
