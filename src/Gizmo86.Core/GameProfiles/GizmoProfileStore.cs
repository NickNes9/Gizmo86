using System.Security.Cryptography;
using System.Text.Json;

namespace Gizmo86.Core.GameProfiles;

/// <summary>
/// Stores Gizmo profiles and opaque copies of the game's save container.
/// Save payload bytes are deliberately not interpreted by this class.
/// </summary>
public sealed class GizmoProfileStore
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
            LauncherPath = NormalizeOptionalPath(launcherPath)
        };
        _catalog.Profiles.Add(profile);
        if (File.Exists(seedSavePath) && PcSaveContainerReader.Read(seedSavePath!).IsValid)
            AddSnapshot(profile, "Copied starting save", seedSavePath!);
        SaveCatalog();
        return Summarize(profile);
    }

    public void SetActiveProfile(string profileId)
    {
        EnsureLoaded();
        _ = FindRequired(profileId);
        _catalog.ActiveProfileId = profileId;
        SaveCatalog();
    }

    public void RenameProfile(string profileId, string name)
    {
        EnsureLoaded();
        FindRequired(profileId).Name = ValidateName(name);
        SaveCatalog();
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
        if (!File.Exists(gameSavePath)) return null;
        var profile = FindRequired(profileId);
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

    /// <summary>
    /// Back up the current game save, then atomically place the selected profile save
    /// at the location Pitfall reads when it starts. Returns success with no backup
    /// when the profile has no selected snapshot, preserving the install's current save.
    /// </summary>
    public ProfileSavePreparation PrepareLaunch(string profileId)
    {
        EnsureLoaded();
        var profile = FindRequired(profileId);
        if (string.IsNullOrWhiteSpace(profile.LauncherPath) || !File.Exists(profile.LauncherPath))
            return ProfileSavePreparation.Failed("Choose a valid Pitfall executable for this profile first.");

        string gameSavePath = Path.Combine(Path.GetDirectoryName(profile.LauncherPath)!, "Save", "save.dat");
        var selected = profile.Saves.FirstOrDefault(save => save.Id == profile.SelectedSaveId);
        if (selected is null)
        {
            _catalog.PendingCaptureProfileId = profile.Id;
            _catalog.PendingCaptureGameSavePath = Path.GetFullPath(gameSavePath);
            SaveCatalog();
            return new(true, "No profile save selected; the game's current save will be used.", gameSavePath, null, null);
        }

        string snapshotPath = SnapshotPath(profile, selected);
        if (!File.Exists(snapshotPath)) return ProfileSavePreparation.Failed("The selected profile save file is missing.");
        try { VerifySnapshot(snapshotPath, selected); }
        catch (IOException error) { return ProfileSavePreparation.Failed(error.Message); }

        string? backupPath = null;
        string? temporaryPath = null;
        try
        {
            string directory = Path.GetDirectoryName(gameSavePath)!;
            Directory.CreateDirectory(directory);
            if (File.Exists(gameSavePath))
            {
                backupPath = Path.Combine(_root, "backups", profile.Id,
                    $"{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.dat");
                Directory.CreateDirectory(Path.GetDirectoryName(backupPath)!);
                CopyAndVerify(gameSavePath, backupPath);
            }

            temporaryPath = gameSavePath + ".gizmo-temp-" + Guid.NewGuid().ToString("N");
            CopyAndVerify(snapshotPath, temporaryPath, selected.Sha256);
            _catalog.PendingCaptureProfileId = profile.Id;
            _catalog.PendingCaptureGameSavePath = Path.GetFullPath(gameSavePath);
            SaveCatalog();
            File.Move(temporaryPath, gameSavePath, overwrite: true);
            temporaryPath = null;
            return new(true, "The selected profile save is ready for Pitfall.", gameSavePath, backupPath, selected.Id);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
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

    public string? CaptureAfterExit(string profileId, string? gameSavePath)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(gameSavePath) || !File.Exists(gameSavePath)) return null;
        var snapshot = CaptureCurrentGameSave(profileId, gameSavePath);
        if (_catalog.PendingCaptureProfileId == profileId &&
            string.Equals(_catalog.PendingCaptureGameSavePath, Path.GetFullPath(gameSavePath), StringComparison.OrdinalIgnoreCase))
        {
            _catalog.PendingCaptureProfileId = "";
            _catalog.PendingCaptureGameSavePath = "";
            SaveCatalog();
        }
        return snapshot is null ? null : snapshot.Name;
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
        public List<GizmoProfile> Profiles { get; set; } = [];
    }

    private sealed class GizmoProfile
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string LauncherPath { get; set; } = "";
        public string? SelectedSaveId { get; set; }
        public List<GizmoSaveSnapshot> Saves { get; set; } = [];
        public Dictionary<string, string> Settings { get; set; } = new(StringComparer.Ordinal);
    }
}

public sealed record GizmoProfileSummary(string Id, string Name, string LauncherPath, string? SelectedSaveId, int SaveCount);
public sealed record GizmoSaveSnapshot(string Id, string Name, string FileName, long Length, string Sha256, DateTimeOffset CreatedUtc);
public sealed record PendingProfileSaveCapture(string ProfileId, string GameSavePath);
public sealed record ProfileSavePreparation(bool Success, string Message, string? GameSavePath, string? BackupPath, string? SnapshotId)
{
    public static ProfileSavePreparation Failed(string message, string? backupPath = null, string? gameSavePath = null) =>
        new(false, message, gameSavePath, backupPath, null);
}
