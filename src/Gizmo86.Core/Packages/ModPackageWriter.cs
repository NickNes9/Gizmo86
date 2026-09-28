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

            // Two assets with the same replacement share one payload entry, which falls out of
            // addressing by content rather than needing a special case.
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

        using var stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false);

        // The manifest first, then payloads in path order. The manifest's own bytes are
        // already order-independent, so this ordering only has to be stable, not meaningful.
        WriteEntry(archive, ModPackage.ManifestEntryName, manifestBytes);

        foreach (string path in payloadBytes.Keys.OrderBy(key => key, StringComparer.Ordinal))
            WriteEntry(archive, ModPackage.PayloadEntryName(path), payloadBytes[path]);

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
}
