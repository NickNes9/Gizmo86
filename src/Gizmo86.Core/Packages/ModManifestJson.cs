using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gizmo86.Core.Packages;

// The manifest's exact bytes are part of the package format: two builds of the same logical
// package must produce identical files, so the serialisation is pinned rather than left to
// defaults. Property order comes from the record declaration order in ModManifest, the output
// is compact with no newlines, and camelCase is applied by policy rather than by renaming
// anything. No floating-point value appears anywhere in the model, so no culture-sensitive
// number formatting can vary between machines.
public static class ModManifestJson
{
    // UnmappedMemberHandling is deliberately absent: unknown properties are ignored so a producer
    // can add fields for a later Gizmo86 without this reader refusing the package, with
    // schemaVersion as the gate that says whether it understands them. ModBuildRecipeJson does the
    // opposite, because a recipe is a local file with no version field - see the note there. Do
    // not "make these consistent" without reading both: the two inputs have the same JSON shape
    // and opposite trust models.
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Encoder = JavaScriptEncoder.Default,
    };

    public static byte[] Serialize(ModManifest manifest) =>
        JsonSerializer.SerializeToUtf8Bytes(manifest, Options);

    public static ModManifest Deserialize(ReadOnlySpan<byte> json)
    {
        ModManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ModManifest>(json, Options);
        }
        catch (JsonException error)
        {
            throw new ModPackageException("The manifest is not valid JSON for a mod package.", error);
        }

        if (manifest is null)
            throw new ModPackageException("The manifest is empty; a mod package needs a manifest object.");

        // Checked here as well as in the full validator because a package read is the trust
        // boundary: a version this build cannot interpret must be refused before its fields are
        // believed, and the message has to name what was found and what is required.
        if (manifest.SchemaVersion != ModPackage.SchemaVersion)
        {
            throw new ModPackageException(
                $"The manifest declares schemaVersion {manifest.SchemaVersion}, but this build requires {ModPackage.SchemaVersion}.");
        }

        // A JSON manifest can say "assets": null even though the record's parameters are
        // non-nullable, and the validator has no null guards because the compiler says the
        // contract is established. Repairing it here rather than widening every signature
        // means the downstream guards see a well-formed value and throw
        // ModPackageException naming the field, which is what the spec promises. An empty
        // string for a null required string is deliberately the same shape as an empty
        // string, so the existing "required and cannot be blank" guard reports it.
        //
        // supportedGame is handled as an object in its own right, not only member by member: a
        // manifest can carry "supportedGame": null, and normalising the members of a null object
        // would dereference it. It becomes an empty fingerprint, so the existing hash guard
        // rejects it by name.
        ModGameFingerprint game = manifest.SupportedGame ?? new ModGameFingerprint(string.Empty, string.Empty, []);

        // Collected before the guards, not read inside them: "assets": null is still leniency and
        // becomes an empty collection, so a guard that walked the raw value would reintroduce the
        // very NullReferenceException this boundary exists to remove.
        IReadOnlyList<ModAssetEntry> assets = manifest.Assets ?? [];
        IReadOnlyList<ModArchiveFingerprint> archives = game.Archives ?? [];

        // A null ELEMENT is a different statement from a null collection. "assets": null plausibly
        // means "none", but [null] means "an asset that is null", and substituting an empty record
        // would make the validator report "assets[].category is required and cannot be blank" for a
        // manifest whose actual fault is a null entry. So the boundary names the array instead.
        if (assets.Any(asset => asset is null))
            throw new ModPackageException("The manifest's assets array contains a null entry; every asset must be an object.");
        if (archives.Any(archive => archive is null))
            throw new ModPackageException("The manifest's supportedGame.archives array contains a null entry; every archive must be an object.");

        return manifest with
        {
            SupportedGame = game with
            {
                ExecutableSha256 = game.ExecutableSha256 ?? string.Empty,
                IndexSha256 = game.IndexSha256 ?? string.Empty,

                // The three hashes are the only element members the validator dereferences without
                // a null guard, because IsSha256Hex reads value.Length where RequireText uses the
                // null-safe string.IsNullOrWhiteSpace and the payload check uses string.Equals.
                // Normalising just these lets a null hash report its own field name through the
                // existing RequireHash guard, and leaves every other member as the producer wrote
                // it - those already report correctly, so changing them would be scope the format
                // does not ask for.
                Archives = [.. archives.Select(archive => archive with { Sha256 = archive.Sha256 ?? string.Empty })],
            },
            Title = manifest.Title ?? string.Empty,
            Author = manifest.Author ?? string.Empty,
            Version = manifest.Version ?? string.Empty,
            Assets = [.. assets.Select(asset => asset with
            {
                OriginalSha256 = asset.OriginalSha256 ?? string.Empty,
                ReplacementSha256 = asset.ReplacementSha256 ?? string.Empty,
            })],
            Dependencies = manifest.Dependencies ?? [],
            Conflicts = manifest.Conflicts ?? [],
        };
    }
}
