using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Gizmo86.Core.GameSettings;

/// <summary>Prepares only known Gizmo files, retaining the state of this application attempt.</summary>
public sealed class OwnedDisplayPreparation
{
    private sealed record Ownership(string Directory, string ShimHash, string ConfigHash);
    private sealed record SavedFile(string Path, byte[]? Previous, byte[] Next);
    private readonly List<SavedFile> _files = [];
    private readonly List<SavedFile> _written = [];
    private readonly string _journalDirectory;

    private OwnedDisplayPreparation(string gameDirectory, string source, DisplayModeChoice mode,
        VideoScalingMode videoMode, string recoveryRoot, PresentationMode presentation,
        float fovScale, bool skipIntro, bool modernHudCorners, bool showFpsCounter)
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

        if (previousOwnership is not null)
        {
            Ownership ownership = JsonSerializer.Deserialize<Ownership>(previousOwnership)
                ?? throw new IOException("The display helper ownership record is invalid.");
            if (!string.Equals(ownership.Directory, gameDirectory, StringComparison.OrdinalIgnoreCase) ||
                previousShim is null || previousConfig is null ||
                Hash(previousShim) != ownership.ShimHash || Hash(previousConfig) != ownership.ConfigHash)
                throw new IOException("The display helper or its settings changed outside Gizmo. Restore the owned files before applying settings.");
        }
        else if (previousShim is not null || previousConfig is not null)
        {
            // Migrate the old launcher only when both files establish the known implementation.
            if (previousShim is null || previousConfig is null ||
                !sourceBytes.AsSpan().SequenceEqual(previousShim) ||
                !Encoding.UTF8.GetString(previousConfig).StartsWith("# Written by Gizmo 86.", StringComparison.Ordinal))
                throw new IOException("An unrecognized display helper or settings file is present. Gizmo will not overwrite it.");
        }

        byte[] configBytes = Encoding.UTF8.GetBytes(DisplayShim.RenderConfig(mode, videoMode, presentation,
            fovScale, skipIntro, modernHudCorners, showFpsCounter));
        byte[] ownershipBytes = JsonSerializer.SerializeToUtf8Bytes(
            new Ownership(gameDirectory, Hash(sourceBytes), Hash(configBytes)));
        _files.Add(new(targetShim, previousShim, sourceBytes));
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
        bool skipIntro = false, bool modernHudCorners = false, bool showFpsCounter = false) =>
        new(gameDirectory, source, mode, videoMode, recoveryRoot, presentation, fovScale, skipIntro,
            modernHudCorners, showFpsCounter);

    public string RecoveryDirectory => _journalDirectory;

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
                if (owner is null || !string.Equals(owner.Directory, Path.GetFullPath(gameDirectory), StringComparison.OrdinalIgnoreCase) ||
                    shim is null || config is null || Hash(shim) != owner.ShimHash || Hash(config) != owner.ConfigHash)
                    return DisplayShimOutcome.Failed("The display helper or settings changed outside Gizmo. The files were preserved.");
                return DisplayShimOutcome.Ok("Owned display helper and settings confirmed.");
            }
            if (shim is null && config is null) return DisplayShimOutcome.Ok("Apply settings to prepare the display helper.");
            if (shim is not null && config is not null && File.Exists(source) &&
                File.ReadAllBytes(source).AsSpan().SequenceEqual(shim) &&
                Encoding.UTF8.GetString(config).StartsWith("# Written by Gizmo 86.", StringComparison.Ordinal))
                return DisplayShimOutcome.Ok("Existing Gizmo display helper confirmed.");
            return DisplayShimOutcome.Failed("An unrecognized display helper or settings file is present. Gizmo will not overwrite it.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException or JsonException)
        {
            return DisplayShimOutcome.Failed($"Display helper ownership could not be confirmed: {ex.Message}");
        }
    }

    public void Commit()
    {
        foreach (SavedFile file in _files)
        {
            EnsureOrdinaryPath(file.Path);
            if (!Same(ReadExisting(file.Path), file.Previous))
                throw new IOException("A display file changed while settings were being prepared. Apply was stopped.");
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
