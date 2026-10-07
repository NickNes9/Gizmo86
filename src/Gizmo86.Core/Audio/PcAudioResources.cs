using System.Globalization;
using System.Collections.Concurrent;
using Gizmo86.Core.Archives;

namespace Gizmo86.Core.Audio;

public sealed record PcAudioResource(string Name, string Path, uint Identity, string Archive);

/// <summary>Read-only PC external audio identities; display aliases never rename source files.</summary>
public sealed class PcAudioResources
{
    private static readonly ConcurrentDictionary<string, (string Stamp, PcAudioResources Value)> Cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, PcAudioResource> _samples = [];
    private readonly Dictionary<uint, PcAudioResource> _streams = [];
    private readonly Dictionary<uint, ArcEntry> _sampleEntries = [];
    public string Root { get; }
    private PcAudioResources(string root)
    {
        Root = root;
        AddArchive("samples.arc", "Geb", ".geb", _samples);
        AddArchive("audiostr.arc", "Dee", ".dee", _streams);
    }

    public static PcAudioResources? Find(string path)
    {
        string? root = Directory.Exists(path) ? Path.GetFullPath(path) : Path.GetDirectoryName(Path.GetFullPath(path));
        for (int level = 0; root is not null && level < 6; level++, root = Path.GetDirectoryName(root))
        {
            if (!File.Exists(Path.Combine(root, "samples.arc")) && !File.Exists(Path.Combine(root, "audiostr.arc"))) continue;
            try
            {
                string stamp = string.Join("|", new[] { "samples.arc", "audiostr.arc" }.Select(name =>
                {
                    var info = new FileInfo(Path.Combine(root, name));
                    return info.Exists ? $"{info.Length}:{info.LastWriteTimeUtc.Ticks}" : "missing";
                }));
                if (Cache.TryGetValue(root, out var cached) && cached.Stamp == stamp) return cached.Value;
                var index = new PcAudioResources(root);
                Cache[root] = (stamp, index);
                return index;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArcFormatException) { return null; }
        }
        return null;
    }

    private void AddArchive(string archiveName, string folder, string extension, Dictionary<uint, PcAudioResource> target)
    {
        string archivePath = Path.Combine(Root, archiveName), audioFolder = Path.Combine(Root, folder);
        if (!File.Exists(archivePath)) return;
        var files = (Directory.Exists(audioFolder) ? Directory.EnumerateFiles(audioFolder, "*", SearchOption.TopDirectoryOnly) : [])
            .Where(path => Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path)!, path => path, StringComparer.OrdinalIgnoreCase);
        using var stream = File.OpenRead(archivePath);
        var archive = new ArcArchiveReader(stream).Read(archiveName);
        foreach (var group in archive.Entries.GroupBy(entry => entry.StoredCrc))
        {
            if (group.Key is 0 or 0xcdcdcdcd or 0xffffffff || group.Count() != 1) continue;
            if (!files.TryGetValue(group.Key.ToString("x8"), out string? file)) file = Path.Combine(audioFolder, group.Key.ToString("x8") + extension);
            var entry = group.Single();
            target.Add(group.Key, new PcAudioResource(entry.Name, file, group.Key, archiveName));
            if (archiveName == "samples.arc") _sampleEntries.Add(group.Key, entry);
        }
    }

    public PcAudioResource? Sample(uint identity) => _samples.GetValueOrDefault(identity);
    public PcAudioResource? Stream(uint identity) => _streams.GetValueOrDefault(identity);
    public byte[] ReadAudio(PcAudioResource resource, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (File.Exists(resource.Path))
        {
            if (new FileInfo(resource.Path).Length > 128 * 1024 * 1024) throw new InvalidDataException("Audio exceeds the 128 MiB preview limit.");
            return File.ReadAllBytes(resource.Path);
        }
        if (resource.Archive != "samples.arc" || !_sampleEntries.TryGetValue(resource.Identity, out var entry))
            throw new FileNotFoundException($"Missing linked audio: {resource.Path}");
        if (entry.Size > 128 * 1024 * 1024) throw new InvalidDataException("Sample exceeds the preview limit.");
        using var stream = File.OpenRead(Path.Combine(Root, "samples.arc"));
        stream.Position = entry.Offset;
        byte[] payload = new byte[entry.Size]; stream.ReadExactly(payload);
        token.ThrowIfCancellationRequested();
        return PcSampleWave.Wrap(payload);
    }
    public IReadOnlyList<PcAudioResource> CueClips(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 8 || !payload[..6].SequenceEqual(new byte[6])) throw new InvalidDataException("Unsupported PC sound cue header.");
        int firstEnd = payload[6..].IndexOf((byte)0);
        if (firstEnd < 0) throw new InvalidDataException("Missing sound cue name.");
        int secondStart = 7 + firstEnd;
        if (secondStart >= payload.Length) throw new InvalidDataException("Missing sound cue name echo.");
        int secondLength = payload[secondStart..].IndexOf((byte)0);
        if (secondLength != firstEnd || !payload.Slice(6, firstEnd).SequenceEqual(payload.Slice(secondStart, secondLength)))
            throw new InvalidDataException("Unsupported sound cue name echo.");
        int body = secondStart + secondLength + 1;
        int tail = payload.Length - body;
        if (tail < 85 || (tail - 85) % 24 != 0) throw new InvalidDataException("Unsupported sound cue reference layout.");
        int count = 1 + (tail - 85) / 24;
        var clips = new List<PcAudioResource>(count);
        for (int index = 0; index < count; index++)
        {
            uint identity = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(body + 64 + index * 24, 4));
            var clip = Sample(identity) ?? throw new InvalidDataException($"Unresolved sample identity {identity:x8}; no clip guessed.");
            clips.Add(clip);
        }
        return clips;
    }
    public PcAudioResource? Loose(string path)
    {
        if (!uint.TryParse(Path.GetFileNameWithoutExtension(path), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint identity)) return null;
        PcAudioResource? resource = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".geb" => Sample(identity),
            ".dee" => Stream(identity),
            _ => null
        };
        return resource is not null && Path.GetFullPath(path).Equals(Path.GetFullPath(resource.Path), StringComparison.OrdinalIgnoreCase) ? resource : null;
    }

    public static string? DisplayAlias(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is not (".geb" or ".dee")) return null;
        var resource = Find(path)?.Loose(path);
        return resource is null ? null : string.Join(" ", resource.Name.Replace('_', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
