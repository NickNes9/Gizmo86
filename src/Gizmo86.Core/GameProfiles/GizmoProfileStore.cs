using System.Security.Cryptography;
using System.Text.Json;

namespace Gizmo86.Core.GameProfiles;

/// <summary>
/// Stores Gizmo profiles and opaque copies of the game's save container.
/// Save payload bytes are deliberately not interpreted by this class.
/// </summary>
public sealed class GizmoProfileStore : IProfileSettingsBackend
{
    private const int CurrentSchemaVersion = 1;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _root;
    private readonly string _catalogPath;
    private ProfileCatalog _catalog = new();
    private bool _loaded;

    public GizmoProfileStore(string rootDirectory)
    {
        _root = Path.GetFullPath(rootDirectory);
        _catalogPath = Path.Combine(_root, "profiles.json");
    }

    public string RootDirectory => _root;
    public PendingProfileSaveCapture? PendingCapture
    {
        get
        {
            EnsureLoaded();
            return string.IsNullOrWhiteSpace(_catalog.PendingCaptureProfileId) ||
                   string.IsNullOrWhiteSpace(_catalog.PendingCaptureGameSavePath)
                ? null
                : new PendingProfileSaveCapture(_catalog.PendingCaptureProfileId, _catalog.PendingCaptureGameSavePath);
        }
    }
    public IReadOnlyList<GizmoProfileSummary> Profiles
    {
        get
        {
            EnsureLoaded();
            return _catalog.Profiles.Select(Summarize).ToArray();
        }
    }

    public GizmoProfileSummary? ActiveProfile
    {
        get
        {
            EnsureLoaded();
            var profile = Find(_catalog.ActiveProfileId);
            return profile is null ? null : Summarize(profile);
        }
    }

    public IReadOnlyList<GizmoSaveSnapshot> GetSaves(string profileId)
    {
        EnsureLoaded();
        return FindRequired(profileId).Saves.OrderByDescending(save => save.CreatedUtc).ToArray();
    }

    /// <summary>Returns the statistics file owned by one profile and selected save.</summary>
    public string GetGameplayStatisticsPath(string profileId, string? saveId)
    {
        EnsureLoaded();
        GizmoProfile profile = FindRequired(profileId);
        string scope = "unselected";
        if (saveId is not null)
        {
            if (!profile.Saves.Any(save => string.Equals(save.Id, saveId, StringComparison.Ordinal)))
                throw new InvalidOperationException("That saved game is not in this profile.");
            scope = saveId;
        }
        return Path.Combine(ProfileDirectory(profile), "statistics", $"observations-{scope}.json");
    }

    public string? GetSettingJson(string profileId, string key)
    {
        EnsureLoaded();
        return FindRequired(profileId).Settings.TryGetValue(key, out string? json) ? json : null;
    }

    public void SetSettingJson(string profileId, string key, string json)
    {
        EnsureLoaded();
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        using (JsonDocument.Parse(json)) { }
        FindRequired(profileId).Settings[key] = json;
        SaveCatalog();
    }

    public GizmoProfileSummary EnsureDefaultProfile(string? launcherPath, string? existingSavePath)
    {
        EnsureLoaded();
        if (_catalog.Profiles.Count > 0)
        {
            var selected = Find(_catalog.ActiveProfileId);
            if (selected is not null) return Summarize(selected);
            selected = _catalog.Profiles[0];
            _catalog.ActiveProfileId = selected.Id;
            SaveCatalog();
            return Summarize(selected);
        }

        var profile = new GizmoProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = "Default",
            LauncherPath = NormalizeOptionalPath(launcherPath)
        };
        _catalog.Profiles.Add(profile);
        _catalog.ActiveProfileId = profile.Id;
        if (File.Exists(existingSavePath) && PcSaveContainerReader.Read(existingSavePath!).IsValid)
            AddSnapshot(profile, "Existing game save", existingSavePath!);
        SaveCatalog();
        return Summarize(profile);
    }

    public GizmoProfileSummary CreateProfile(string name, string? launcherPath, string? seedSavePath = null)
    {
        EnsureLoaded();
        string cleanName = ValidateName(name);
        var profile = new GizmoProfile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = cleanName,
            LauncherPath = NormalizeOptionalPath(launcherPath),
            AllowUnprofiledGameSaveFallback = false,
            InstallSaveDetached = true
        };
        _catalog.Profiles.Add(profile);
        // The UI's New Profile flow deliberately passes no seed. Keep explicit
        // seeding available for imports and disposable fixture setup only.
        if (File.Exists(seedSavePath) && PcSaveContainerReader.Read(seedSavePath!).IsValid)
            AddSnapshot(profile, "Copied starting save", seedSavePath!);
        SaveCatalog();
        return Summarize(profile);
    }

    public void SetActiveProfile(string profileId, bool gameRunning)
    {
        EnsureLoaded();
        _ = FindRequired(profileId);
        if (gameRunning)
            throw new InvalidOperationException("Close Pitfall before changing profiles.");
        _catalog.ActiveProfileId = profileId;
        SaveCatalog();
    }

    /// <summary>
    /// Switches the selected profile while preserving the save currently in its install
    /// and staging the incoming profile's selected save. This is intended for an offline
    /// profile switch; the game must be confirmed closed by the caller.
    /// </summary>
    public ProfileSaveSwitchResult SwitchProfileAndStageSave(string profileId, bool gameRunning, string? sharedLauncherPath = null)
    {
        EnsureLoaded();
        if (gameRunning)
            return ProfileSaveSwitchResult.Failed("Close Pitfall before switching profiles.");
        GizmoProfile target = FindRequired(profileId);
        GizmoProfile? current = _catalog.Profiles.FirstOrDefault(profile =>
            string.Equals(profile.Id, _catalog.ActiveProfileId, StringComparison.Ordinal));
        if (current is null)
            return ProfileSaveSwitchResult.Failed("The active profile could not be identified; no save was changed.");
        if (string.Equals(current.Id, target.Id, StringComparison.Ordinal))
            return new(true, "This profile is already selected.", null);
        if (_catalog.PendingCaptureProfileId.Length != 0)
            return ProfileSaveSwitchResult.Failed("A previous save capture is still pending. Let Gizmo finish recovery before switching profiles.");

        string? currentSavePath = GameSavePathForProfile(current, sharedLauncherPath);
        string? targetSavePath = GameSavePathForProfile(target, sharedLauncherPath);
        if (targetSavePath is null)
            return ProfileSaveSwitchResult.Failed("Choose a valid Pitfall game executable for the profile before switching its save.");
        if (currentSavePath is not null &&
            string.Equals(Path.GetFullPath(currentSavePath), Path.GetFullPath(targetSavePath), StringComparison.OrdinalIgnoreCase) &&
            target.SelectedSaveId is null && target.AllowUnprofiledGameSaveFallback)
            return ProfileSaveSwitchResult.Failed("This legacy profile still shares the install save. Import or capture a save for it before switching, so another profile's progress cannot be used by mistake.");

        ProfileSavePreparation validation = ValidateLaunchPreparation(profileId, sharedLauncherPath);
        if (!validation.Success)
            return ProfileSaveSwitchResult.Failed($"The selected profile save was not staged. {validation.Message}");

        string? capturedOutgoingHash = null;
        if (CanCaptureIdleInstallSave(current) && currentSavePath is not null && File.Exists(currentSavePath))
        {
            PcSaveContainerRead currentSave = PcSaveContainerReader.Read(currentSavePath);
            if (!currentSave.IsValid)
                return ProfileSaveSwitchResult.Failed($"The current install save is invalid and was left untouched. {currentSave.Message}");
            try
            {
                GizmoSaveSnapshot? captured = CaptureCurrentGameSave(current.Id, currentSavePath);
                if (captured is null || !string.Equals(captured.Sha256, currentSave.Sha256, StringComparison.OrdinalIgnoreCase))
                    return ProfileSaveSwitchResult.Failed("The install save changed while the profile switch was being prepared. No incoming save was staged.");
                capturedOutgoingHash = currentSave.Sha256;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Security.SecurityException)
            {
                return ProfileSaveSwitchResult.Failed($"The current profile save could not be preserved; no profile switch was made. {error.Message}");
            }
        }

        if (currentSavePath is not null && capturedOutgoingHash is not null &&
            string.Equals(Path.GetFullPath(currentSavePath), Path.GetFullPath(targetSavePath), StringComparison.OrdinalIgnoreCase) &&
            (!File.Exists(currentSavePath) || !string.Equals(ComputeHash(currentSavePath), capturedOutgoingHash, StringComparison.OrdinalIgnoreCase)))
            return ProfileSaveSwitchResult.Failed("The install save changed during the profile switch. The captured copy was kept and the incoming save was not staged.");

        string previousProfileId = current.Id;
        try { SetActiveProfile(profileId, gameRunning: false); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Security.SecurityException)
        {
            return ProfileSaveSwitchResult.Failed($"The profile could not be selected. {error.Message}");
        }

        if (target.SelectedSaveId is null && !target.AllowUnprofiledGameSaveFallback)
        {
            return new(true,
                $"Switched to {target.Name}. This profile has no save yet; Gizmo will start fresh when you launch Pitfall, with the current install save protected. " +
                (current.SelectedSaveId is { } freshCurrentSaveId
                    ? $"The previous profile's current save was captured as “{current.Saves.FirstOrDefault(save => save.Id == freshCurrentSaveId)?.Name ?? "saved copy"}”."
                    : "The previous profile had no readable install save to capture."),
                current.SelectedSaveId is { } currentId ? current.Saves.FirstOrDefault(save => save.Id == currentId)?.Name : null);
        }

        ProfileSavePreparation staged = PrepareLaunch(profileId, sharedLauncherPath);
        if (!staged.Success)
        {
            if (_catalog.PendingCaptureProfileId.Length == 0)
            {
                try { SetActiveProfile(previousProfileId, gameRunning: false); }
                catch (Exception restoreError) when (restoreError is IOException or UnauthorizedAccessException or InvalidDataException or System.Security.SecurityException) { }
            }
            return ProfileSaveSwitchResult.Failed(staged.Message);
        }

        try
        {
            _ = CaptureAfterExit(profileId, staged.GameSavePath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Security.SecurityException)
        {
            return new(true,
                $"Switched to {target.Name} and staged its save. Save capture cleanup needs recovery; Gizmo will retry it next time it opens. {error.Message}",
                current.SelectedSaveId is { } capturedId ? current.Saves.FirstOrDefault(save => save.Id == capturedId)?.Name : null);
        }

        if (_catalog.PendingCaptureProfileId.Length != 0)
            return new(true,
                $"Switched to {target.Name} and staged its save. Save capture cleanup is pending and will be retried when Gizmo opens.",
                current.SelectedSaveId is { } pendingId ? current.Saves.FirstOrDefault(save => save.Id == pendingId)?.Name : null);

        string? currentName = current.SelectedSaveId is { } currentSaveId
            ? current.Saves.FirstOrDefault(save => save.Id == currentSaveId)?.Name
            : null;
        string suffix = currentName is null
            ? "The previous profile had no readable install save to capture."
            : $"The previous profile's current save was captured as “{currentName}”.";
        return new(true, $"Switched to {target.Name}. {staged.Message} {suffix}", currentName);
    }

    private static string? GameSavePathForProfile(GizmoProfile profile, string? sharedLauncherPath = null)
    {
        string? launcherPath = string.IsNullOrWhiteSpace(profile.LauncherPath) ? sharedLauncherPath : profile.LauncherPath;
        if (string.IsNullOrWhiteSpace(launcherPath)) return null;
        string? directory = Path.GetDirectoryName(launcherPath);
        return string.IsNullOrWhiteSpace(directory) ? null : Path.Combine(directory, "Save", "save.dat");
    }

    public void RenameProfile(string profileId, string name)
    {
        EnsureLoaded();
        FindRequired(profileId).Name = ValidateName(name);
        SaveCatalog();
    }

    /// <summary>
    /// Removes a profile without ever touching the game's installed save path.
    /// When saved data is kept, the complete profile directory is moved to an
    /// archive with a small manifest so the snapshots remain recoverable.
    /// </summary>
    public string? DeleteProfile(string profileId, bool deleteSavedData)
    {
        EnsureLoaded();
        GizmoProfile profile = FindRequired(profileId);
        if (_catalog.Profiles.Count <= 1)
            throw new InvalidOperationException("Keep at least one profile.");
        if (string.Equals(_catalog.PendingCaptureProfileId, profileId, StringComparison.Ordinal))
            throw new InvalidOperationException("This profile has a save capture in progress. Close Pitfall and let Gizmo finish saving it first.");
        if (!Guid.TryParseExact(profile.Id, "N", out _))
            throw new InvalidDataException("The profile storage identity is invalid; its files were left untouched.");

        string profileDirectory = Path.GetFullPath(ProfileDirectory(profile));
        string rootPrefix = _root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!profileDirectory.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(profileDirectory, _root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The profile storage path is outside Gizmo's profile folder.");

        bool directoryExists = Directory.Exists(profileDirectory);
        if (directoryExists && (File.GetAttributes(profileDirectory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("The profile storage folder is a link; it was left untouched.");
        if (directoryExists) EnsureNoReparsePoints(profileDirectory);
        if (File.Exists(profileDirectory))
            throw new IOException("The profile storage path is a file; it was left untouched.");

        string stagedDirectory = Path.Combine(_root, ".profile-delete-" + profile.Id + "-" + Guid.NewGuid().ToString("N"));
        string? archivedDirectory = null;
        if (directoryExists)
        {
            string manifest = JsonSerializer.Serialize(new
            {
                profile.Id,
                profile.Name,
                profile.LauncherPath,
                profile.SelectedSaveId,
                profile.Saves,
                profile.Settings,
                ArchivedUtc = DateTimeOffset.UtcNow
            }, JsonOptions);
            string manifestPath = Path.Combine(profileDirectory, "profile-archive.json");
            if (File.Exists(manifestPath))
                manifestPath = Path.Combine(profileDirectory, "profile-archive-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(manifestPath, manifest);

            if (deleteSavedData)
            {
                stagedDirectory = Path.Combine(_root, ".profile-delete-" + Guid.NewGuid().ToString("N"));
                Directory.Move(profileDirectory, stagedDirectory);
            }
            else
            {
                string archiveRoot = Path.Combine(_root, "ArchivedProfiles");
                Directory.CreateDirectory(archiveRoot);
                archivedDirectory = Path.Combine(archiveRoot,
                    MakeSafeArchiveName(profile.Name) + "-" + profile.Id);
                if (Directory.Exists(archivedDirectory) || File.Exists(archivedDirectory))
                    archivedDirectory += "-" + Guid.NewGuid().ToString("N");
                Directory.Move(profileDirectory, archivedDirectory);
            }
        }

        List<GizmoProfile> previousProfiles = _catalog.Profiles.ToList();
        string previousActiveProfileId = _catalog.ActiveProfileId;
        _catalog.Profiles.Remove(profile);
        if (string.Equals(_catalog.ActiveProfileId, profileId, StringComparison.Ordinal))
            _catalog.ActiveProfileId = _catalog.Profiles[0].Id;

        try
        {
            SaveCatalog();
        }
        catch
        {
            _catalog.Profiles = previousProfiles;
            _catalog.ActiveProfileId = previousActiveProfileId;
            if (directoryExists)
            {
                string movedDirectory = archivedDirectory ?? stagedDirectory;
                if (Directory.Exists(movedDirectory) && !Directory.Exists(profileDirectory))
                    Directory.Move(movedDirectory, profileDirectory);
            }
            throw;
        }

        if (deleteSavedData && Directory.Exists(stagedDirectory))
        {
            try { Directory.Delete(stagedDirectory, recursive: true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                string recoveryDirectory = Path.Combine(_root, "ArchivedProfiles",
                    "Deletion recovery " + profile.Id + "-" + Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(recoveryDirectory)!);
                    Directory.Move(stagedDirectory, recoveryDirectory);
                    archivedDirectory = recoveryDirectory;
                }
                catch (Exception recoveryError) when (recoveryError is IOException or UnauthorizedAccessException)
                {
                    // The catalog deletion has committed. Keep the remaining data in
                    // the clearly named staging directory rather than retry deletion.
                    archivedDirectory = stagedDirectory;
                }
            }
        }
        return archivedDirectory;
    }

    public void SetLauncherPath(string profileId, string path)
    {
        EnsureLoaded();
        FindRequired(profileId).LauncherPath = NormalizeOptionalPath(path);
        SaveCatalog();
    }

    public GizmoSaveSnapshot ImportSave(string profileId, string sourcePath, string? name = null)
    {
        EnsureLoaded();
        return AddSnapshot(FindRequired(profileId), name ?? Path.GetFileNameWithoutExtension(sourcePath), sourcePath);
    }

    public GizmoSaveSnapshot? CaptureCurrentGameSave(string profileId, string gameSavePath)
    {
        EnsureLoaded();
        var profile = FindRequired(profileId);
        if (!CanCaptureIdleInstallSave(profile) || !File.Exists(gameSavePath)) return null;
        return CaptureInstalledSnapshot(profile, gameSavePath);
    }

    private static bool CanCaptureIdleInstallSave(GizmoProfile profile) =>
        !profile.InstallSaveDetached && (profile.AllowUnprofiledGameSaveFallback || profile.SelectedSaveId is not null);

    private GizmoSaveSnapshot CaptureInstalledSnapshot(GizmoProfile profile, string gameSavePath)
    {
        string hash = ComputeHash(gameSavePath);
        var selected = profile.Saves.FirstOrDefault(save => save.Id == profile.SelectedSaveId);
        if (selected is not null && string.Equals(selected.Sha256, hash, StringComparison.OrdinalIgnoreCase))
            return selected;

        var duplicate = profile.Saves.FirstOrDefault(save => string.Equals(save.Sha256, hash, StringComparison.OrdinalIgnoreCase));
        if (duplicate is not null)
        {
            profile.SelectedSaveId = duplicate.Id;
            SaveCatalog();
            return duplicate;
        }

        string name = $"Auto-save {DateTimeOffset.Now:yyyy-MM-dd HH-mm-ss}";
        return AddSnapshot(profile, name, gameSavePath);
    }

    public void SelectSave(string profileId, string? saveId)
    {
        EnsureLoaded();
        var profile = FindRequired(profileId);
        if (saveId is not null && !profile.Saves.Any(save => save.Id == saveId))
            throw new InvalidOperationException("That saved game is not in this profile.");
        profile.SelectedSaveId = saveId;
        SaveCatalog();
    }

    public string? GetSavePath(string profileId, string saveId)
    {
        EnsureLoaded();
        var profile = FindRequired(profileId);
        var save = profile.Saves.FirstOrDefault(item => item.Id == saveId);
        return save is null ? null : SnapshotPath(profile, save);
    }

    public void ExportSave(string profileId, string saveId, string destinationPath)
    {
        EnsureLoaded();
        string? source = GetSavePath(profileId, saveId);
        if (source is null || !File.Exists(source)) throw new FileNotFoundException("The saved copy could not be found.");
        var save = FindRequired(profileId).Saves.Single(item => item.Id == saveId);
        VerifySnapshot(source, save);
        CopyAtomically(source, destinationPath);
    }

    /// <summary>Read-only validation for the launch target and selected profile save.</summary>
    public ProfileSavePreparation ValidateLaunchPreparation(string profileId, string? sharedLauncherPath = null)
    {
        EnsureLoaded();
        var profile = FindRequired(profileId);
        string? launcherPath = string.IsNullOrWhiteSpace(profile.LauncherPath) ? sharedLauncherPath : profile.LauncherPath;
        if (string.IsNullOrWhiteSpace(launcherPath) || !File.Exists(launcherPath))
            return ProfileSavePreparation.Failed("Choose a valid Pitfall executable for this profile first.");
        if (!string.Equals(Path.GetFileName(launcherPath), "PITFALL The Lost Expedition.exe", StringComparison.OrdinalIgnoreCase))
            return ProfileSavePreparation.Failed("Choose PITFALL The Lost Expedition.exe for this profile.");
        if (!Directory.Exists(Path.GetDirectoryName(launcherPath)))
            return ProfileSavePreparation.Failed("The selected game folder no longer exists.");

        string gameSavePath = Path.Combine(Path.GetDirectoryName(launcherPath)!, "Save", "save.dat");
        var selected = profile.Saves.FirstOrDefault(save => save.Id == profile.SelectedSaveId);
        if (selected is null)
        {
            if (profile.AllowUnprofiledGameSaveFallback)
                return new(true, "This default or legacy profile will use its install save.", gameSavePath, null, null, ProfileId: profile.Id);

            // A profile with no selected save is a fresh start. If the shared install
            // already has a save, validate it now; PrepareLaunch will protect it before
            // removing it for the fresh session.
            FileAttributes installSaveAttributes;
            try { installSaveAttributes = File.GetAttributes(gameSavePath); }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                return new(true, "This profile will start without an existing save.", gameSavePath, null, null, ProfileId: profile.Id);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return ProfileSavePreparation.Failed($"The install save could not be checked. {error.Message}", gameSavePath: gameSavePath);
            }
            if ((installSaveAttributes & FileAttributes.Directory) != 0)
                return ProfileSavePreparation.Failed("The install save path is a directory; it was left untouched.", gameSavePath: gameSavePath);
            try
            {
                if (!File.Exists(gameSavePath))
                    return new(true, "This profile will start without an existing save.", gameSavePath, null, null, ProfileId: profile.Id);
                PcSaveContainerRead existing = PcSaveContainerReader.Read(gameSavePath);
                if (!existing.IsValid)
                    return ProfileSavePreparation.Failed($"The existing game save is invalid; it was left untouched. {existing.Message}", gameSavePath: gameSavePath);
                return new(true, "This profile will start fresh; the install save will be protected and restored after exit.",
                    gameSavePath, null, null, OriginalSaveExisted: true, OriginalSaveSha256: existing.Sha256, ProfileId: profile.Id);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return ProfileSavePreparation.Failed($"The install save could not be validated. {error.Message}", gameSavePath: gameSavePath);
            }
        }

        string snapshotPath = SnapshotPath(profile, selected);
        if (!File.Exists(snapshotPath)) return ProfileSavePreparation.Failed("The selected profile save file is missing.", gameSavePath: gameSavePath);
        try { VerifySnapshot(snapshotPath, selected); }
        catch (IOException error) { return ProfileSavePreparation.Failed(error.Message, gameSavePath: gameSavePath); }

        if (File.Exists(gameSavePath))
        {
            PcSaveContainerRead existing = PcSaveContainerReader.Read(gameSavePath);
            if (!existing.IsValid)
                return ProfileSavePreparation.Failed($"The existing game save is invalid; it was left untouched. {existing.Message}", gameSavePath: gameSavePath);
        }

        return new(true, "The selected profile save is ready to stage.", gameSavePath, null, selected.Id,
            StagedSaveSha256: selected.Sha256, ProfileId: profile.Id);
    }

    /// <summary>
    /// Back up the current game save, then atomically place the selected profile save
    /// at the location Pitfall reads when it starts. Returns success with no backup
    /// when the profile has no selected snapshot, preserving the install's current save.
    /// </summary>
    public ProfileSavePreparation PrepareLaunch(string profileId, string? sharedLauncherPath = null)
    {
        EnsureLoaded();
        if (PendingCapture is not null)
            return ProfileSavePreparation.Failed("A previous save capture is pending. Finish recovery before preparing another launch.");
        var profile = FindRequired(profileId);
        ProfileSavePreparation validation = ValidateLaunchPreparation(profileId, sharedLauncherPath);
        if (!validation.Success) return validation;
        string gameSavePath = validation.GameSavePath!;
        var selected = profile.Saves.FirstOrDefault(save => save.Id == profile.SelectedSaveId);
        if (selected is null)
        {
            if (profile.AllowUnprofiledGameSaveFallback)
            {
                _catalog.PendingCaptureProfileId = profile.Id;
                _catalog.PendingCaptureGameSavePath = Path.GetFullPath(gameSavePath);
                _catalog.PendingCaptureOriginalSaveBackupPath = "";
                _catalog.PendingCaptureOriginalSaveSha256 = "";
                _catalog.PendingCaptureUncommittedStageSha256 = "";
                SaveCatalog();
                return new(true, validation.Message, gameSavePath, null, null, ProfileId: profile.Id);
            }
            return PrepareFreshStart(profile.Id, gameSavePath);
        }

        string snapshotPath = SnapshotPath(profile, selected);
        if (!File.Exists(snapshotPath)) return ProfileSavePreparation.Failed("The selected profile save file is missing.");
        try { VerifySnapshot(snapshotPath, selected); }
        catch (IOException error) { return ProfileSavePreparation.Failed(error.Message); }

        string? backupPath = null;
        string? temporaryPath = null;
        bool originalSaveExisted = false;
        string? originalSaveHash = null;
        ProfileSavePreparation? installedStage = null;
        try
        {
            string directory = Path.GetDirectoryName(gameSavePath)!;
            Directory.CreateDirectory(directory);
            if (File.Exists(gameSavePath))
            {
                PcSaveContainerRead existing = PcSaveContainerReader.Read(gameSavePath);
                if (!existing.IsValid)
                    return ProfileSavePreparation.Failed($"The existing game save is invalid; it was left untouched. {existing.Message}", gameSavePath: gameSavePath);
                originalSaveExisted = true;
                originalSaveHash = existing.Sha256;
                backupPath = Path.Combine(_root, "backups", profile.Id,
                    $"{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.dat");
                Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
                CopyAndVerify(gameSavePath, backupPath, originalSaveHash);
            }

            temporaryPath = gameSavePath + ".gizmo-temp-" + Guid.NewGuid().ToString("N");
            CopyAndVerify(snapshotPath, temporaryPath, selected.Sha256);
            _catalog.PendingCaptureProfileId = profile.Id;
            _catalog.PendingCaptureGameSavePath = Path.GetFullPath(gameSavePath);
            _catalog.PendingCaptureOriginalSaveBackupPath = "";
            _catalog.PendingCaptureOriginalSaveSha256 = "";
            _catalog.PendingCaptureUncommittedStageSha256 = selected.Sha256;
            SaveCatalog();
            if (File.Exists(gameSavePath) != originalSaveExisted || (originalSaveExisted &&
                !string.Equals(ComputeHash(gameSavePath), originalSaveHash, StringComparison.OrdinalIgnoreCase)))
                throw new IOException("The install save changed before staging and was left untouched.");
            File.Move(temporaryPath, gameSavePath, overwrite: true);
            temporaryPath = null;
            installedStage = new(true, "The selected profile save is ready for Pitfall.", gameSavePath, backupPath, selected.Id,
                originalSaveExisted, originalSaveHash, selected.Sha256, profile.Id);
            _catalog.PendingCaptureUncommittedStageSha256 = "";
            SaveCatalog();
            return installedStage;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            if (installedStage is not null)
            {
                _catalog.PendingCaptureUncommittedStageSha256 = selected.Sha256;
                ProfileSavePreparation rollback = RollbackPreparedLaunch(installedStage);
                return ProfileSavePreparation.Failed($"Could not record the completed save stage. {error.Message} {rollback.Message}",
                    backupPath, gameSavePath);
            }
            ClearPendingCapture(profile.Id, gameSavePath);
            return ProfileSavePreparation.Failed($"Could not prepare the selected profile save: {error.Message}", backupPath, gameSavePath);
        }
        finally
        {
            if (temporaryPath is not null && File.Exists(temporaryPath))
            {
                try { File.Delete(temporaryPath); } catch (IOException) { }
            }
        }
    }

    /// <summary>
    /// Restore the pre-launch save only if the game-folder file still exactly matches the
    /// profile save that this preparation staged. This refuses to discard game writes.
    /// </summary>
    public ProfileSavePreparation RollbackPreparedLaunch(ProfileSavePreparation preparation)
    {
        EnsureLoaded();
        if (!preparation.Success || preparation.GameSavePath is null || string.IsNullOrEmpty(preparation.ProfileId))
            return ProfileSavePreparation.Failed("There is no prepared profile launch to roll back.", preparation.BackupPath, preparation.GameSavePath);

        string gameSavePath = Path.GetFullPath(preparation.GameSavePath);
        if (preparation.SnapshotId is null)
        {
            if (preparation.OriginalSaveExisted && preparation.BackupPath is not null && preparation.OriginalSaveSha256 is not null)
            {
                if (File.Exists(gameSavePath))
                    return ProfileSavePreparation.Failed("A save appeared during the failed fresh launch; it was left untouched and the original remains backed up.",
                        preparation.BackupPath, gameSavePath);
                try
                {
                    RestoreFreshStartSave(gameSavePath, preparation.BackupPath, preparation.OriginalSaveSha256, expectedCurrentHash: null);
                    ClearPendingCapture(preparation.ProfileId, gameSavePath);
                    return new(true, "The previous install save was restored after the failed launch.", gameSavePath,
                        preparation.BackupPath, null, true, preparation.OriginalSaveSha256, ProfileId: preparation.ProfileId);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                {
                    return ProfileSavePreparation.Failed($"The previous install save remains backed up but could not be restored: {error.Message}",
                        preparation.BackupPath, gameSavePath);
                }
            }
            ClearPendingCapture(preparation.ProfileId, gameSavePath);
            return new(true, "No profile save was staged; the install save was left unchanged.", gameSavePath, null, null, ProfileId: preparation.ProfileId);
        }
        if (preparation.StagedSaveSha256 is null)
            return ProfileSavePreparation.Failed("There is no staged profile save to roll back.", preparation.BackupPath, gameSavePath);
        if (!File.Exists(gameSavePath) || !string.Equals(ComputeHash(gameSavePath), preparation.StagedSaveSha256,
                StringComparison.OrdinalIgnoreCase))
            return ProfileSavePreparation.Failed("The staged save has changed since launch preparation; it was left untouched.",
                preparation.BackupPath, gameSavePath);

        string? temporaryPath = null;
        try
        {
            if (preparation.OriginalSaveExisted)
            {
                if (preparation.BackupPath is null || preparation.OriginalSaveSha256 is null || !File.Exists(preparation.BackupPath))
                    return ProfileSavePreparation.Failed("The pre-launch backup is missing; the staged save was left untouched.",
                        preparation.BackupPath, gameSavePath);
                if (!string.Equals(ComputeHash(preparation.BackupPath), preparation.OriginalSaveSha256, StringComparison.OrdinalIgnoreCase))
                    return ProfileSavePreparation.Failed("The pre-launch backup failed its hash check; the staged save was left untouched.",
                        preparation.BackupPath, gameSavePath);

                temporaryPath = gameSavePath + ".gizmo-restore-" + Guid.NewGuid().ToString("N");
                CopyAndVerify(preparation.BackupPath, temporaryPath, preparation.OriginalSaveSha256);
                File.Move(temporaryPath, gameSavePath, overwrite: true);
                temporaryPath = null;
            }
            else
            {
                File.Delete(gameSavePath);
            }

            ClearPendingCapture(preparation.ProfileId ?? "", gameSavePath);
            return new(true, "The previous game save was restored.", gameSavePath, preparation.BackupPath,
                preparation.SnapshotId, preparation.OriginalSaveExisted, preparation.OriginalSaveSha256, preparation.StagedSaveSha256);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return ProfileSavePreparation.Failed($"Could not roll back the staged save: {error.Message}", preparation.BackupPath, gameSavePath);
        }
        finally
        {
            if (temporaryPath is not null && File.Exists(temporaryPath))
            {
                try { File.Delete(temporaryPath); } catch (IOException) { }
            }
        }
    }

    public string? CaptureAfterExit(string profileId, string? gameSavePath)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(gameSavePath)) return null;
        string source = Path.GetFullPath(gameSavePath);
        if (_catalog.PendingCaptureProfileId != profileId ||
            !string.Equals(_catalog.PendingCaptureGameSavePath, source, StringComparison.OrdinalIgnoreCase))
            return null;

        bool hasFreshStartBackup = !string.IsNullOrWhiteSpace(_catalog.PendingCaptureOriginalSaveBackupPath);
        string backupPath = _catalog.PendingCaptureOriginalSaveBackupPath;
        string originalHash = _catalog.PendingCaptureOriginalSaveSha256;
        // Missing after confirmed exit is normal for a session that never saved.
        // Other access/decoding failures propagate and keep recovery pending.
        bool sourceExists;
        try
        {
            FileAttributes attributes = File.GetAttributes(source);
            if ((attributes & FileAttributes.Directory) != 0)
                throw new IOException("The profile's game save path points to a directory.");
            sourceExists = true;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            sourceExists = false;
        }
        string uncommittedStage = _catalog.PendingCaptureUncommittedStageSha256;
        if (!sourceExists)
        {
            if (hasFreshStartBackup)
            {
                RestoreFreshStartSave(source, backupPath, originalHash, expectedCurrentHash: null);
                FindRequired(profileId).InstallSaveDetached = true;
            }
            else if (uncommittedStage.Length != 0)
                FindRequired(profileId).InstallSaveDetached = true;
            ClearPendingCapture(profileId, source);
            return null;
        }

        if (uncommittedStage.Length != 0 &&
            !string.Equals(ComputeHash(source), uncommittedStage, StringComparison.OrdinalIgnoreCase))
        {
            FindRequired(profileId).InstallSaveDetached = true;
            ClearPendingCapture(profileId, source);
            return null;
        }

        if (hasFreshStartBackup && string.Equals(ComputeHash(source), originalHash, StringComparison.OrdinalIgnoreCase))
        {
            // The app may have stopped after recording the journal but before removing
            // the old install save. It must never be imported as this profile's save.
            FindRequired(profileId).InstallSaveDetached = true;
            ClearPendingCapture(profileId, source);
            return null;
        }

        GizmoProfile profile = FindRequired(profileId);
        var snapshot = CaptureInstalledSnapshot(profile, source);
        if (hasFreshStartBackup)
            RestoreFreshStartSave(source, backupPath, originalHash, expectedCurrentHash: snapshot.Sha256);
        profile.InstallSaveDetached = hasFreshStartBackup;
        ClearPendingCapture(profileId, source);
        return snapshot.Name;
    }

    private ProfileSavePreparation PrepareFreshStart(string profileId, string gameSavePath)
    {
        string? backupPath = null;
        string? originalHash = null;
        bool originalSaveExisted = false;
        bool originalSaveRemoved = false;
        try
        {
            if (File.Exists(gameSavePath))
            {
                PcSaveContainerRead existing = PcSaveContainerReader.Read(gameSavePath);
                if (!existing.IsValid)
                    return ProfileSavePreparation.Failed($"The existing game save is invalid; it was left untouched. {existing.Message}", gameSavePath: gameSavePath);
                originalSaveExisted = true;
                originalHash = existing.Sha256;
                backupPath = Path.Combine(_root, "backups", profileId,
                    $"fresh-start-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.dat");
                CopyAndVerify(gameSavePath, backupPath, originalHash);
            }

            _catalog.PendingCaptureProfileId = profileId;
            _catalog.PendingCaptureGameSavePath = Path.GetFullPath(gameSavePath);
            _catalog.PendingCaptureOriginalSaveBackupPath = backupPath ?? "";
            _catalog.PendingCaptureOriginalSaveSha256 = originalHash ?? "";
            _catalog.PendingCaptureUncommittedStageSha256 = "";
            SaveCatalog();

            if (originalSaveExisted)
            {
                if (!File.Exists(gameSavePath) || !string.Equals(ComputeHash(gameSavePath), originalHash, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("The install save changed during launch preparation; it was not removed.");
                File.Delete(gameSavePath);
                originalSaveRemoved = true;
                if (File.Exists(gameSavePath)) throw new IOException("The install save could not be removed for the fresh session.");
            }

            return new(true, originalSaveExisted
                    ? "This profile will start fresh. The previous install save is backed up and will be restored after exit."
                    : "This profile will start fresh without an existing save.",
                gameSavePath, backupPath, null, originalSaveExisted, originalHash, ProfileId: profileId);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            if (!originalSaveRemoved)
            {
                try { ClearPendingCapture(profileId, gameSavePath); }
                catch (Exception clearError) when (clearError is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            }
            return ProfileSavePreparation.Failed(originalSaveRemoved
                    ? $"Could not finish fresh-start preparation. The original save is backed up and recovery remains pending. {error.Message}"
                    : $"Could not safely prepare a fresh profile: {error.Message}",
                backupPath, gameSavePath);
        }
    }

    private void RestoreFreshStartSave(string gameSavePath, string backupPath, string originalHash, string? expectedCurrentHash)
    {
        string fullRoot = Path.GetFullPath(_root);
        string fullBackup = Path.GetFullPath(backupPath);
        string relative = Path.GetRelativePath(Path.Combine(fullRoot, "backups"), fullBackup);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(relative))
            throw new IOException("The fresh-start save backup path is outside the profile backup folder.");
        if (!File.Exists(fullBackup) || !string.Equals(ComputeHash(fullBackup), originalHash, StringComparison.OrdinalIgnoreCase))
            throw new IOException("The original install save backup is missing or failed its SHA-256 check.");
        bool targetExists;
        try
        {
            FileAttributes attributes = File.GetAttributes(gameSavePath);
            if ((attributes & FileAttributes.Directory) != 0)
                throw new IOException("The fresh profile save path is a directory; it was left untouched.");
            targetExists = true;
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            targetExists = false;
        }
        if (targetExists)
        {
            if (expectedCurrentHash is null || !string.Equals(ComputeHash(gameSavePath), expectedCurrentHash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("The fresh profile save changed after capture; it was preserved and the original remains backed up.");
        }

        string? temporaryPath = null;
        try
        {
            temporaryPath = gameSavePath + ".gizmo-restore-" + Guid.NewGuid().ToString("N");
            CopyAndVerify(fullBackup, temporaryPath, originalHash);
            File.Move(temporaryPath, gameSavePath, overwrite: true);
            temporaryPath = null;
        }
        finally
        {
            if (temporaryPath is not null && File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private GizmoSaveSnapshot AddSnapshot(GizmoProfile profile, string name, string sourcePath)
    {
        if (!File.Exists(sourcePath)) throw new FileNotFoundException("Choose an existing save.dat file.", sourcePath);
        PcSaveContainerRead decoded = PcSaveContainerReader.Read(sourcePath);
        if (!decoded.IsValid)
            throw new InvalidDataException("This is not a supported PC save.dat file. " + decoded.Message);
        string id = Guid.NewGuid().ToString("N");
        string destination = Path.Combine(ProfileDirectory(profile), "saves", id + ".dat");
        CopyAndVerify(sourcePath, destination);
        var snapshot = new GizmoSaveSnapshot(id, ValidateName(name), Path.GetFileName(destination),
            new FileInfo(destination).Length, ComputeHash(destination), DateTimeOffset.UtcNow);
        profile.Saves.Add(snapshot);
        profile.SelectedSaveId = snapshot.Id;
        SaveCatalog();
        return snapshot;
    }

    private void EnsureLoaded()
    {
        if (_loaded) return;
        Directory.CreateDirectory(_root);
        if (File.Exists(_catalogPath))
        {
            _catalog = JsonSerializer.Deserialize<ProfileCatalog>(File.ReadAllText(_catalogPath))
                ?? throw new InvalidDataException("The Gizmo profiles file is empty or invalid.");
            if (_catalog.SchemaVersion != CurrentSchemaVersion)
                throw new InvalidDataException($"Unsupported profile data version {_catalog.SchemaVersion}.");
            _catalog.Profiles ??= [];
            foreach (var profile in _catalog.Profiles)
            {
                profile.Settings ??= new(StringComparer.Ordinal);
                profile.Saves ??= [];
            }
        }
        _loaded = true;
    }

    private void SaveCatalog()
    {
        _catalog.SchemaVersion = CurrentSchemaVersion;
        string temporaryPath = _catalogPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(_catalog, JsonOptions));
            File.Move(temporaryPath, _catalogPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private void ClearPendingCapture(string profileId, string gameSavePath)
    {
        if (_catalog.PendingCaptureProfileId != profileId ||
            !string.Equals(_catalog.PendingCaptureGameSavePath, Path.GetFullPath(gameSavePath), StringComparison.OrdinalIgnoreCase))
            return;
        _catalog.PendingCaptureProfileId = "";
        _catalog.PendingCaptureGameSavePath = "";
        _catalog.PendingCaptureOriginalSaveBackupPath = "";
        _catalog.PendingCaptureOriginalSaveSha256 = "";
        _catalog.PendingCaptureUncommittedStageSha256 = "";
        SaveCatalog();
    }

    private GizmoProfile? Find(string? id) => _catalog.Profiles.FirstOrDefault(profile => profile.Id == id);
    private GizmoProfile FindRequired(string id) => Find(id) ?? throw new InvalidOperationException("The selected profile no longer exists.");
    private string ProfileDirectory(GizmoProfile profile) => Path.Combine(_root, profile.Id);
    private string SnapshotPath(GizmoProfile profile, GizmoSaveSnapshot save) => Path.Combine(ProfileDirectory(profile), "saves", save.FileName);
    private static GizmoProfileSummary Summarize(GizmoProfile profile) =>
        new(profile.Id, profile.Name, profile.LauncherPath, profile.SelectedSaveId, profile.Saves.Count);

    private static string ValidateName(string value)
    {
        string name = value.Trim();
        if (name.Length is < 1 or > 64) throw new ArgumentException("Use a name between 1 and 64 characters.", nameof(value));
        return name;
    }

    private static string MakeSafeArchiveName(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string safe = new(value.Select(character => invalid.Contains(character) ? '-' : character).ToArray());
        safe = safe.Trim().Trim('.');
        return string.IsNullOrWhiteSpace(safe) ? "Profile" : safe;
    }

    private static void EnsureNoReparsePoints(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out string? directory))
        {
            foreach (string entry in Directory.EnumerateFileSystemEntries(directory))
            {
                FileAttributes attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Profile storage contains a linked file or folder; it was left untouched.");
                if ((attributes & FileAttributes.Directory) != 0) pending.Push(entry);
            }
        }
    }

    private static string NormalizeOptionalPath(string? path) => string.IsNullOrWhiteSpace(path) ? "" : Path.GetFullPath(path.Trim());

    private static void VerifySnapshot(string path, GizmoSaveSnapshot save)
    {
        var info = new FileInfo(path);
        if (info.Length != save.Length || !string.Equals(ComputeHash(path), save.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new IOException("The selected profile save changed unexpectedly. Import it again to preserve the original copy.");
    }

    private static string ComputeHash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void CopyAndVerify(string sourcePath, string destinationPath, string? expectedHash = null)
    {
        string? directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        string temporaryPath = destinationPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            string sourceHash = expectedHash ?? ComputeHash(sourcePath);
            File.Copy(sourcePath, temporaryPath, overwrite: false);
            string hash = ComputeHash(temporaryPath);
            if (!string.Equals(hash, sourceHash, StringComparison.OrdinalIgnoreCase))
                throw new IOException("The save copy did not match its source SHA-256 hash.");
            File.Move(temporaryPath, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private static void CopyAtomically(string sourcePath, string destinationPath)
    {
        string fullDestination = Path.GetFullPath(destinationPath);
        string temporaryPath = fullDestination + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            CopyAndVerify(sourcePath, temporaryPath);
            File.Move(temporaryPath, fullDestination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    private sealed class ProfileCatalog
    {
        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string ActiveProfileId { get; set; } = "";
        public string PendingCaptureProfileId { get; set; } = "";
        public string PendingCaptureGameSavePath { get; set; } = "";
        public string PendingCaptureOriginalSaveBackupPath { get; set; } = "";
        public string PendingCaptureOriginalSaveSha256 { get; set; } = "";
        public string PendingCaptureUncommittedStageSha256 { get; set; } = "";
        public List<GizmoProfile> Profiles { get; set; } = [];
    }

    private sealed class GizmoProfile
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string LauncherPath { get; set; } = "";
        public string? SelectedSaveId { get; set; }
        // Old schema-1 profiles omitted this property; retain the previous installed-save fallback for them.
        public bool AllowUnprofiledGameSaveFallback { get; set; } = true;
        // A new profile, or one whose fresh launch restored the former install save,
        // cannot claim the idle install file before its own save is staged.
        public bool InstallSaveDetached { get; set; }
        public List<GizmoSaveSnapshot> Saves { get; set; } = [];
        public Dictionary<string, string> Settings { get; set; } = new(StringComparer.Ordinal);
    }
}

public sealed record GizmoProfileSummary(string Id, string Name, string LauncherPath, string? SelectedSaveId, int SaveCount);
public sealed record GizmoSaveSnapshot(string Id, string Name, string FileName, long Length, string Sha256, DateTimeOffset CreatedUtc);
public sealed record PendingProfileSaveCapture(string ProfileId, string GameSavePath);
public sealed record ProfileSavePreparation(bool Success, string Message, string? GameSavePath, string? BackupPath, string? SnapshotId,
    bool OriginalSaveExisted = false, string? OriginalSaveSha256 = null, string? StagedSaveSha256 = null, string? ProfileId = null)
{
    public static ProfileSavePreparation Failed(string message, string? backupPath = null, string? gameSavePath = null) =>
        new(false, message, gameSavePath, backupPath, null);
}

public sealed record ProfileSaveSwitchResult(bool Success, string Message, string? PreservedSaveName)
{
    public static ProfileSaveSwitchResult Failed(string message) => new(false, message, null);
}
