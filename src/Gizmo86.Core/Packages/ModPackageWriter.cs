using System.IO.Compression;
using System.Security.Cryptography;

namespace Gizmo86.Core.Packages;

public sealed record ModPackageAsset(string Category, string Name, byte[] Original, byte[] Replacement);

public static class ModPackageWriter
{
    // The ZIP epoch, and the earliest value ZipArchiveEntry.LastWriteTime accepts. Any fixed
    // constant would do, but this one is both legal everywhere and obviously a constant
    // rather than a real modification time.
    private static readonly DateTimeOffset FixedTimestamp = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static ModManifest Build(
        string outputPath,
        string title,
        string author,
        string version,
        ModGameFingerprint game,
        IReadOnlyList<ModPackageAsset> assets,
        IReadOnlyList<string>? suppliedDependencies = null,
        IReadOnlyList<string>? suppliedConflicts = null,
        string? suppliedRuntimeSettings = null)
    {
        var entries = new List<ModAssetEntry>();
        var payloadBytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (ModPackageAsset asset in assets)
        {
            string originalHash = Hash(asset.Original);
            string replacementHash = Hash(asset.Replacement);

            // Two assets with the same replacement share one payload entry. Addressing by content
            // makes that the natural outcome, but it still takes an explicit guard: the dictionary
            // would throw on the second Add, and its key is the replacement hash rather than the
            // entry name, so the two coincide only because the validator forces them to.
            if (!payloadBytes.ContainsKey(replacementHash))
                payloadBytes.Add(replacementHash, asset.Replacement);

            entries.Add(new ModAssetEntry(
                asset.Category,
                asset.Name,
                originalHash,
                replacementHash,
                ModPackage.PayloadEntryName(replacementHash)));
        }

        // Sorted here rather than left to the caller, so ordering cannot be the caller's
        // accident. The identity sort is what makes the output independent of input order.
        ModAssetEntry[] sortedAssets = entries
            .OrderBy(entry => entry.Category, StringComparer.Ordinal)
            .ThenBy(entry => entry.Name, StringComparer.Ordinal)
            .ToArray();

        ModArchiveFingerprint[] sortedArchives = game.Archives
            .OrderBy(archive => archive.Name, StringComparer.Ordinal)
            .ToArray();

        IReadOnlyList<string> dependencies = suppliedDependencies ?? [];
        IReadOnlyList<string> conflicts = suppliedConflicts ?? [];
        string? runtimeSettings = suppliedRuntimeSettings;

        var manifest = new ModManifest(
            ModPackage.SchemaVersion,
            title,
            author,
            version,
            game with { Archives = sortedArchives },
            sortedAssets,
            dependencies.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            conflicts.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
            runtimeSettings);

        ModManifestValidator.Validate(manifest);

        byte[] manifestBytes = ModManifestJson.Serialize(manifest);

        // FileMode.Create truncates, so a failure partway through leaves a partial .TNT and no
        // backup of whatever was there. That is recorded rather than fixed: the transactional
        // output handling belongs to ticket 6, which is where filesystem state is managed. What
        // is worth knowing is that validation happens *before* this line, so a manifest the
        // validator rejects never touches the file at all - the destructive case is an I/O fault,
        // not a rejected package.
        using var stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);

        // leaveOpen: false is load-bearing, not incidental. Disposing the archive closes this
        // FileStream, which is the only reason the reopen below does not hit a FileShare.None
        // sharing violation on Windows. Set it to true and the build fails there with an
        // unexplained IOException.
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false);

        // The manifest first, then payloads in path order. The manifest's own bytes are
        // already order-independent, so this ordering only has to be stable, not meaningful.
        WriteEntry(archive, ModPackage.ManifestEntryName, manifestBytes);

        foreach (string path in payloadBytes.Keys.OrderBy(key => key, StringComparer.Ordinal))
            WriteEntry(archive, ModPackage.PayloadEntryName(path), payloadBytes[path]);

        // After the archive is finalised, so the ZIP itself never has to be reopened. The file is
        // reopened - twice - but the archive is only ever written through.
        archive.Dispose();
        NormaliseVersionMadeBy(outputPath);

        return manifest;
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] bytes)
    {
        ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
        entry.LastWriteTime = FixedTimestamp;
        using Stream target = entry.Open();
        target.Write(bytes);
    }

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    // The ZIP central directory records the writing platform in the high byte of each entry's
    // "version made by" field, and ZipArchive writes the HOST's value unconditionally: 0 on
    // Windows, 3 on Unix, with no way to override it through the public API. Left alone, that one
    // byte per entry would make a package built on Windows differ from the same package built on
    // Linux or macOS, which breaks the promise that a package is a byte-for-byte function of its
    // inputs. It is normalised after the archive is written, by rewriting that byte in every
    // central-directory entry to 0 - the value Windows already produces, so a Windows build's bytes
    // are unchanged and only a Unix build's are corrected. Nothing else in the file is touched: the
    // walk reads each entry's three length fields to find the next one and moves past them.
    // Visible to the test project, not to callers. The committed test has to be able to inject the
    // Unix platform byte and watch this method repair it, because on a Windows host the byte is
    // already 0 and an assertion over a freshly built file would pass whether or not this method
    // exists. Reaching it by reflection instead would work but is the kind of cleverness that ages
    // badly; the test project is granted internals by one element in Gizmo86.Core.csproj.
    internal static void NormaliseVersionMadeBy(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        int end = FindEndOfCentralDirectory(bytes);

        int entryCount = BitConverter.ToUInt16(bytes, end + 10);
        int offset = (int)BitConverter.ToUInt32(bytes, end + 16);

        for (int entry = 0; entry < entryCount; entry++)
        {
            bytes[offset + 5] = 0;

            int nameLength = BitConverter.ToUInt16(bytes, offset + 28);
            int extraLength = BitConverter.ToUInt16(bytes, offset + 30);
            int commentLength = BitConverter.ToUInt16(bytes, offset + 32);
            offset += 46 + nameLength + extraLength + commentLength;
        }

        File.WriteAllBytes(path, bytes);
    }

    private static int FindEndOfCentralDirectory(byte[] bytes)
    {
        for (int position = bytes.Length - 22; position >= 0; position--)
        {
            if (bytes[position] == 0x50 && bytes[position + 1] == 0x4B &&
                bytes[position + 2] == 0x05 && bytes[position + 3] == 0x06)
                return position;
        }

        throw new ModPackageException("The written package has no ZIP end-of-central-directory record.");
    }
}
