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
            // Deliberately in the order that does NOT match the sorted payload paths, so the
            // entry-order assertion below can fail. `one` and `two` happened to sort in insertion
            // order, which made the assertion pass either way and caught nothing.
            new ModPackageAsset("textures", "two", Bytes(3, 8), Bytes(4, 8)),
            new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 8)),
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

        // And the fact says out loud that the two orders differ, rather than assuming it. If a
        // future change to the fixture bytes made the payload paths sort in insertion order, this
        // line fails and tells us the assertion above has stopped being load-bearing, instead of
        // leaving a green test that proves nothing.
        string[] insertion = assets.Select(a => "payloads/" + HashOf(a.Replacement)).ToArray();
        Assert.NotEqual(insertion, insertion.OrderBy(n => n, StringComparer.Ordinal).ToArray());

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
    }

    [Fact]
    public void SortsTheArchiveFingerprintByName()
    {
        // The other sorted array. Every fact in this file uses a one-archive fingerprint, so with
        // a single archive this sort could be deleted outright and the suite would still be green
        // - which is why it gets its own fact rather than a line in the one above.
        //
        // "Splash.arc" is in the fixture to pin the COMPARER and not just the ordering. All three
        // original names began with a lowercase letter, so Ordinal and OrdinalIgnoreCase produced
        // the same array and the fact could not tell them apart. This is the one place the
        // scanner's order and the writer's order can disagree: GameInstallScanner enumerates the
        // data directory with OrdinalIgnoreCase and this writer sorts with Ordinal, so on a real
        // install - which has Splash.arc among otherwise-lowercase names - the two produce
        // different arrays and the difference has to be absorbed by this sort rather than by
        // which comparer somebody happened to pick. It is red if the comparer becomes
        // OrdinalIgnoreCase, which is what makes the fixture's capital S load-bearing.
        var fingerprint = new ModGameFingerprint(
            Hash,
            Hash,
            [
                new ModArchiveFingerprint("textures.arc", 10, Hash),
                new ModArchiveFingerprint("animatio.arc", 20, Hash),
                new ModArchiveFingerprint("Splash.arc", 30, Hash),
                new ModArchiveFingerprint("characte.arc", 40, Hash),
            ]);

        var assets = new[] { new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 8)) };
        ModManifest manifest = ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", fingerprint, assets);

        Assert.Equal(
            ["Splash.arc", "animatio.arc", "characte.arc", "textures.arc"],
            manifest.SupportedGame.Archives.Select(a => a.Name).ToArray());
    }

    [Fact]
    public void SortsDependenciesAndConflicts()
    {
        // The other two manifest arrays. Every other fact in this file calls Build's six-parameter
        // overload, so nothing else reaches these parameters at all - without this fact the two
        // sorts could be deleted and every test would still pass.
        ModManifest manifest = ModPackageWriter.Build(
            _path, "A mod", "Someone", "1.0.0", Game(), [],
            suppliedDependencies: ["zeta", "alpha", "mu"],
            suppliedConflicts: ["gamma", "beta"]);

        Assert.Equal(["alpha", "mu", "zeta"], manifest.Dependencies);
        Assert.Equal(["beta", "gamma"], manifest.Conflicts);
    }

    [Fact]
    public void NormalisesThePlatformByteInEveryCentralDirectoryEntry()
    {
        // The ZIP central directory records the writing platform in the high byte of "version made
        // by": Windows writes 0, Unix writes 3, and the API gives no way to override it. The
        // writer normalises it after the archive is closed, so the same inputs produce the same
        // bytes on any host.
        //
        // The test injects the Unix value and calls the repair DIRECTLY, because the other order
        // cannot work: a fresh Build truncates the file with FileMode.Create, so hostile bytes
        // written beforehand are discarded before anything could repair them, and on a Windows
        // host the byte is already 0 anyway. An assertion over a freshly built file would pass
        // with the repair deleted, on this machine and on every other.
        ModPackageWriter.Build(_path, "A mod", "Someone", "1.0.0", Game(),
            [new ModPackageAsset("textures", "one", Bytes(1, 8), Bytes(2, 8))]);

        byte[] bytes = [.. File.ReadAllBytes(_path)];
        int end = FindEndOfCentralDirectory(bytes);
        int entryCount = BitConverter.ToUInt16(bytes, end + 10);
        Assert.True(entryCount >= 2, "Expected a manifest entry and at least one payload entry.");

        for (int entry = 0; entry < entryCount; entry++)
        {
            bytes[CentralDirectoryOffset(bytes, end, entry) + 5] = 3;
        }
        File.WriteAllBytes(_path, bytes);

        // Prove the hostile bytes really are there, or the fact would pass against a repair that
        // does nothing.
        Assert.Equal(3, PlatformByteAt(_path, 0));

        ModPackageWriter.NormaliseVersionMadeBy(_path);

        for (int entry = 0; entry < entryCount; entry++)
        {
            Assert.Equal(0, PlatformByteAt(_path, entry));
        }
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

    // The end-of-central-directory record has no version-made-by field at all: its layout is a
    // 4-byte signature, two disk numbers, two entry counts, the directory size and offset, and a
    // comment length. The platform byte exists only in the fixed 46-byte header of each
    // central-directory entry, which is what this walks to.
    private static int CentralDirectoryOffset(byte[] bytes, int end, int entry)
    {
        int offset = (int)BitConverter.ToUInt32(bytes, end + 16);
        for (int seen = 0; seen < entry; seen++)
        {
            offset += 46
                + BitConverter.ToUInt16(bytes, offset + 28)
                + BitConverter.ToUInt16(bytes, offset + 30)
                + BitConverter.ToUInt16(bytes, offset + 32);
        }
        return offset;
    }

    private static int PlatformByteAt(string path, int entry)
    {
        byte[] bytes = [.. File.ReadAllBytes(path)];
        return bytes[CentralDirectoryOffset(bytes, FindEndOfCentralDirectory(bytes), entry) + 5];
    }
    private static int FindEndOfCentralDirectory(byte[] bytes)
    {
        for (int position = bytes.Length - 22; position >= 0; position--)
        {
            if (bytes[position] == 0x50 && bytes[position + 1] == 0x4B &&
                bytes[position + 2] == 0x05 && bytes[position + 3] == 0x06)
                return position;
        }

        throw new InvalidOperationException("No end-of-central-directory record in the test archive.");
    }
}
