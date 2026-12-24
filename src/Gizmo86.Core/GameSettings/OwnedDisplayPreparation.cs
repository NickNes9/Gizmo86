using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Gizmo86.Core.GameSettings;

/// <summary>Prepares only known Gizmo files, retaining the state of this application attempt.</summary>
public sealed class OwnedDisplayPreparation
{
    private sealed record Ownership(string Directory, string ShimHash, string ConfigHash);
    private sealed record SavedFile(string Path, byte[]? Previous, byte[] Next);
    private sealed record OwnedSnapshot(byte[] OwnershipBytes, byte[] ShimBytes, byte[] ConfigBytes);
    private readonly List<SavedFile> _files = [];
    private readonly List<SavedFile> _written = [];
    private readonly string _journalDirectory;

    private OwnedDisplayPreparation(string gameDirectory, string source, DisplayModeChoice mode,
        VideoScalingMode videoMode, string recoveryRoot, PresentationMode presentation,
        float fovScale, bool skipIntro, bool modernHudCorners, bool showFpsCounter, int frameLimitFps,
        bool vSync, bool wireframeMode, bool effectorDebugDraw, bool freeCameraExperiment, bool instanceBoundsDebug,
        bool skipAllCutscenes, int engineTickRate, bool runtimeUpgrade = false)
    {
        EnsureOrdinaryPath(gameDirectory);
        EnsureOrdinaryPath(Path.Combine(gameDirectory, GameInstallLocation.ExecutableName));
        if (!File.Exists(source)) throw new IOException("The display helper is missing from this application.");
        if (!File.Exists(Path.Combine(gameDirectory, GameInstallLocation.ExecutableName)))
            throw new IOException("The selected game executable was not found.");

        gameDirectory = Path.GetFullPath(gameDirectory);
        string targetShim = DisplayShim.ShimPath(gameDirectory);
        string targetConfig = DisplayShim.ConfigPath(gameDirectory);
        EnsureOrdinaryPath(targetShim);
        EnsureOrdinaryPath(targetConfig);
        byte[] sourceBytes = File.ReadAllBytes(source);
        byte[]? previousShim = ReadExisting(targetShim);
        byte[]? previousConfig = ReadExisting(targetConfig);
        string targetId = Hash(Encoding.UTF8.GetBytes(gameDirectory.ToUpperInvariant()));
        string ownershipPath = Path.Combine(recoveryRoot, "display-ownership", targetId + ".json");
        EnsureOrdinaryPath(ownershipPath);
        byte[]? previousOwnership = ReadExisting(ownershipPath);

        // A launch-time upgrade may replace only a verified Gizmo-owned helper.
        // Keep the user's existing configuration byte-for-byte.
        if (runtimeUpgrade && (!IsVerifiedRuntimeCandidate(gameDirectory, previousShim, previousConfig,
                previousOwnership, recoveryRoot) || !IsRuntimeReplacementAllowed(previousShim!, sourceBytes)))
            throw new IOException("The older display helper could not be verified for a runtime upgrade.");

        if (previousOwnership is not null)
        {
            Ownership ownership = JsonSerializer.Deserialize<Ownership>(previousOwnership)
                ?? throw new IOException("The display helper ownership record is invalid.");
            bool isOwned = MatchesOwnership(ownership, gameDirectory, previousShim, previousConfig);
            if (!isOwned && !IsAcceptedHudRefreshMigration(gameDirectory, sourceBytes,
                    previousShim, previousConfig, previousOwnership))
                throw new IOException("The display helper or its settings changed outside Gizmo. Restore the owned files before applying settings.");
        }
        else if (previousShim is not null || previousConfig is not null)
        {
            bool currentPackage = previousShim is not null && sourceBytes.AsSpan().SequenceEqual(previousShim);
            bool knownPriorRelease = IsKnownPriorReleaseMigration(gameDirectory, previousShim, previousConfig);
            if (previousShim is null || previousConfig is null || (!currentPackage && !knownPriorRelease) ||
                !Encoding.UTF8.GetString(previousConfig).StartsWith("# Written by Gizmo 86.", StringComparison.Ordinal))
                throw new IOException("An unrecognized display helper or settings file is present. Gizmo will not overwrite it.");
        }
        byte[] configBytes = runtimeUpgrade ? previousConfig! : Encoding.UTF8.GetBytes(DisplayShim.RenderConfig(mode, videoMode, presentation,
            fovScale, skipIntro, modernHudCorners, showFpsCounter, frameLimitFps, vSync, wireframeMode,
            effectorDebugDraw, freeCameraExperiment, instanceBoundsDebug, skipAllCutscenes, engineTickRate));
        byte[] ownershipBytes = JsonSerializer.SerializeToUtf8Bytes(
            new Ownership(gameDirectory, Hash(sourceBytes), Hash(configBytes)));
        _files.Add(new(targetShim, previousShim, sourceBytes));
        // Retain the unchanged config in the journal too. Recovery needs the complete
        // verified shim/config/ownership snapshot when restoring a later external edit.
        _files.Add(new(targetConfig, previousConfig, configBytes));
        _files.Add(new(ownershipPath, previousOwnership, ownershipBytes));

        _journalDirectory = Path.Combine(recoveryRoot, "settings-apply", Guid.NewGuid().ToString("N"));
        EnsureOrdinaryPath(_journalDirectory);
        Directory.CreateDirectory(_journalDirectory);
        // Exact bytes and destination paths survive a crash or a failed rollback.
        File.WriteAllText(Path.Combine(_journalDirectory, "files.json"), JsonSerializer.Serialize(_files));
    }

    public static OwnedDisplayPreparation Prepare(string gameDirectory, string source,
        DisplayModeChoice mode, VideoScalingMode videoMode, string recoveryRoot,
        PresentationMode presentation = PresentationMode.Windowed, float fovScale = 1.0f,
        bool skipIntro = false, bool modernHudCorners = false, bool showFpsCounter = false,
        int frameLimitFps = 0, bool vSync = true, bool wireframeMode = false,
        bool effectorDebugDraw = false, bool freeCameraExperiment = false, bool instanceBoundsDebug = false,
        bool skipAllCutscenes = false, int engineTickRate = 0) =>
        new(gameDirectory, source, mode, videoMode, recoveryRoot, presentation, fovScale, skipIntro,
            modernHudCorners, showFpsCounter, frameLimitFps, vSync, wireframeMode, effectorDebugDraw,
            freeCameraExperiment, instanceBoundsDebug, skipAllCutscenes, engineTickRate);

    public string RecoveryDirectory => _journalDirectory;

    /// <summary>Upgrade only a verified known prior release; leave display settings unchanged.</summary>
    public static OwnedDisplayPreparation? PrepareKnownRuntimeUpgrade(string gameDirectory, string source, string recoveryRoot)
    {
        EnsureOrdinaryPath(gameDirectory);
        EnsureOrdinaryPath(DisplayShim.ShimPath(gameDirectory));
        EnsureOrdinaryPath(DisplayShim.ConfigPath(gameDirectory));
        string fullDirectory = Path.GetFullPath(gameDirectory);
        string targetId = Hash(Encoding.UTF8.GetBytes(fullDirectory.ToUpperInvariant()));
        string ownershipPath = Path.Combine(recoveryRoot, "display-ownership", targetId + ".json");
        EnsureOrdinaryPath(ownershipPath);
        byte[]? shim = ReadExisting(DisplayShim.ShimPath(gameDirectory));
        byte[]? config = ReadExisting(DisplayShim.ConfigPath(gameDirectory));
        byte[]? ownership = ReadExisting(ownershipPath);
        if (!IsVerifiedRuntimeCandidate(fullDirectory, shim, config, ownership, recoveryRoot)) return null;
        if (!File.Exists(source)) throw new IOException("The display helper is missing from this application.");
        if (!IsRuntimeReplacementAllowed(shim!, File.ReadAllBytes(source))) return null;
        return new(gameDirectory, source, DisplayModes.All[0], VideoScalingMode.Fit, recoveryRoot,
            PresentationMode.Windowed, 1, false, false, false, 0, true, false, false, false, false,
            false, 0, runtimeUpgrade: true);
    }

    /// <summary>Read-only ownership check; never creates a journal or changes a game file.</summary>
    public static DisplayShimOutcome ValidateExisting(string gameDirectory, string source, string recoveryRoot)
    {
        try
        {
            EnsureOrdinaryPath(gameDirectory);
            EnsureOrdinaryPath(Path.Combine(gameDirectory, GameInstallLocation.ExecutableName));
            string shimPath = DisplayShim.ShimPath(gameDirectory), configPath = DisplayShim.ConfigPath(gameDirectory);
            EnsureOrdinaryPath(shimPath); EnsureOrdinaryPath(configPath);
            byte[]? shim = ReadExisting(shimPath), config = ReadExisting(configPath);
            string targetId = Hash(Encoding.UTF8.GetBytes(Path.GetFullPath(gameDirectory).ToUpperInvariant()));
            string ownershipPath = Path.Combine(recoveryRoot, "display-ownership", targetId + ".json");
            EnsureOrdinaryPath(ownershipPath);
            byte[]? record = ReadExisting(ownershipPath);
            if (record is not null)
            {
                Ownership? owner = JsonSerializer.Deserialize<Ownership>(record);
                bool isOwned = MatchesOwnership(owner, Path.GetFullPath(gameDirectory), shim, config);
                if (isOwned) return DisplayShimOutcome.Ok("Owned display helper and settings confirmed.");
                byte[]? sourceBytes = File.Exists(source) ? File.ReadAllBytes(source) : null;
                if (sourceBytes is not null && IsAcceptedHudRefreshMigration(gameDirectory, sourceBytes, shim, config, record))
                    return DisplayShimOutcome.Ok("Accepted HUD refresh profile recognized. Apply settings to adopt it safely.");
                return DisplayShimOutcome.Failed("The display helper or settings changed outside Gizmo. The files were preserved.");
            }
            if (shim is null && config is null) return DisplayShimOutcome.Ok("Apply settings to prepare the display helper.");
            if (shim is not null && config is not null && File.Exists(source) &&
                File.ReadAllBytes(source).AsSpan().SequenceEqual(shim) &&
                Encoding.UTF8.GetString(config).StartsWith("# Written by Gizmo 86.", StringComparison.Ordinal))
                return DisplayShimOutcome.Ok("Existing Gizmo display helper confirmed.");
            if (IsKnownPriorReleaseMigration(gameDirectory, shim, config))
                return DisplayShimOutcome.Ok("The exact prior Gizmo helper is confirmed. Apply settings to update and adopt it safely.");
            return DisplayShimOutcome.Failed("An unrecognized display helper or settings file is present. Gizmo will not overwrite it.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or JsonException)
        {
            return DisplayShimOutcome.Failed($"Display helper ownership could not be confirmed: {ex.Message}");
        }
    }

    /// <summary>
    /// Returns true only when the current ownership record can be matched to the exact
    /// helper and config bytes from a previously successful Gizmo apply journal.
    /// </summary>
    public static bool CanRestoreLastOwnedFiles(string gameDirectory, string recoveryRoot)
    {
        try
        {
            return TryReadOwnedSnapshot(gameDirectory, recoveryRoot, out _, out _, out _, out _);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                   System.Security.SecurityException or JsonException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Restores only bytes proven by the current ownership record and a successful
    /// previous apply journal. The files currently on disk are journaled first.
    /// </summary>
    public static DisplayShimOutcome RestoreLastOwnedFiles(string gameDirectory, string recoveryRoot)
    {
        string? journalDirectory = null;
        var written = new List<SavedFile>();
        try
        {
            if (!TryReadOwnedSnapshot(gameDirectory, recoveryRoot, out string fullDirectory,
                    out string ownershipPath, out byte[] ownershipBytes, out OwnedSnapshot snapshot))
                return DisplayShimOutcome.Failed(
                    "Gizmo could not find an exact, previously applied copy to restore. No files were changed.");

            string shimPath = DisplayShim.ShimPath(fullDirectory);
            string configPath = DisplayShim.ConfigPath(fullDirectory);
            byte[]? previousShim = ReadExisting(shimPath);
            byte[]? previousConfig = ReadExisting(configPath);
            byte[]? previousOwnership = ReadExisting(ownershipPath);
            if (!previousOwnership.AsSpan().SequenceEqual(ownershipBytes))
                return DisplayShimOutcome.Failed(
                    "The ownership record changed during recovery. No files were changed.");

            var files = new List<SavedFile>
            {
                new(shimPath, previousShim, snapshot.ShimBytes),
                new(configPath, previousConfig, snapshot.ConfigBytes),
                new(ownershipPath, previousOwnership, snapshot.OwnershipBytes)
            };

            if (files.All(file => Same(ReadExisting(file.Path), file.Next)))
                return DisplayShimOutcome.Ok("The last Gizmo-owned display files are already restored.");

            journalDirectory = Path.Combine(recoveryRoot, "settings-apply", Guid.NewGuid().ToString("N"));
            EnsureOrdinaryPath(journalDirectory);
            Directory.CreateDirectory(journalDirectory);
            File.WriteAllText(Path.Combine(journalDirectory, "files.json"), JsonSerializer.Serialize(files));

            // Recheck the whole set immediately before the first write so a concurrent
            // edit cannot be mistaken for the bytes that this recovery is preserving.
            if (files.Any(file => !Same(ReadExisting(file.Path), file.Previous)))
                throw new IOException("A display file changed while recovery was being prepared. No files were changed.");

            foreach (SavedFile file in files)
            {
                EnsureOrdinaryPath(file.Path);
                AtomicWrite(file.Path, file.Next);
                written.Add(file);
                if (!Same(ReadExisting(file.Path), file.Next))
                    throw new IOException("A restored display file could not be confirmed.");
            }

            File.WriteAllText(Path.Combine(journalDirectory, "result.txt"),
                "Restored the last verified Gizmo-owned display files.");
            return DisplayShimOutcome.Ok(
                "Restored the last verified Gizmo-owned display files. The replaced files are preserved in the recovery journal.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                   System.Security.SecurityException or JsonException or ArgumentException)
        {
            var rollbackFailures = new List<string>();
            foreach (SavedFile file in written.AsEnumerable().Reverse())
            {
                try
                {
                    if (!Same(ReadExisting(file.Path), file.Next))
                        throw new IOException("The file changed after recovery and was left untouched.");
                    if (file.Previous is null) File.Delete(file.Path);
                    else AtomicWrite(file.Path, file.Previous);
                    if (!Same(ReadExisting(file.Path), file.Previous))
                        throw new IOException("The previous bytes could not be confirmed.");
                }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException)
                {
                    rollbackFailures.Add($"{Path.GetFileName(file.Path)}: {rollbackError.Message}");
                }
            }

            string recovery = journalDirectory is null ? string.Empty : $" Recovery journal: {journalDirectory}.";
            string rollback = rollbackFailures.Count == 0 ? string.Empty :
                $" Rollback needs attention: {string.Join(" ", rollbackFailures)}";
            return DisplayShimOutcome.Failed($"Could not restore the owned display files: {ex.Message}{rollback}{recovery}");
        }
    }

    private static bool TryReadOwnedSnapshot(string gameDirectory, string recoveryRoot,
        out string fullDirectory, out string ownershipPath, out byte[] ownershipBytes, out OwnedSnapshot snapshot,
        bool requireExternalChange = true)
    {
        fullDirectory = Path.GetFullPath(gameDirectory);
        string shimPath = DisplayShim.ShimPath(fullDirectory);
        string configPath = DisplayShim.ConfigPath(fullDirectory);
        string targetId = Hash(Encoding.UTF8.GetBytes(fullDirectory.ToUpperInvariant()));
        ownershipPath = Path.Combine(recoveryRoot, "display-ownership", targetId + ".json");
        ownershipBytes = [];
        snapshot = null!;

        EnsureOrdinaryPath(fullDirectory);
        EnsureOrdinaryPath(Path.Combine(fullDirectory, GameInstallLocation.ExecutableName));
        EnsureOrdinaryPath(shimPath);
        EnsureOrdinaryPath(configPath);
        EnsureOrdinaryPath(ownershipPath);
        EnsureOrdinaryPath(recoveryRoot);

        byte[]? currentShim = ReadExisting(shimPath);
        byte[]? currentConfig = ReadExisting(configPath);
        byte[]? currentOwnership = ReadExisting(ownershipPath);
        if (currentOwnership is null) return false;
        Ownership? owner = JsonSerializer.Deserialize<Ownership>(currentOwnership);
        if (owner is null || !string.Equals(owner.Directory, fullDirectory, StringComparison.OrdinalIgnoreCase))
            return false;
        if (requireExternalChange && currentShim is not null && currentConfig is not null &&
            Hash(currentShim) == owner.ShimHash && Hash(currentConfig) == owner.ConfigHash)
            return false;

        string journalRoot = Path.Combine(recoveryRoot, "settings-apply");
        if (!Directory.Exists(journalRoot)) return false;
        EnsureOrdinaryPath(journalRoot);
        string shimNeedle = JsonSerializer.Serialize(shimPath).Trim('"');
        string configNeedle = JsonSerializer.Serialize(configPath).Trim('"');
        string ownerNeedle = JsonSerializer.Serialize(ownershipPath).Trim('"');
        string expectedOwnershipPath = ownershipPath;

        foreach (string directory in Directory.EnumerateDirectories(journalRoot)
                     .OrderByDescending(path => Directory.GetLastWriteTimeUtc(path)))
        {
            EnsureOrdinaryPath(directory);
            string resultPath = Path.Combine(directory, "result.txt");
            string filesPath = Path.Combine(directory, "files.json");
            EnsureOrdinaryPath(resultPath);
            EnsureOrdinaryPath(filesPath);
            if (!File.Exists(resultPath) || !File.Exists(filesPath) ||
                !string.Equals(File.ReadAllText(resultPath).Trim(), "Applied successfully.", StringComparison.Ordinal))
                continue;

            string serialized = File.ReadAllText(filesPath);
            if (!serialized.Contains(shimNeedle, StringComparison.OrdinalIgnoreCase) ||
                !serialized.Contains(configNeedle, StringComparison.OrdinalIgnoreCase) ||
                !serialized.Contains(ownerNeedle, StringComparison.OrdinalIgnoreCase))
                continue;

            List<SavedFile>? files = JsonSerializer.Deserialize<List<SavedFile>>(serialized);
            SavedFile? savedShim = files?.FirstOrDefault(file =>
                string.Equals(Path.GetFullPath(file.Path), shimPath, StringComparison.OrdinalIgnoreCase));
            SavedFile? savedConfig = files?.FirstOrDefault(file =>
                string.Equals(Path.GetFullPath(file.Path), configPath, StringComparison.OrdinalIgnoreCase));
            SavedFile? savedOwnership = files?.FirstOrDefault(file =>
                string.Equals(Path.GetFullPath(file.Path), expectedOwnershipPath, StringComparison.OrdinalIgnoreCase));
            if (savedShim?.Next is null || savedConfig?.Next is null || savedOwnership?.Next is null ||
                !savedOwnership.Next.AsSpan().SequenceEqual(currentOwnership) ||
                Hash(savedShim.Next) != owner.ShimHash || Hash(savedConfig.Next) != owner.ConfigHash)
                continue;

            snapshot = new OwnedSnapshot(savedOwnership.Next, savedShim.Next, savedConfig.Next);
            ownershipBytes = currentOwnership;
            return true;
        }

        return false;
    }

    public void Commit()
    {
        foreach (SavedFile file in _files)
        {
            EnsureOrdinaryPath(file.Path);
            if (!Same(ReadExisting(file.Path), file.Previous))
                throw new IOException("A display file changed while settings were being prepared. Apply was stopped.");
        }
        foreach (SavedFile file in _files)
        {
            EnsureOrdinaryPath(file.Path);
            if (!Same(ReadExisting(file.Path), file.Previous))
                throw new IOException("A display file changed while settings were being prepared. Apply was stopped.");
            if (Same(file.Previous, file.Next)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(file.Path)!);
            AtomicWrite(file.Path, file.Next);
            _written.Add(file);
            if (!Same(ReadExisting(file.Path), file.Next))
                throw new IOException("The display files could not be read back to confirm the change.");
        }
    }

    public DisplayShimOutcome Rollback()
    {
        var failures = new List<string>();
        foreach (SavedFile file in _written.AsEnumerable().Reverse())
        {
            try
            {
                EnsureOrdinaryPath(file.Path);
                if (!Same(ReadExisting(file.Path), file.Next))
                    throw new IOException("The file changed after Apply; it was preserved.");
                if (file.Previous is null) File.Delete(file.Path);
                else AtomicWrite(file.Path, file.Previous);
                if (!Same(ReadExisting(file.Path), file.Previous))
                    throw new IOException("The restored file could not be confirmed.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failures.Add($"{Path.GetFileName(file.Path)}: {ex.Message}");
            }
        }
        return failures.Count == 0
            ? DisplayShimOutcome.Ok("Previous display files restored.")
            : DisplayShimOutcome.Failed(string.Join(" ", failures) + $" Recovery files: {_journalDirectory}");
    }

    public void RecordRegistryCapture(GameRegistryCapture capture) =>
        File.WriteAllText(Path.Combine(_journalDirectory, "registry.json"), JsonSerializer.Serialize(capture));

    public void Complete() => File.WriteAllText(Path.Combine(_journalDirectory, "result.txt"), "Applied successfully.");

    public static void EnsureOrdinaryPath(string path)
    {
        string? current = Path.GetFullPath(path);
        while (!string.IsNullOrEmpty(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked game or helper paths cannot be changed by Gizmo.");
            current = Path.GetDirectoryName(current);
        }
    }

    // Narrow migration for the user-accepted HudRefreshStable profile. It is permitted only
    // when the game build, exact staged INI, prior ownership record, and helper code fingerprint
    // all match the captured candidate. No other externally changed helper is adopted.
    private const string AcceptedProfileHelperFingerprint = "06E3A3B442DD954E76130F6500EB89E3189121AA9AFE1DBC9DAAB7970C050529";
    private const string AcceptedProfileConfigHash = "B2218E665F941ACCA86102DE46BE673592F1CF2CB0F5097B1DBD00141D4D4CFC";
    private const string AcceptedGameExecutableHash = "0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7";
    private const string PreviousOwnedHelperHash = "044988A5251C363B82A71186DF11F79A991A2EDD3D81E30AEDF958ACEEEA1E3B";
    private const string PreviousOwnedConfigHash = "22E00DFA94E829FC1A06F48E7CEA9387B97A0883E7EA8F18113F84763BC948C3";

    // One-time, exact migration for the verified RC49 helper installed in the user's
    // supported PC game folder without its local ownership record. All three fingerprints
    // must match; arbitrary DLLs or edited settings remain rejected.
    private const string KnownPriorReleaseHelperHash = "DD33ECCB73DC0136A4C3372228C711CC59E8B0F42049D7A122B1F608994F1078";
    // Exact RC181 packaged helper, paired with the same captured configuration and supported game.
    private const string Rc181HelperHash = "8511CA0C2071C421B327B1F96650274E2141B5ECD6E50B208F08EC7BCCC6F31A";
    private const string Rc181ConfigHash = "EC74B958BDD71EADB2F00489B1B6D91D51FA968BEAE6EBF24064568C5DC8DAC5";
    // Exact RC186 helper; accept only with the same verified configuration and game.
    private const string Rc186HelperHash = "DECDA7A98BD87786CA207FFDA4FE55F6F22B64E7C7888AB986EECCDA6F4F9980";
    private const string Rc187HelperHash = "3D534277AC206275093AAA8DCE4E4323D5D157473F1B7C52ADA00B9A6DCD4969";
    private const string Rc191HelperHash = "4275261C9CDC0A48347D5961564121D946A687DB1DBEA44DD756E55F37D99929";
    private const string Rc192HelperHash = "8490943EC65789E087298C79AD0E4C800E8E472FCDFE684217E21EA6B96FD8F2";
    private const string Rc195HelperHash = "4CB38E5B7BDA35D4BB2EED65A7A9E79B400A57037FA6531044DD8822B42B8B98";
    private const string Rc194HelperHash = "90E7A6D88564885253C6381A5E78A860764A309AEBDFE9DB85A87C5BA0A19F47";
    private const string Rc193HelperHash = "EE1092B0DFA51442722E389FB36A79D99A4FE797172A961272FD9A4719F76A87";
    private const string Rc190HelperHash = "5354FB21A2397100539050A2EDD58A870C3B9AAE1D33B32D72D120D9F1BDBAA9";
    private const string Rc188HelperHash = "EEB4FA4079F2C19193CC50545D5FBAEB5F200388149386E83B26A3E30140933A";
    private const string KnownPriorReleaseConfigHash = "EC48EA940F6EA4FA85F772C4B2C2FD25D57FE93349AB2F630D716D58800105BE";
    private const string SupportedPcExecutableHash = "1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F";

    private static bool MatchesOwnership(Ownership? owner, string gameDirectory, byte[]? shim, byte[]? config) =>
        owner is not null && string.Equals(owner.Directory, gameDirectory, StringComparison.OrdinalIgnoreCase) &&
        shim is not null && config is not null && Hash(shim) == owner.ShimHash && Hash(config) == owner.ConfigHash;

    private static int PriorHelperRelease(string helperHash) => helperHash switch
    {
        KnownPriorReleaseHelperHash => 49,
        Rc181HelperHash => 181,
        Rc186HelperHash => 186,
        Rc187HelperHash => 187,
        Rc188HelperHash => 188,
        Rc190HelperHash => 190,
        Rc191HelperHash => 191,
        Rc192HelperHash => 192,
        Rc193HelperHash => 193,
        Rc194HelperHash => 194,
        Rc195HelperHash => 195,
        _ => 0
    };

    private static bool IsRuntimeReplacementAllowed(byte[] shim, byte[] source)
    {
        string shimHash = Hash(shim), sourceHash = Hash(source);
        int installedRelease = PriorHelperRelease(shimHash), sourceRelease = PriorHelperRelease(sourceHash);
        return shimHash != sourceHash && installedRelease != 0 &&
            (sourceRelease == 0 || sourceRelease > installedRelease);
    }

    private static bool IsVerifiedRuntimeCandidate(string gameDirectory, byte[]? shim, byte[]? config,
        byte[]? record, string recoveryRoot)
    {
        if (shim is null || config is null || PriorHelperRelease(Hash(shim)) == 0) return false;
        if (record is null) return IsKnownPriorReleaseMigration(gameDirectory, shim, config);
        try
        {
            if (!MatchesOwnership(JsonSerializer.Deserialize<Ownership>(record), gameDirectory, shim, config)) return false;
            if (IsKnownPriorReleaseMigration(gameDirectory, shim, config)) return true;
            return TryReadOwnedSnapshot(gameDirectory, recoveryRoot, out _, out _, out byte[] snapshotRecord,
                    out OwnedSnapshot snapshot, requireExternalChange: false) &&
                Same(record, snapshotRecord) && Same(shim, snapshot.ShimBytes) && Same(config, snapshot.ConfigBytes);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsKnownPriorReleaseMigration(string gameDirectory, byte[]? shim, byte[]? config)
    {
        if (shim is null || config is null) return false;
        string shimHash = Hash(shim), configHash = Hash(config);
        if (!((shimHash == KnownPriorReleaseHelperHash && configHash == KnownPriorReleaseConfigHash) ||
              ((shimHash == Rc181HelperHash || shimHash == Rc186HelperHash) && configHash == Rc181ConfigHash)))
            return false;
        try
        {
            string executable = Path.Combine(Path.GetFullPath(gameDirectory), GameInstallLocation.ExecutableName);
            return File.Exists(executable) && Hash(File.ReadAllBytes(executable)) == SupportedPcExecutableHash;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            return false;
        }
    }

    private static bool IsAcceptedHudRefreshMigration(string gameDirectory, byte[] sourceBytes,
        byte[]? shim, byte[]? config, byte[]? ownershipBytes)
    {
        if (shim is null || config is null || ownershipBytes is null) return false;
        try
        {
            Ownership? oldOwner = JsonSerializer.Deserialize<Ownership>(ownershipBytes);
            string fullDirectory = Path.GetFullPath(gameDirectory);
            if (oldOwner is null ||
                !string.Equals(oldOwner.Directory, fullDirectory, StringComparison.OrdinalIgnoreCase) ||
                oldOwner.ShimHash != PreviousOwnedHelperHash || oldOwner.ConfigHash != PreviousOwnedConfigHash ||
                Hash(config) != AcceptedProfileConfigHash ||
                HelperFingerprint(shim) != AcceptedProfileHelperFingerprint ||
                HelperFingerprint(sourceBytes) != AcceptedProfileHelperFingerprint)
                return false;

            string gameExe = Path.Combine(fullDirectory, GameInstallLocation.ExecutableName);
            return File.Exists(gameExe) && Hash(File.ReadAllBytes(gameExe)) == AcceptedGameExecutableHash;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    // Ignore only the compiler's COFF timestamp and the matching .buildid timestamp.
    // All code, data, exports, and layout bytes remain part of the SHA-256 fingerprint.
    private static string HelperFingerprint(byte[] image)
    {
        if (image.Length != 422912 || image[0] != (byte)'M' || image[1] != (byte)'Z') return string.Empty;
        int pe = BitConverter.ToInt32(image, 0x3C);
        if (pe < 0 || pe > image.Length - 24 || image[pe] != (byte)'P' || image[pe + 1] != (byte)'E' ||
            image[pe + 2] != 0 || image[pe + 3] != 0 || BitConverter.ToUInt16(image, pe + 4) != 0x14C)
            return string.Empty;

        int sectionCount = BitConverter.ToUInt16(image, pe + 6);
        int optionalHeaderSize = BitConverter.ToUInt16(image, pe + 20);
        int sectionTable = pe + 24 + optionalHeaderSize;
        if (sectionCount is <= 0 or > 96 || sectionTable < 0 || sectionTable > image.Length - sectionCount * 40)
            return string.Empty;

        byte[] normalized = (byte[])image.Clone();
        Array.Clear(normalized, pe + 8, 4); // COFF timestamp
        bool foundBuildId = false;
        for (int i = 0; i < sectionCount; i++)
        {
            int header = sectionTable + i * 40;
            string name = Encoding.ASCII.GetString(image, header, 8).TrimEnd('\0');
            if (name != ".buildid") continue;
            int rawSize = BitConverter.ToInt32(image, header + 16);
            int rawOffset = BitConverter.ToInt32(image, header + 20);
            if (rawOffset < 0 || rawSize < 8 || rawOffset > image.Length - rawSize) return string.Empty;
            Array.Clear(normalized, rawOffset + 4, 4); // LLVM build-id timestamp
            foundBuildId = true;
            break;
        }
        return foundBuildId ? Hash(normalized) : string.Empty;
    }

    private static byte[]? ReadExisting(string path) => File.Exists(path) ? File.ReadAllBytes(path) : null;
    private static bool Same(byte[]? a, byte[]? b) => a is null ? b is null : b is not null && a.AsSpan().SequenceEqual(b);
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static void AtomicWrite(string path, byte[] bytes)
    {
        string temporary = path + ".gizmo-" + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}




