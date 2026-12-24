namespace Gizmo86.Core.Gameplay;

/// <summary>Stores one bounded route document per Gizmo profile; exported copies remain portable.</summary>
public static class PlayerRouteTraceProfileStore
{
    public static string GetPath(string profilesRoot, string profileId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profilesRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        if (profileId.Length > 128 || profileId.Any(character =>
                !(char.IsAsciiLetterOrDigit(character) || character is '-' or '_')))
            throw new ArgumentException("Profile ID contains an unsupported character.", nameof(profileId));
        return Path.Combine(Path.GetFullPath(profilesRoot), "route-traces", profileId, "position-route.json");
    }

    public static void Save(string profilesRoot, string profileId, PlayerRouteTraceDocument document)
    {
        byte[] bytes = PlayerRouteTraceJsonCodec.Serialize(document);
        string path = GetPath(profilesRoot, profileId);
        string directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, ".position-route-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       64 * 1024, FileOptions.WriteThrough))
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

    public static string SavePracticeCopy(string profilesRoot, string profileId, PlayerRouteTraceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Metadata?.IsPracticeCopy != true)
            throw new ArgumentException("Only an explicitly edited practice copy can be stored here.", nameof(document));
        byte[] bytes = PlayerRouteTraceJsonCodec.Serialize(document);
        string currentPath = GetPath(profilesRoot, profileId);
        string directory = Path.Combine(Path.GetDirectoryName(currentPath)!, "practice-copies");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory,
            $"practice-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            64 * 1024, FileOptions.WriteThrough);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
        return path;
    }

    public static PlayerRouteTraceDocument? Load(string profilesRoot, string profileId)
    {
        string path = GetPath(profilesRoot, profileId);
        if (!File.Exists(path)) return null;
        var info = new FileInfo(path);
        if (info.Length > PlayerRouteTraceJsonCodec.MaximumDocumentBytes)
            throw new InvalidDataException("Profile route recording exceeds the size limit.");
        return PlayerRouteTraceJsonCodec.Deserialize(File.ReadAllBytes(path));
    }
}
