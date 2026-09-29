using System.Text.Encodings.Web;
using System.Text.Json;

namespace Gizmo86.Core.Export;

// The manifest's exact bytes are the contract: the same logical export must serialise to the
// same file on every machine and every run, so the serialisation is pinned rather than left to
// defaults. Property order comes from record declaration order (never alphabetical), the output
// is compact with no newlines, camelCase comes from the policy, and the default encoder escapes
// &, < and >. No floating-point value appears in the model, so no culture-sensitive number
// formatting can vary. Mirrors ModManifestJson's choices; the two documents have different
// trust models, so read both before changing either.
//
// A mod package is an untrusted download and ModManifestJson says so. This manifest is the
// exporter's own record of a run it performed, and the read side is gated for the same reason
// the package one is: the fields below are not reported, they are acted on. A consumer joins
// relativePath onto an output directory (Path.Combine discards the first argument when the
// second is rooted) and re-hashes the file it finds there, so a manifest that has been truncated,
// hand-edited, truncated mid-field, or written by a different build must be refused by name
// rather than believed. Every rejection names the value that caused it.
public static class ExportManifestJson
{
    public const int SchemaVersion = 1;

    public const string ExportVersion = "gizmo86-export-1";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.Default,
        WriteIndented = false,
    };

    public static byte[] Serialize(ExportManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        return JsonSerializer.SerializeToUtf8Bytes(manifest, Options);
    }

    public static ExportManifest Deserialize(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        ExportManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ExportManifest>(bytes, Options);
        }
        catch (JsonException error)
        {
            // The parser's own message names the path, line and byte, so it is kept rather than
            // flattened into a generic "bad json" the caller cannot act on.
            throw new InvalidDataException("The export manifest is not valid JSON for a Gizmo86 export.", error);
        }

        if (manifest is null)
            throw new InvalidDataException("The export manifest is empty.");

        // Checked here rather than left to the compiler: a JSON document can say "source": null
        // or "artifacts": null even though the record's parameters are non-nullable, and a
        // consumer that trusts either will throw NullReferenceException somewhere further from
        // the cause than this message is.
        if (manifest.SchemaVersion != SchemaVersion)
        {
            throw new InvalidDataException(
                $"The manifest declares schemaVersion {manifest.SchemaVersion}, but this build requires {SchemaVersion}.");
        }

        if (manifest.Source is null)
            throw new InvalidDataException("The manifest's source is null; a manifest records the directory its run read from.");

        if (manifest.Artifacts is null)
            throw new InvalidDataException("The manifest's artifacts array is null; a manifest records what the run produced.");

        // A null ELEMENT is a different statement from a null collection. "artifacts": null could
        // mean "none", but [null] means "an artifact that is null", and substituting an empty
        // record would make a per-field guard report the wrong fault.
        for (int index = 0; index < manifest.Artifacts.Count; index++)
        {
            ExportArtifact? artifact = manifest.Artifacts[index];
            if (artifact is null)
                throw new InvalidDataException($"The manifest's artifacts array has a null entry at index {index}; every artifact must be an object.");
            Validate(artifact, index);
        }

        return manifest;
    }

    // The producer writes these by construction (AssetExporter hashes with SHA256 and spells the
    // stored CRC with ToString("X8")), so the invariants are stated once here and enforced on the
    // way back in. A consumer has no other way to notice a truncated hash or a lowercase CRC: it
    // compares them, the comparison silently fails, and the export is reported as corrupt with
    // no cause. Format is deliberately not checked - see the note at the end of the file.
    //
    // One row type is the exception to "the stored CRC": the four standalone image files the
    // game keeps behind .arc names (brush.arc, Splash.arc, damp.arc, fade.arc) are not
    // archives, so they have no archive entry table and no entry CRC to carry. Those rows hold
    // CRC-32/ISO-HDLC over the file's own bytes, which is a checksum of the file rather than the
    // global asset identity every other row's storedCrc names. The column cannot be nulled -
    // it is a non-nullable string and this reader refuses anything that is not 8 uppercase hex,
    // so widening it is a schema-version change, not a code change. Tell the two apart by
    // entryName == archive, which is true only for a whole-file row; never by category, since
    // a category is a property of the game tree and not of the row's provenance.
    private static void Validate(ExportArtifact artifact, int index)
    {
        string path = artifact.RelativePath;
        if (string.IsNullOrEmpty(path))
            throw new InvalidDataException($"Artifact {index} has an empty relativePath.");
        if (IsRooted(path))
        {
            throw new InvalidDataException(
                $"Artifact {index} has relativePath '{path}', which is rooted and would resolve outside the directory it is joined to.");
        }

        if (HasParentSegment(path))
        {
            throw new InvalidDataException(
                $"Artifact {index} has relativePath '{path}', which climbs out of the directory it is joined to with '..'.");
        }

        if (!IsSha256(artifact.Sha256))
        {
            throw new InvalidDataException(
                $"Artifact {index} has sha256 '{artifact.Sha256}', which is not 64 lowercase hex characters.");
        }

        if (!IsStoredCrc(artifact.StoredCrc))
        {
            throw new InvalidDataException(
                $"Artifact {index} has storedCrc '{artifact.StoredCrc}', which is not 8 uppercase hex characters.");
        }

        if (artifact.Size < 0)
            throw new InvalidDataException($"Artifact {index} has size {artifact.Size}, which is negative.");
    }

    // Rooted on any platform, not only the one reading it. A manifest written on Windows can
    // carry "C:/..." and a manifest written anywhere can carry a leading separator, and
    // Path.Combine discards its first argument the moment the second is rooted on the platform
    // doing the combining - so a check that only used Path.IsPathRooted would pass "C:/elsewhere"
    // straight through on Linux. ':' is refused outright rather than pattern-matched as a drive
    // letter because ArcArchiveLayout.ValidateName already refuses it in an entry name, so no
    // path this exporter writes can contain one.
    private static bool IsRooted(string path) => path[0] is '/' or '\\' || path.Contains(':');

    // Split on both separators: the manifest's own convention is '/', so a '\' is not something
    // the exporter writes, and a consumer on Windows would read one as a separator regardless.
    private static bool HasParentSegment(string path) =>
        path.Split('/', '\\').Any(segment => segment == "..");

    private static bool IsSha256(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool IsStoredCrc(string? value) =>
        value is { Length: 8 } && value.All(c => c is >= '0' and <= '9' or >= 'A' and <= 'F');

    // Known gap, recorded rather than guessed at: `format` and `conversion` are still free-text
    // here. The closed vocabulary lives in ExportConversions, and a manifest naming a format
    // this build does not write would still parse, because refusing it here would break a
    // manifest from a later exporter that adds one. The schema version is the gate for that.
}
