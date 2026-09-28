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
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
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

        return manifest with
        {
            SupportedGame = game with
            {
                ExecutableSha256 = game.ExecutableSha256 ?? string.Empty,
                IndexSha256 = game.IndexSha256 ?? string.Empty,
                Archives = game.Archives ?? [],
            },
            Title = manifest.Title ?? string.Empty,
            Author = manifest.Author ?? string.Empty,
            Version = manifest.Version ?? string.Empty,
            Assets = manifest.Assets ?? [],
            Dependencies = manifest.Dependencies ?? [],
            Conflicts = manifest.Conflicts ?? [],
        };
    }
}
