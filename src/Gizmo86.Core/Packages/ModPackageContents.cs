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

    // Throws KeyNotFoundException for an entry that did not come from this manifest's package. That
    // is deliberate: it is a caller passing the wrong entry, not a malformed package, and the reader
    // has already refused everything a package can get wrong by this point. A ModPackageException
    // here would say the package is at fault when it is not.
    public byte[] PayloadFor(ModAssetEntry entry) => Payloads[entry.ReplacementSha256];
}
