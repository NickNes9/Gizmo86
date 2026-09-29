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
        return JsonSerializer.Deserialize<ExportManifest>(bytes, Options)
            ?? throw new InvalidDataException("The export manifest is empty.");
    }
}
