using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gizmo86.Core.Assets;

namespace Gizmo86.Desktop.ViewModels;

/// <summary>
/// Optional session-only assist for community level requirements. It grants only
/// known PC inventory items and the verified Smash Strike flag, once per observed
/// level entry. Unsupported or ambiguous requirement branches are skipped.
/// </summary>
internal static class PcLevelRequirementGrantService
{
    private sealed record Grant(string Token, string Id, bool IsMove);
    private sealed record Requirement(string Key, IReadOnlyList<string[]> Options);
    private sealed record Level(string Name, IReadOnlyList<Requirement> Requirements, int SkippedRecords);

    private static readonly object Gate = new();
    private static readonly SemaphoreSlim ApplyLock = new(1, 1);
    private static readonly Lazy<IReadOnlyDictionary<uint, Level>> Catalog = new(LoadCatalog);
    private static int processId;
    private const int MaximumAttemptsPerEntry = 3;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(750);
    private static string executable = "";
    private static string shim = "";
    private static string seed = "";
    private static bool enabled;
    private static uint lastAttemptedLevel;
    private static uint lastCompletedLevel;
    private static uint inFlightLevel;
    private static int attemptsForLevel;
    private static long stateGeneration;
    private static long inFlightGeneration;
    private static CancellationTokenSource? inFlightCancellation;
    private static DateTime retryAfterUtc;
    private static bool lastStatusRetryable;
    private static string lastStatus = "";

    internal static string LastStatus
    {
        get { lock (Gate) return lastStatus; }
    }

    internal static bool IsEnabled
    {
        get { lock (Gate) return enabled; }
    }

    internal static void Configure(int pid, string gameExecutable, string helperShim, string randomizerSeed, bool turnOn)
    {
        lock (Gate)
        {
            stateGeneration++;
            CancelInFlight();
            lastAttemptedLevel = 0;
            lastCompletedLevel = 0;
            attemptsForLevel = 0;
            retryAfterUtc = DateTime.MinValue;
            lastStatusRetryable = false;
            processId = turnOn ? pid : 0;
            executable = turnOn ? gameExecutable : "";
            shim = turnOn ? helperShim : "";
            seed = turnOn ? randomizerSeed : "";
            enabled = turnOn;
            lastStatus = turnOn
                ? "Known missing requirements will be granted once per level entry. Community logic is unverified; unmapped branches are skipped."
                : "Automatic level requirement grants are off.";
        }
    }

    internal static void Clear()
    {
        lock (Gate)
        {
            stateGeneration++;
            CancelInFlight();
            enabled = false;
            processId = 0;
            executable = shim = seed = "";
            lastAttemptedLevel = 0;
            lastCompletedLevel = 0;
            attemptsForLevel = 0;
            retryAfterUtc = DateTime.MinValue;
            lastStatusRetryable = false;
            lastStatus = "";
        }
    }

    internal static void ResetLevelEntry()
    {
        lock (Gate)
        {
            stateGeneration++;
            CancelInFlight();
            lastAttemptedLevel = 0;
            lastCompletedLevel = 0;
            attemptsForLevel = 0;
            retryAfterUtc = DateTime.MinValue;
            lastStatusRetryable = false;
        }
    }

    internal static async Task<string> ProcessLevelEntryAsync(int pid, string gameExecutable,
        string helperShim, uint levelCrc)
    {
        string activeSeed;
        long requestGeneration;
        CancellationTokenSource requestCancellation;
        lock (Gate)
        {
            if (!enabled || processId != pid ||
                !string.Equals(executable, gameExecutable, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(shim, helperShim, StringComparison.OrdinalIgnoreCase) ||
                levelCrc == 0)
                return "";
            if (inFlightLevel != 0) return lastStatus;
            if (lastAttemptedLevel == levelCrc && lastCompletedLevel == levelCrc) return lastStatus;
            if (lastAttemptedLevel != levelCrc)
            {
                lastAttemptedLevel = levelCrc;
                lastCompletedLevel = 0;
                attemptsForLevel = 0;
                retryAfterUtc = DateTime.MinValue;
            }
            if (attemptsForLevel >= MaximumAttemptsPerEntry || DateTime.UtcNow < retryAfterUtc)
                return lastStatus;
            requestGeneration = stateGeneration;
            inFlightLevel = levelCrc;
            inFlightGeneration = requestGeneration;
            requestCancellation = new CancellationTokenSource();
            inFlightCancellation = requestCancellation;
            attemptsForLevel++;
            lastStatusRetryable = false;
            lastStatus = $"Checking {PcLevelNames.Resolve(levelCrc)} requirements…";
            activeSeed = seed;
        }

        bool applyLockHeld = false;
        try
        {
            await ApplyLock.WaitAsync(requestCancellation.Token);
            applyLockHeld = true;
            if (!IsConfiguredFor(pid, gameExecutable, helperShim, requestGeneration))
                return SetStatus("Automatic grants were canceled because this level visit or configuration changed.", requestGeneration);
            if (!Catalog.Value.TryGetValue(levelCrc, out Level? level))
                return SetStatus($"No source-mapped requirement record for {PcLevelNames.Resolve(levelCrc)}; nothing was granted.", requestGeneration);
            if (level.Requirements.Count == 0)
                return SetStatus($"{level.Name}: no safely mapped objective or exit requirements; nothing was granted.", requestGeneration);

            PcRuntimeTelemetryResult current = await PcLaunchCheatService.ReadRuntimeTelemetryAsync(pid, gameExecutable);
            if (!IsConfiguredFor(pid, gameExecutable, helperShim, requestGeneration))
                return SetStatus("Automatic grants were canceled because this level visit or configuration changed.", requestGeneration);
            if (current.Telemetry?.CurrentLevelCrc != levelCrc)
                return SetStatus("Requirement grants skipped because the game changed level before the read completed.", requestGeneration);

            Task<PcLiveInventoryResult> inventoryTask = PcLiveResourceAmountService.ReadInventoryAsync(pid, gameExecutable);
            Task<PcLiveMoveUnlockResult> movesTask = PcLiveResourceAmountService.ReadMoveUnlocksAsync(pid, gameExecutable);
            await Task.WhenAll(inventoryTask, movesTask);
            if (!IsConfiguredFor(pid, gameExecutable, helperShim, requestGeneration))
                return SetStatus("Automatic grants were canceled because this level visit or configuration changed.", requestGeneration);
            PcLiveInventoryResult inventory = inventoryTask.Result;
            PcLiveMoveUnlockResult moves = movesTask.Result;
            if (!inventory.Success || inventory.OwnedItems is null || !moves.Success || moves.UnlockedMoves is null)
                return SetStatus($"{level.Name}: could not read current item and skill ownership, so no automatic grants were made.", requestGeneration, retryable: true);

            var selected = new Dictionary<string, Grant>(StringComparer.OrdinalIgnoreCase);
            int unmapped = level.SkippedRecords;
            int skippedAlternatives = 0;
            int safelyEvaluatedAlternatives = 0;
            var skippedReasons = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!IsConfiguredFor(pid, gameExecutable, helperShim, requestGeneration))
                return SetStatus("Automatic requirement grants were disabled before the level entry was applied.", requestGeneration);
            foreach (Requirement requirement in level.Requirements)
            {
                var branches = new List<(int Index, Grant[] Grants, int Missing, ulong Tie)>(requirement.Options.Count);
                for (int branchIndex = 0; branchIndex < requirement.Options.Count; branchIndex++)
                {
                    string[] labels = requirement.Options[branchIndex];
                    Grant?[] mapped = labels.Select(MapGrant).ToArray();
                    if (mapped.Length == 0 || mapped.Any(item => item is null))
                    {
                        skippedAlternatives++;
                        foreach (string label in labels.Where((_, index) => mapped[index] is null)
                                     .Where(label => !string.IsNullOrWhiteSpace(label)))
                            skippedReasons.Add(label.Trim());
                        continue;
                    }
                    Grant[] grants = mapped.Select(item => item!).DistinctBy(item => item.Token,
                        StringComparer.OrdinalIgnoreCase).ToArray();
                    var unreadable = new List<string>();
                    int missing = 0;
                    foreach (Grant grant in grants)
                    {
                        bool? owned = ReadOwnership(grant, inventory.OwnedItems, moves.UnlockedMoves);
                        if (owned is null) { unreadable.Add(grant.Token); continue; }
                        // A previous requirement in this same entry pass may
                        // already have selected this grant. Count the planned
                        // grant as available so shared requirements do not
                        // cause an unnecessary second branch to be chosen.
                        if (!owned.Value && !selected.ContainsKey(grant.Token)) missing++;
                    }
                    if (unreadable.Count > 0)
                    {
                        skippedAlternatives++;
                        foreach (string token in unreadable) skippedReasons.Add($"unknown ownership: {token}");
                        continue;
                    }
                    safelyEvaluatedAlternatives++;
                    branches.Add((branchIndex, grants, missing, TieBreak(activeSeed, levelCrc, requirement.Key, branchIndex)));
                }

                if (branches.Count == 0)
                {
                    unmapped++;
                    continue;
                }

                var chosen = branches.OrderBy(branch => branch.Missing).ThenBy(branch => branch.Tie).First();
                foreach (Grant grant in chosen.Grants)
                    if (ReadOwnership(grant, inventory.OwnedItems, moves.UnlockedMoves) == false)
                        selected.TryAdd(grant.Token, grant);
            }

            if (selected.Count == 0)
            {
                string noGrantReason = safelyEvaluatedAlternatives > 0
                    ? "all safely mapped requirements are already owned"
                    : "no safely readable requirement alternatives were available";
                return SetStatus($"{level.Name}: {noGrantReason}; no grants needed." +
                    FormatSkippedSummary(unmapped, skippedAlternatives, skippedReasons), requestGeneration);
            }

            var granted = new List<string>();
            foreach (Grant grant in selected.Values.OrderBy(item => item.Token, StringComparer.OrdinalIgnoreCase))
            {
                if (!IsConfiguredFor(pid, gameExecutable, helperShim, requestGeneration))
                    return SetStatus($"{level.Name}: automatic grants were disabled after {string.Join(", ", granted)}.", requestGeneration);
                current = await PcLaunchCheatService.ReadRuntimeTelemetryAsync(pid, gameExecutable);
                if (!IsConfiguredFor(pid, gameExecutable, helperShim, requestGeneration))
                    return SetStatus($"{level.Name}: stopped after {string.Join(", ", granted)} because this level visit changed. No further grants were sent.", requestGeneration);
                if (current.Telemetry?.CurrentLevelCrc != levelCrc)
                    return SetStatus($"{level.Name}: stopped after {string.Join(", ", granted)} because the game changed level. No further items were granted.", requestGeneration);

                if (!IsConfiguredFor(pid, gameExecutable, helperShim, requestGeneration))
                    return SetStatus($"{level.Name}: stopped after {string.Join(", ", granted)} because this level visit changed. No further grants were sent.", requestGeneration);

                bool success;
                string resultMessage;
                if (grant.IsMove)
                {
                    PcLiveMoveUnlockResult result = await PcLiveResourceAmountService.SetMoveUnlockAsync(
                        pid, gameExecutable, grant.Id, unlocked: true,
                        cancellationToken: requestCancellation.Token);
                    success = result.Success && result.Unlocked == true;
                    resultMessage = result.Message;
                }
                else
                {
                    PcLiveInventoryGrantResult result = await PcLiveInventoryGrantService.ApplyAsync(
                        pid, gameExecutable, helperShim, grant.Id, grant: true,
                        cancellationToken: requestCancellation.Token);
                    success = result.Success;
                    resultMessage = result.Message;
                }

                if (!success)
                    return SetStatus($"{level.Name}: stopped at {grant.Token}. {resultMessage}", requestGeneration, retryable: true);
                granted.Add(grant.Token);
                if (!IsConfiguredFor(pid, gameExecutable, helperShim, requestGeneration))
                    return SetStatus($"{level.Name}: stopped after {string.Join(", ", granted)} because this level visit changed. No further grants were sent.", requestGeneration);
            }

            string summary = $"{level.Name}: granted missing {string.Join(", ", granted)} on entry." +
                FormatSkippedSummary(unmapped, skippedAlternatives, skippedReasons) +
                " Community requirement data is not verified in PC gameplay.";
            return SetStatus(summary, requestGeneration);
        }
        catch (OperationCanceledException)
        {
            return SetStatus($"{PcLevelNames.Resolve(levelCrc)} requirement grants were canceled because the level visit or configuration changed.", requestGeneration);
        }
        catch (Exception error) when (error is InvalidDataException or JsonException or IOException or
            UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            return SetStatus($"Automatic requirement grants stopped safely: {error.Message}", requestGeneration,
                retryable: error is IOException or UnauthorizedAccessException);
        }
        finally
        {
            if (applyLockHeld) ApplyLock.Release();
            lock (Gate)
            {
                if (inFlightLevel == levelCrc && inFlightGeneration == requestGeneration)
                {
                    inFlightLevel = 0;
                    inFlightGeneration = 0;
                    if (ReferenceEquals(inFlightCancellation, requestCancellation))
                        inFlightCancellation = null;
                    if (stateGeneration == requestGeneration)
                    {
                        if (lastStatusRetryable && attemptsForLevel < MaximumAttemptsPerEntry)
                            retryAfterUtc = DateTime.UtcNow + RetryDelay;
                        else
                        {
                            lastCompletedLevel = levelCrc;
                            retryAfterUtc = DateTime.MaxValue;
                        }
                    }
                }
            }
            requestCancellation.Dispose();
        }
    }

    private static void CancelInFlight()
    {
        CancellationTokenSource? cancellation = inFlightCancellation;
        inFlightCancellation = null;
        inFlightLevel = 0;
        inFlightGeneration = 0;
        cancellation?.Cancel();
    }

    private static string SetStatus(string message, long requestGeneration, bool retryable = false)
    {
        lock (Gate)
        {
            if (stateGeneration != requestGeneration) return message;
            lastStatusRetryable = retryable;
            lastStatus = retryable
                ? attemptsForLevel < MaximumAttemptsPerEntry
                    ? $"{message} Retrying automatically while this level remains loaded (attempt {attemptsForLevel} of {MaximumAttemptsPerEntry})."
                    : $"{message} Automatic retries are exhausted; leave and re-enter this level to try again."
                : message;
            return lastStatus;
        }
    }

    private static bool IsConfiguredFor(int pid, string gameExecutable, string helperShim,
        long requestGeneration)
    {
        lock (Gate)
            return enabled && stateGeneration == requestGeneration && processId == pid &&
                string.Equals(executable, gameExecutable, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(shim, helperShim, StringComparison.OrdinalIgnoreCase);
    }

    private static bool? ReadOwnership(Grant grant, IReadOnlyDictionary<string, bool> items,
        IReadOnlyDictionary<string, bool?> moves)
    {
        if (grant.IsMove)
            return moves.TryGetValue(grant.Id, out bool? value) ? value : null;
        return items.TryGetValue(grant.Id, out bool owned) ? owned : null;
    }

    private static Grant? MapGrant(string label) => label.Trim().ToLowerInvariant() switch
    {
        "tnt" => new("TNT", "tnt", false),
        "gas mask" => new("Gas Mask", "gas-mask", false),
        "sling" => new("Sling", "sling", false),
        "pickaxes" or "pickaxe" => new("Pickaxes", "pickaxes", false),
        "raft" => new("Raft", "raft", false),
        "torch" => new("Torch", "torch", false),
        "shield" => new("Shield", "shield", false),
        "rising strike" => new("Rising Strike", "rising-strike", true),
        "smash strike" => new("Smash Strike", "smash-strike", true),
        _ => null
    };

    private static string FormatSkippedSummary(int unmappedRequirements, int skippedAlternatives,
        IEnumerable<string> reasons)
    {
        if (unmappedRequirements == 0 && skippedAlternatives == 0) return "";

        var skipped = new List<string>(2);
        if (unmappedRequirements > 0)
            skipped.Add($"{unmappedRequirements} unresolved requirement record(s)");
        if (skippedAlternatives > 0)
            skipped.Add($"{skippedAlternatives} unsupported or unreadable alternative(s)");

        string[] examples = reasons.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).Take(4).ToArray();
        int totalReasons = reasons.Distinct(StringComparer.OrdinalIgnoreCase).Count();
        string detail = examples.Length == 0 ? "" :
            $" ({string.Join(", ", examples)}{(totalReasons > examples.Length ? $", plus {totalReasons - examples.Length} more" : "")})";
        return $" Skipped {string.Join(" and ", skipped)}{detail}.";
    }

    private static ulong TieBreak(string seed, uint crc, string key, int optionIndex)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(
            $"gizmo86-requirement-branch-v1|{seed}|{crc:X8}|{key}|{optionIndex}"));
        return BinaryPrimitives.ReadUInt64LittleEndian(hash);
    }

    private static IReadOnlyDictionary<uint, Level> LoadCatalog()
    {
        using Stream resource = typeof(PcLevelRequirementGrantService).Assembly
            .GetManifestResourceStream("Gizmo86.Map.LevelRequirements")
            ?? throw new InvalidDataException("The embedded level-requirement catalog is missing.");
        using JsonDocument document = JsonDocument.Parse(resource);
        if (!document.RootElement.TryGetProperty("levels", out JsonElement levels) ||
            levels.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("The level-requirement catalog has no levels array.");

        var result = new Dictionary<uint, Level>();
        foreach (JsonElement entry in levels.EnumerateArray())
        {
            string? crcText = ReadString(entry, "currentLevelCrc");
            if (!TryParseHex(crcText, out uint crc)) continue;
            string name = ReadString(entry, "pcDisplayName") ?? ReadString(entry, "communityAreaName") ??
                ReadString(entry, "levelId") ?? PcLevelNames.Resolve(crc);
            var requirements = new List<Requirement>();
            int skipped = 0;

            if (entry.TryGetProperty("objectives", out JsonElement objectives) && objectives.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement objective in objectives.EnumerateArray())
                {
                    string status = objective.TryGetProperty("join", out JsonElement join)
                        ? ReadString(join, "status") ?? "unresolved" : "unresolved";
                    bool duplicate = objective.TryGetProperty("duplicate", out JsonElement duplicateValue) &&
                        duplicateValue.ValueKind == JsonValueKind.True;
                    if (duplicate || status is not ("exact-id-match" or "singleton-kind-and-area-match"))
                        continue;
                    if (!TryReadOptions(objective, out IReadOnlyList<string[]> options))
                    {
                        if (objective.TryGetProperty("requirementOptions", out JsonElement requirement) &&
                            requirement.ValueKind != JsonValueKind.Null) skipped++;
                        continue;
                    }
                    string key = $"objective:{ReadString(objective, "kind") ?? "unknown"}:{ReadString(objective, "pcEntityId") ?? "unknown"}";
                    requirements.Add(new(key, options));
                }
            }

            if (entry.TryGetProperty("exitCandidates", out JsonElement exits) && exits.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement exit in exits.EnumerateArray())
                {
                    if (!TryReadOptions(exit, out IReadOnlyList<string[]> options))
                    {
                        if (exit.TryGetProperty("requirementOptions", out JsonElement requirement) &&
                            requirement.ValueKind != JsonValueKind.Null) skipped++;
                        continue;
                    }
                    string key = $"exit:{ReadString(exit, "targetAreaId") ?? "unknown"}:{ReadString(exit, "targetName") ?? "unknown"}";
                    requirements.Add(new(key, options));
                }
            }
            result.TryAdd(crc, new(name, requirements, skipped));
        }
        return result;
    }

    private static bool TryReadOptions(JsonElement parent, out IReadOnlyList<string[]> options)
    {
        options = [];
        if (!parent.TryGetProperty("requirementOptions", out JsonElement container) ||
            container.ValueKind != JsonValueKind.Object ||
            ReadString(container, "parseStatus") != "parsed" ||
            !container.TryGetProperty("options", out JsonElement groups) || groups.ValueKind != JsonValueKind.Array)
            return false;

        string[][] parsed = groups.GetArrayLength() > 0 && groups[0].ValueKind == JsonValueKind.String
            ? [groups.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString()!.Trim()).Where(item => item.Length > 0).ToArray()]
            : groups.EnumerateArray()
                .Where(group => group.ValueKind == JsonValueKind.Array)
                .Select(group => group.EnumerateArray()
                    .Where(item => item.ValueKind == JsonValueKind.String)
                    .Select(item => item.GetString()!.Trim()).Where(item => item.Length > 0).ToArray())
                .Where(group => group.Length > 0).ToArray();
        if (parsed.Length == 0) return false;
        options = parsed;
        return true;
    }

    private static string? ReadString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool TryParseHex(string? text, out uint value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        ReadOnlySpan<char> digits = text.AsSpan().Trim();
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) digits = digits[2..];
        return uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value) && value != 0;
    }
}
