using System.IO.Compression;
using System.Security.Cryptography;

namespace Gizmo86.Core.Packages;

public static class ModPackageReader
{
    public static ModPackageContents Read(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Read(stream);
    }

    public static ModPackageContents Read(Stream stream)
    {
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (Exception error) when (IsDamagedRead(error))
        {
            throw new ModPackageException("The file is not a readable ZIP archive.", error);
        }

        using (archive)
        {
            // The archive must be fully readable before any of it is interpreted, because a ZIP
            // whose central directory or entry data is damaged throws from the framework deep
            // inside the read loop, not from the constructor. Without this the caller gets a raw
            // InvalidDataException or EndOfStreamException - a stack trace from `package inspect`
            // on a file the user was handed, which is the outcome this reader exists to prevent.
            try
            {
                return ReadArchive(archive);
            }
            catch (ModPackageException)
            {
                throw;
            }
            catch (Exception error) when (IsDamagedRead(error))
            {
                throw new ModPackageException("The package could not be read; its ZIP structure is damaged.", error);
            }
        }
    }

    private static ModPackageContents ReadArchive(ZipArchive archive)
    {
        ZipArchiveEntry[] manifests = archive.Entries
            .Where(entry => entry.FullName == ModPackage.ManifestEntryName)
            .ToArray();

        if (manifests.Length == 0)
            throw new ModPackageException("The package has no manifest.json at its root.");
        if (manifests.Length > 1)
            throw new ModPackageException("The package has more than one manifest.json; exactly one is required.");

        // Content addressing makes traversal impossible by construction, so this is a check
        // the format does not need in order to be safe. It is here because a package is
        // third-party input: a hand-built archive can contain any entry name at all, and
        // refusing names we do not recognise is cheaper than trusting them. A repeated payload
        // name is refused for the same reason a repeated manifest.json is: GetEntry would
        // silently honour whichever copy the archive author listed first, and
        // ArcArchiveLayout rejects repeated entry names too.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (entry.FullName == ModPackage.ManifestEntryName)
                continue;
            if (!IsPayloadEntryName(entry.FullName))
                throw new ModPackageException($"Unexpected entry '{entry.FullName}' in the package; only manifest.json and payloads/<sha256> are allowed.");
            if (!seen.Add(entry.FullName))
                throw new ModPackageException($"The package contains more than one entry named '{entry.FullName}'.");
        }

        ModManifest manifest;
        using (Stream source = manifests[0].Open())
        {
            using var buffer = new MemoryStream();
            source.CopyTo(buffer);
            manifest = ModManifestJson.Deserialize(buffer.ToArray());
        }

        ModManifestValidator.Validate(manifest);

        var referenced = new HashSet<string>(StringComparer.Ordinal);
        var payloads = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (ModAssetEntry asset in manifest.Assets)
        {
            // Two assets may legitimately name one payload. The writer stores identical
            // replacement bytes once, and the validator forces payload == PayloadEntryName of
            // replacementSha256, so a shared payload is exactly a shared replacement hash - the
            // spec's blessed dedup shape, not a conflict. A repeated *entry name* in the archive
            // is the fault, and that was refused above. So record the reference without treating
            // a repeat as an error.
            referenced.Add(asset.Payload);

            ZipArchiveEntry? entry = archive.GetEntry(asset.Payload);
            if (entry is null)
                throw new ModPackageException($"The manifest references '{asset.Payload}' for '{asset.Category}/{asset.Name}', but the package has no such entry.");

            using Stream source = entry.Open();
            using var buffer = new MemoryStream();
            source.CopyTo(buffer);
            byte[] bytes = buffer.ToArray();

            string actual = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (!string.Equals(actual, asset.ReplacementSha256, StringComparison.Ordinal))
            {
                throw new ModPackageException(
                    $"The payload for '{asset.Category}/{asset.Name}' does not match its recorded hash; the file is damaged or was altered.");
            }

            // TryAdd, not Add: a second asset sharing this payload holds byte-identical content
            // (the hash comparison above just proved it), so keeping the first copy is correct
            // and Add would throw a raw ArgumentException on a legal package.
            payloads.TryAdd(asset.ReplacementSha256, bytes);
        }

        // The mirror of the missing-payload check: a payload nobody claims means the manifest
        // and the archive disagree, which is a different problem with a different fix, so it
        // is reported as its own error rather than ignored.
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (entry.FullName == ModPackage.ManifestEntryName)
                continue;
            if (!referenced.Contains(entry.FullName))
                throw new ModPackageException($"The package contains '{entry.FullName}', which is not referenced by the manifest.");
        }

        return new ModPackageContents(manifest, payloads);
    }

    // One filter for both phases, so the two cannot drift apart. A read that faults or truncates is
    // a damaged package whether it fails in the ZipArchive constructor or later inside the read
    // loop, and that includes a non-seekable stream: .NET buffers the whole thing inside the
    // constructor, so a faulting pipe fails there rather than in the loop. A package that reported a
    // framework exception or a ModPackageException depending only on how the caller happened to
    // open it would be a distinction nobody could act on, and one nobody would remember to
    // document. ModPackageException itself never matches - it derives from Exception directly - so
    // this cannot swallow one of our own; the explicit re-throw above keeps that true even if the
    // base type ever changes.
    private static bool IsDamagedRead(Exception error) =>
        error is InvalidDataException or EndOfStreamException or NotSupportedException or IOException;

    private static bool IsPayloadEntryName(string name)
    {
        if (!name.StartsWith(ModPackage.PayloadDirectory, StringComparison.Ordinal))
            return false;
        return ModManifestValidator.IsSha256Hex(name.Substring(ModPackage.PayloadDirectory.Length));
    }
}
