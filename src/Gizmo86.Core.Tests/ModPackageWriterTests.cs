using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Gizmo86.Core.Packages;

namespace Gizmo86.Core.Tests;

public class ModPackageWriterTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pkg_{Guid.NewGuid():N}.TNT");

    public void Dispose()
    {
        if (File.Exists(_path))
            File.Delete(_path);
    }

    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static ModGameFingerprint Game() => new(Hash, Hash, [new ModArchiveFingerprint("textures.arc", 10, Hash)]);

    private static byte[] Bytes(byte value, int length) => Enumerable.Repeat(value, length).ToArray();

    private static string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    [Fact]
    public void BuildingTwiceProducesIdenticalBytes()
    {
        var assets = new[]
        {
            new ModPackageAsset("textures", "b_asset", Bytes(1, 16), Bytes(2, 32)),
            new ModPackageAsset("textures", "a_asset", Bytes(3, 16), Bytes(4, 48)),
        };

        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);
        byte[] first = File.ReadAllBytes(_path);

        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);
        byte[] second = File.ReadAllBytes(_path);

        Assert.Equal(first, second);
    }

    [Fact]
    public void InputOrderDoesNotAffectTheOutput()
    {
        // The determinism claim in the spec is that the same *logical* package is byte-identical
        // however the caller ordered it, so this is the fact that actually tests it.
        var a = new ModPackageAsset("textures", "zebra", Bytes(1, 8), Bytes(2, 8));
        var b = new ModPackageAsset("textures", "apple", Bytes(3, 8), Bytes(4, 8));
        var c = new ModPackageAsset("textures", "mango", Bytes(5, 8), Bytes(6, 8));

        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), [a, b, c]);
        byte[] forwards = File.ReadAllBytes(_path);

        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), [c, a, b]);
        byte[] backwards = File.ReadAllBytes(_path);

        Assert.Equal(forwards, backwards);
    }

    [Fact]
    public void IdenticalReplacementsShareOnePayload()
    {
        byte[] shared = Bytes(9, 24);
        var assets = new[]
        {
            new ModPackageAsset("textures", "one", Bytes(1, 8), shared),
            new ModPackageAsset("textures", "two", Bytes(2, 8), shared),
        };

        ModManifest manifest = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);

        using ZipArchive archive = ZipFile.OpenRead(_path);
        string[] payloads = archive.Entries.Select(e => e.FullName).Where(n => n.StartsWith(ModPackage.PayloadDirectory, StringComparison.Ordinal)).ToArray();
        Assert.Single(payloads);
        Assert.Equal(ModPackage.PayloadEntryName(HashOf(shared)), payloads[0]);
        Assert.Equal(2, manifest.Assets.Count);
    }

    [Fact]
    public void ContainsOnlyTheManifestAndSortedPayloadEntriesAllStored()
    {
        var assets = new[]
        {
            new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 8)),
            new ModPackageAsset("textures", "two", Bytes(3, 8), Bytes(4, 8)),
        };

        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);

        using ZipArchive archive = ZipFile.OpenRead(_path);
        List<ZipArchiveEntry> entries = archive.Entries.ToList();

        // The manifest first, then exactly the payloads for the two assets.
        Assert.Equal(3, entries.Count);
        Assert.Equal("manifest.json", entries[0].FullName);

        string[] names = entries.Select(e => e.FullName).ToArray();
        string[] sorted = names.Skip(1).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(sorted, names.Skip(1).ToArray());

        foreach (ZipArchiveEntry entry in entries)
        {
            // Stored means the payload is not compressed at all, which is what makes the bytes
            // independent of the runtime's deflate implementation.
            Assert.Equal(entry.Length, entry.CompressedLength);
            Assert.Equal(new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero).DateTime, entry.LastWriteTime.DateTime);
        }
    }

    [Fact]
    public void ManifestArraysAreSortedByIdentity()
    {
        var assets = new[]
        {
            new ModPackageAsset("textures", "zebra", Bytes(1, 8), Bytes(2, 8)),
            new ModPackageAsset("textures", "apple", Bytes(3, 8), Bytes(4, 8)),
        };

        ModManifest manifest = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(), assets);

        // Sorted regardless of the order the caller supplied. The determinism proof is the
        // byte-identical facts above, not this one: records holding IReadOnlyList members do not
        // compare equal across instances, so manifest equality is not the right assertion here.
        Assert.Equal(["textures/apple", "textures/zebra"], manifest.Assets.Select(a => a.Category + "/" + a.Name).ToArray());
        Assert.Equal(["textures.arc"], manifest.SupportedGame.Archives.Select(a => a.Name).ToArray());
    }

    [Fact]
    public void RecordsRealHashesAndResolvesThePayloadPath()
    {
        byte[] original = Bytes(7, 12);
        byte[] replacement = Bytes(8, 20);

        ModManifest manifest = ModPackageWriter.Build(
            _path, "A mod", "Someone", "1.0.0", Game(), [new ModPackageAsset("textures", "x", original, replacement)]);

        ModAssetEntry asset = Assert.Single(manifest.Assets);
        Assert.Equal(HashOf(original), asset.OriginalSha256);
        Assert.Equal(HashOf(replacement), asset.ReplacementSha256);
        Assert.Equal(ModPackage.PayloadEntryName(HashOf(replacement)), asset.Payload);

        // The manifest the writer returns is the one it validated, so it must survive the full
        // validator rather than only the shape checks.
        ModManifestValidator.Validate(manifest);
    }
}
