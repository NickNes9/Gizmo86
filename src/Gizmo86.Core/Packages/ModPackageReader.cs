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
        catch (InvalidDataException error)
        {
            throw new ModPackageException("The file is not a readable ZIP archive.", error);
        }

        using (archive)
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
            // refusing names we do not recognise is cheaper than trusting them.
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                if (entry.FullName == ModPackage.ManifestEntryName)
                    continue;
                if (!IsPayloadEntryName(entry.FullName))
                    throw new ModPackageException($"Unexpected entry '{entry.FullName}' in the package; only manifest.json and payloads/<sha256> are allowed.");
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
                if (!referenced.Add(asset.Payload))
                    throw new ModPackageException($"The payload '{asset.Payload}' is claimed by more than one asset.");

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

                payloads.Add(asset.ReplacementSha256, bytes);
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
    }

    private static bool IsPayloadEntryName(string name)
    {
        if (!name.StartsWith(ModPackage.PayloadDirectory, StringComparison.Ordinal))
            return false;
        return ModManifestValidator.IsSha256Hex(name.Substring(ModPackage.PayloadDirectory.Length));
    }
}
