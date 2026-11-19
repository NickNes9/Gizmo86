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
        float fovScale, bool skipIntro, bool modernHudCorners, bool showFpsCounter, int frameLimitFps,
        bool vSync, bool wireframeMode, bool effectorDebugDraw, bool freeCameraExperiment, bool instanceBoundsDebug)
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
            bool isOwned = string.Equals(ownership.Directory, gameDirectory, StringComparison.OrdinalIgnoreCase) &&
                previousShim is not null && previousConfig is not null &&
                Hash(previousShim) == ownership.ShimHash && Hash(previousConfig) == ownership.ConfigHash;
            if (!isOwned && !IsAcceptedHudRefreshMigration(gameDirectory, sourceBytes,
                    previousShim, previousConfig, previousOwnership))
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
            fovScale, skipIntro, modernHudCorners, showFpsCounter, frameLimitFps, vSync, wireframeMode,
            effectorDebugDraw, freeCameraExperiment, instanceBoundsDebug));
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
        bool skipIntro = false, bool modernHudCorners = false, bool showFpsCounter = false,
        int frameLimitFps = 0, bool vSync = true, bool wireframeMode = false,
        bool effectorDebugDraw = false, bool freeCameraExperiment = false, bool instanceBoundsDebug = false) =>
        new(gameDirectory, source, mode, videoMode, recoveryRoot, presentation, fovScale, skipIntro,
            modernHudCorners, showFpsCounter, frameLimitFps, vSync, wireframeMode, effectorDebugDraw,
            freeCameraExperiment, instanceBoundsDebug);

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
                bool isOwned = owner is not null &&
                    string.Equals(owner.Directory, Path.GetFullPath(gameDirectory), StringComparison.OrdinalIgnoreCase) &&
                    shim is not null && config is not null &&
                    Hash(shim) == owner.ShimHash && Hash(config) == owner.ConfigHash;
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

    // Narrow migration for the user-accepted HudRefreshStable profile. It is permitted only
    // when the game build, exact staged INI, prior ownership record, and helper code fingerprint
    // all match the captured candidate. No other externally changed helper is adopted.
    private const string AcceptedProfileHelperFingerprint = "06E3A3B442DD954E76130F6500EB89E3189121AA9AFE1DBC9DAAB7970C050529";
    private const string AcceptedProfileConfigHash = "B2218E665F941ACCA86102DE46BE673592F1CF2CB0F5097B1DBD00141D4D4CFC";
    private const string AcceptedGameExecutableHash = "0CD03152B19D72A9D68430E7BE40D501DC511A29B1423288A5C7729BCFA0EAF7";
    private const string PreviousOwnedHelperHash = "044988A5251C363B82A71186DF11F79A991A2EDD3D81E30AEDF958ACEEEA1E3B";
    private const string PreviousOwnedConfigHash = "22E00DFA94E829FC1A06F48E7CEA9387B97A0883E7EA8F18113F84763BC948C3";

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




