using System.Security.Cryptography;
using System.Text.Json;

namespace Gizmo86.Core.Models;

/// <summary>
/// Identifies model payloads whose skin palette was reindexed by Gizmo's disposable humanoid
/// retarget profile. The profile is accepted only when the selected payload still matches its
/// recorded SHA-256, so a restored or unrelated install keeps its native source rig.
/// </summary>
public static class RetargetedSkinRigResolver
{
    private const string ProfileDirectory = "_Gizmo86-Humanoid-Retargeting";
    private const string ManifestFile = "manifest.json";
    private const string ExpectedSchema = "Gizmo86.HumanoidRigRetarget.v1";
    private const int MaximumManifestBytes = 1_000_000;

    public static byte[]? ResolveOriginalModelPayload(string dataDirectory, string modelEntryName,
        ReadOnlySpan<byte> modelPayload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(modelEntryName);

        string manifestPath = Path.Combine(dataDirectory, ProfileDirectory, ManifestFile);
        try
        {
            var info = new FileInfo(manifestPath);
            if (!info.Exists || info.Length is <= 0 or > MaximumManifestBytes) return null;

            using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(manifestPath),
                new JsonDocumentOptions { MaxDepth = 16 });
            JsonElement root = document.RootElement;
            if (!ReadString(root, "schema", out string schema) || schema != ExpectedSchema ||
                !ReadString(root, "targetRig", out string targetRig))
                return null;

            // U11's profile uses the player-compatible Harry palette. Keep the resolver narrow:
            // a future profile with a different target needs its own explicit supported mapping.
            string targetRigName = targetRig.Split('(', 2)[0].Trim();
            if (!targetRigName.Equals("Harry", StringComparison.OrdinalIgnoreCase) ||
                !root.TryGetProperty("models", out JsonElement models) || models.ValueKind != JsonValueKind.Array)
                return null;

            string payloadHash = Convert.ToHexString(SHA256.HashData(modelPayload));
            foreach (JsonElement model in models.EnumerateArray())
            {
                if (!ReadString(model, "name", out string name) ||
                    !name.Equals(modelEntryName, StringComparison.Ordinal) ||
                    !ReadString(model, "retargetedSha256", out string expectedHash))
                    continue;

                if (!expectedHash.Equals(payloadHash, StringComparison.OrdinalIgnoreCase) ||
                    !ReadString(model, "beforeFile", out string beforeFile) ||
                    !ReadString(model, "beforeSha256", out string beforeHash))
                    return null;

                // The runtime profile reindexes command-1 references for gameplay, but preview
                // skinning needs the original mesh palette and its original bind rig. Only read
                // the profile's flat originals/<file> payload, and verify its captured hash.
                string normalizedRelativePath = beforeFile.Replace('\\', '/');
                const string originalsPrefix = "originals/";
                if (!normalizedRelativePath.StartsWith(originalsPrefix, StringComparison.Ordinal) ||
                    normalizedRelativePath[originalsPrefix.Length..].Contains('/') ||
                    normalizedRelativePath[originalsPrefix.Length..].Length == 0)
                    return null;

                string originalPath = Path.Combine(dataDirectory, ProfileDirectory, "originals",
                    normalizedRelativePath[originalsPrefix.Length..]);
                var originalInfo = new FileInfo(originalPath);
                if (!originalInfo.Exists || originalInfo.Length is <= 0 or > 64 * 1024 * 1024)
                    return null;

                byte[] originalPayload = File.ReadAllBytes(originalPath);
                return Convert.ToHexString(SHA256.HashData(originalPayload))
                    .Equals(beforeHash, StringComparison.OrdinalIgnoreCase)
                    ? originalPayload
                    : null;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                      JsonException or ArgumentException or NotSupportedException)
        {
            return null;
        }

        return null;
    }

    private static bool ReadString(JsonElement element, string propertyName, out string value)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(propertyName, out JsonElement property) &&
            property.ValueKind == JsonValueKind.String)
        {
            string? parsed = property.GetString();
            if (!string.IsNullOrWhiteSpace(parsed))
            {
                value = parsed;
                return true;
            }
        }

        value = string.Empty;
        return false;
    }
}
