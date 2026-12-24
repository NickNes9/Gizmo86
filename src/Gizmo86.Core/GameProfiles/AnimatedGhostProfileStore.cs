using Gizmo86.Core.Gameplay;

namespace Gizmo86.Core.GameProfiles;

public sealed record AnimatedGhostProfileRecording(Guid Id, long SizeBytes, string BuildFingerprint,
    int VisitCount, bool IsPracticeCopy);

/// <summary>
/// Keeps portable animated recordings under one validated profile ID. Saves are immutable,
/// profile-local, and created atomically without replacing an existing recording.
/// </summary>
public sealed class AnimatedGhostProfileStore
{
    public const int MaximumRecordingsPerProfile = 256;
    private readonly string _root;

    public AnimatedGhostProfileStore(string rootDirectory) => _root = Path.GetFullPath(rootDirectory);

    public IReadOnlyList<AnimatedGhostProfileRecording> List(string profileId)
    {
        string directory = ProfileDirectory(profileId);
        if (!Directory.Exists(directory)) return [];
        string[] paths = Directory.EnumerateFiles(directory, "*.gzg", SearchOption.TopDirectoryOnly)
            .Take(MaximumRecordingsPerProfile + 1)
            .ToArray();
        if (paths.Length > MaximumRecordingsPerProfile)
            throw new InvalidDataException("This profile exceeds the animated recording count limit.");
        return paths
            .Select(path => TryGetId(path, out Guid id) ? Describe(id, path) : null)
            .Where(item => item is not null)
            .Cast<AnimatedGhostProfileRecording>()
            .OrderBy(item => item.Id)
            .ToArray();
    }

    public AnimatedGhostRun Open(string profileId, Guid recordingId)
    {
        if (recordingId == Guid.Empty) throw new ArgumentException("A recording ID is required.", nameof(recordingId));
        string path = RecordingPath(profileId, recordingId);
        if (!File.Exists(path)) throw new FileNotFoundException("The animated recording is not stored in this profile.", path);
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > AnimatedGhostCodec.MaximumFileBytes)
            throw new InvalidDataException("Animated ghost recording exceeds its file-size limit.");
        return AnimatedGhostCodec.Read(input);
    }

    public AnimatedGhostRuntimePlayback OpenPlayback(string profileId, Guid recordingId) =>
        new(Open(profileId, recordingId));

    public AnimatedGhostProfileRecording SaveNew(string profileId, Guid recordingId, AnimatedGhostRun run)
    {
        if (recordingId == Guid.Empty) throw new ArgumentException("A recording ID is required.", nameof(recordingId));
        AnimatedGhostCodec.Validate(run);
        string directory = ProfileDirectory(profileId);
        Directory.CreateDirectory(directory);
        if (Directory.EnumerateFiles(directory, "*.gzg", SearchOption.TopDirectoryOnly)
            .Take(MaximumRecordingsPerProfile).Count() >= MaximumRecordingsPerProfile)
            throw new InvalidDataException("This profile has reached its animated recording count limit.");
        string destination = Path.Combine(directory, recordingId.ToString("N") + ".gzg");
        if (File.Exists(destination)) throw new IOException("A recording with that ID already exists in this profile.");

        string temporary = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       64 * 1024, FileOptions.WriteThrough))
            {
                AnimatedGhostCodec.Write(output, run);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, destination);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        return Describe(recordingId, destination);
    }

    public AnimatedGhostProfileRecording ImportNew(string profileId, Guid recordingId, Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek)
            throw new ArgumentException("Animated ghost import needs a readable, seekable source.", nameof(source));
        if (source.Length - source.Position is < 1 or > AnimatedGhostCodec.MaximumFileBytes)
            throw new InvalidDataException("Animated ghost import exceeds its file-size limit.");
        return SaveNew(profileId, recordingId, AnimatedGhostCodec.Read(source));
    }

    private string ProfileDirectory(string profileId)
    {
        if (!Guid.TryParseExact(profileId, "N", out Guid parsed) || parsed == Guid.Empty)
            throw new ArgumentException("Profile IDs must be 32-character GUIDs.", nameof(profileId));
        return Path.Combine(_root, "profiles", parsed.ToString("N"), "animated-ghosts");
    }

    private string RecordingPath(string profileId, Guid recordingId) =>
        Path.Combine(ProfileDirectory(profileId), recordingId.ToString("N") + ".gzg");

    private static bool TryGetId(string path, out Guid id) =>
        Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out id) && id != Guid.Empty;

    private static AnimatedGhostProfileRecording Describe(Guid id, string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > AnimatedGhostCodec.MaximumFileBytes)
            throw new InvalidDataException("Animated ghost recording exceeds its file-size limit.");
        AnimatedGhostRun run = AnimatedGhostCodec.Read(input);
        return new(id, input.Length, run.BuildFingerprint, run.Visits.Length, run.IsPracticeCopy);
    }
}
