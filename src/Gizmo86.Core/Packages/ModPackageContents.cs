namespace Gizmo86.Core.Packages;

// The result of reading a package. Payloads are keyed by replacement SHA-256, which is the
// same string the manifest's payload path is built from, so lookup needs no parsing.
public sealed class ModPackageContents
{
    internal ModPackageContents(ModManifest manifest, IReadOnlyDictionary<string, byte[]> payloads)
    {
        Manifest = manifest;
        Payloads = payloads;
    }

    public ModManifest Manifest { get; }

    public IReadOnlyDictionary<string, byte[]> Payloads { get; }

    public byte[] PayloadFor(ModAssetEntry entry) => Payloads[entry.ReplacementSha256];
}
