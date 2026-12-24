namespace Gizmo86.Next;

internal sealed record AssetQuickBrowseOption(string Label, string ArchiveName)
{
    public override string ToString() => Label;
}

/// <summary>Quick-browse targets are exposed only when their source archive is present.</summary>
internal static class AssetQuickBrowse
{
    private static readonly AssetQuickBrowseOption[] Options =
    [
        new("Animation clips", "Animations"),
        new("Sound cues", "Sounds"),
        new("PCM samples", "Samples"),
        new("Audio streams", "AudioStreams")
    ];

    public static IReadOnlyList<AssetQuickBrowseOption> Available(IEnumerable<string> archiveNames)
    {
        ArgumentNullException.ThrowIfNull(archiveNames);
        var names = new HashSet<string>(archiveNames, StringComparer.OrdinalIgnoreCase);
        return Options.Where(option => names.Contains(option.ArchiveName)).ToArray();
    }
}
