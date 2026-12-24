using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Gizmo86.Core.Control;

namespace Gizmo86.Core.Gameplay;

public sealed record RandomizerPreviewRuleSet(
    int ProfileVersion,
    string GameMode,
    string ItemPolicy,
    string FingerprintSha256,
    bool PreviewStreamScopedByProfile,
    bool GameplayRulesApplied);

public sealed record RandomizerPreviewLevel(
    int Order,
    string LevelId,
    string Name,
    string? CurrentLevelCrc,
    string LoadabilityStatus);

public sealed record RandomizerInventoryPreviewEntry(string OriginalItemId, string OriginalItem,
    string ReplacementItemId, string ReplacementItem);

public sealed record RandomizerInventoryPreview(string StreamName,
    IReadOnlyList<RandomizerInventoryPreviewEntry> Assignments);

public sealed record RandomizerPreviewReport(
    string Format,
    string Algorithm,
    string Seed,
    RandomizerPreviewRuleSet Ruleset,
    string StreamName,
    string SourceModelSha256,
    int CandidateLevelCount,
    int RuntimeEligibleRouteCount,
    string Status,
    string Warning,
    IReadOnlyList<RandomizerPreviewLevel> Levels)
{
    public RandomizerInventoryPreview? InventoryPoolDraft { get; init; }
}

public sealed record RandomizerPreviewManifestSettings(
    string Seed,
    RandomizerRulesetProfile Profile,
    string SourceModelSha256);

/// <summary>
/// Builds deterministic planning previews only. It never loads levels, applies
/// item rules, writes game memory, or changes a save.
/// </summary>
public static class RandomizerPreviewBuilder
{
    private const string BundledWorldModelResourceName =
        "Gizmo86.Core.Data.pc-randomizer-world-model.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static byte[] ReadBundledWorldModel()
    {
        using Stream resource = typeof(RandomizerPreviewBuilder).Assembly
            .GetManifestResourceStream(BundledWorldModelResourceName)
            ?? throw new InvalidOperationException(
                $"The bundled randomizer world model is missing: {BundledWorldModelResourceName}");
        using var copy = new MemoryStream();
        resource.CopyTo(copy);
        return copy.ToArray();
    }

    public static RandomizerPreviewReport Build(byte[] sourceModelBytes, string? requestedSeed,
        RandomizerRulesetProfile profile)
    {
        ArgumentNullException.ThrowIfNull(sourceModelBytes);
        ArgumentNullException.ThrowIfNull(profile);

        using JsonDocument source = JsonDocument.Parse(sourceModelBytes);
        JsonElement root = source.RootElement;
        string seed = RandomizerSeededOrder.NormalizeSeed(
            requestedSeed ?? RandomizerSeededOrder.GenerateSeed());
        string profileFingerprint = profile.Fingerprint;
        string sourceHash = Convert.ToHexString(SHA256.HashData(sourceModelBytes));
        int runtimeEligibleRoutes = root.GetProperty("totals").GetProperty("runtimeEligibleRoutes").GetInt32();
        var candidates = new List<(string LevelId, string Name, string? Crc, string Loadability)>();
        foreach (JsonElement level in root.GetProperty("levels").EnumerateArray())
        {
            string? name = level.GetProperty("pcDisplayName").GetString();
            if (string.IsNullOrWhiteSpace(name)) continue;

            string levelId = level.GetProperty("levelId").GetString()
                ?? throw new InvalidDataException("A level candidate has no levelId.");
            JsonElement crcElement = level.GetProperty("currentLevelCrc");
            string? crc = crcElement.ValueKind == JsonValueKind.String ? crcElement.GetString() : null;
            string loadability = level.GetProperty("loadabilityStatus").GetString() ?? "unknown";
            candidates.Add((levelId, name, crc, loadability));
        }

        string streamName = profile.ScopeStream("level-order-preview");
        IReadOnlyList<(string LevelId, string Name, string? Crc, string Loadability)> shuffled =
            RandomizerSeededOrder.Shuffle(candidates, seed, candidate => candidate.LevelId, streamName);
        var orderedLevels = shuffled.Select((level, index) => new RandomizerPreviewLevel(
            index + 1, level.LevelId, level.Name, level.Crc, level.Loadability)).ToArray();

        return new RandomizerPreviewReport(
            Format: "gizmo86-randomizer-order-preview",
            Algorithm: $"sha256-counter-fisher-yates-v{RandomizerSeededOrder.AlgorithmVersion}",
            Seed: seed,
            Ruleset: new RandomizerPreviewRuleSet(
                RandomizerRulesetProfile.ProfileVersion,
                profile.GameMode.ToString().ToLowerInvariant(),
                profile.ItemPolicy switch
                {
                    RandomizerItemPolicy.Grant => "grant",
                    RandomizerItemPolicy.ShuffleOnly => "shuffle-only",
                    RandomizerItemPolicy.GrantRequirementsOnly => "grant-requirements-only",
                    RandomizerItemPolicy.NoItems => "no-items",
                    _ => throw new ArgumentOutOfRangeException(nameof(profile))
                },
                profileFingerprint,
                PreviewStreamScopedByProfile: true,
                GameplayRulesApplied: false),
            StreamName: streamName,
            SourceModelSha256: sourceHash,
            CandidateLevelCount: orderedLevels.Length,
            RuntimeEligibleRouteCount: runtimeEligibleRoutes,
            Status: "preview-only-no-game-mutation",
            Warning: "This is a reproducible ordering preview, not a playable route. The profile scopes the deterministic stream but does not filter the candidate pool or apply vanilla/modded route rules or item behavior. Current route and loadability evidence does not authorize transitions.",
            Levels: orderedLevels)
        {
            InventoryPoolDraft = BuildInventoryDraft(seed, profile.ItemPolicy)
        };
    }

    private static RandomizerInventoryPreview BuildInventoryDraft(string seed, RandomizerItemPolicy policy)
    {
        const string stream = "pc-core-inventory-pool-draft-v1";
        // The original eight inventory-table entries are the core equipment pool.
        // Stink Bomb is a separate optional item and is excluded from this draft.
        GizmoInventoryItem[] originals = GizmoInventoryProtocol.Items
            .Where(item => item.TableIndex is >= 0 and < 8)
            .OrderBy(item => item.TableIndex).ToArray();
        IReadOnlyList<GizmoInventoryItem> replacements = policy == RandomizerItemPolicy.GrantRequirementsOnly
            ? originals
            : RandomizerSeededOrder.Shuffle(originals, seed, item => item.Id, stream);
        var assignments = originals.Zip(replacements, (original, replacement) =>
            new RandomizerInventoryPreviewEntry(original.Id, original.Name, replacement.Id, replacement.Name))
            .ToArray();
        return new(stream, assignments);
    }

    public static string Serialize(RandomizerPreviewReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.Serialize(report, JsonOptions);
    }

    public static RandomizerPreviewManifestSettings ReadManifestSettings(ReadOnlyMemory<byte> manifestBytes)
    {
        using JsonDocument document = JsonDocument.Parse(manifestBytes);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !string.Equals(RequiredString(root, "format"), "gizmo86-randomizer-order-preview", StringComparison.Ordinal))
            throw new InvalidDataException("This is not a Gizmo86 randomizer preview manifest.");

        string expectedAlgorithm = $"sha256-counter-fisher-yates-v{RandomizerSeededOrder.AlgorithmVersion}";
        if (!string.Equals(RequiredString(root, "algorithm"), expectedAlgorithm, StringComparison.Ordinal))
            throw new NotSupportedException("This manifest uses a randomizer algorithm version this Gizmo build cannot reproduce.");

        JsonElement ruleset = root.GetProperty("ruleset");
        if (ruleset.GetProperty("profileVersion").GetInt32() != RandomizerRulesetProfile.ProfileVersion ||
            !ruleset.GetProperty("previewStreamScopedByProfile").GetBoolean() ||
            ruleset.GetProperty("gameplayRulesApplied").GetBoolean())
            throw new InvalidDataException("The manifest profile is unsupported or does not describe a preview-only result.");

        if (!RandomizerRulesetProfile.TryParseGameMode(RequiredString(ruleset, "gameMode"), out RandomizerGameMode gameMode) ||
            !RandomizerRulesetProfile.TryParseItemPolicy(RequiredString(ruleset, "itemPolicy"), out RandomizerItemPolicy itemPolicy))
            throw new InvalidDataException("The manifest has an unknown game mode or item policy.");

        string seed = RandomizerSeededOrder.NormalizeSeed(RequiredString(root, "seed"));
        string sourceModelSha256 = RequiredString(root, "sourceModelSha256");
        if (sourceModelSha256.Length != 64)
            throw new InvalidDataException("The manifest world-model fingerprint is malformed.");
        try { _ = Convert.FromHexString(sourceModelSha256); }
        catch (FormatException error) { throw new InvalidDataException("The manifest world-model fingerprint is malformed.", error); }

        var profile = new RandomizerRulesetProfile(gameMode, itemPolicy);
        if (!string.Equals(RequiredString(ruleset, "fingerprintSha256"), profile.Fingerprint, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The manifest profile fingerprint does not match its recorded settings.");

        return new RandomizerPreviewManifestSettings(seed, profile, sourceModelSha256.ToUpperInvariant());
    }

    private static string RequiredString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out JsonElement property) ||
            property.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(property.GetString()))
            throw new InvalidDataException($"The manifest is missing its {propertyName} value.");
        return property.GetString()!;
    }
}
