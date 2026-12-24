using Gizmo86.Core.Export;

namespace Gizmo86.Next;

/// <summary>
/// Shared command wiring for the Files/Assets export dialog. Keeping the format and scope
/// translation here lets the UI and its isolated Windows host exercise the same operation.
/// </summary>
internal static class AssetPanelExportCommand
{
    public static ExportOptions CreateOptions(Func<int, bool> isChecked, bool writeManifest = false)
    {
        ArgumentNullException.ThrowIfNull(isChecked);
        if (!Enumerable.Range(0, 9).Any(isChecked))
            throw new ArgumentException("Select at least one output format.", nameof(isChecked));
        return new(
        WritePng: isChecked(1),
        WriteDds: isChecked(6),
        WriteManifest: writeManifest,
        WriteRaw: isChecked(0),
        WriteFbx: isChecked(2) || isChecked(8),
        WriteWav: isChecked(3),
        WriteJson: isChecked(4),
        WriteText: isChecked(5),
        WriteJbsp: isChecked(7),
        FbxIncludeAnimations: isChecked(8));
    }

    public static (string? Category, string? EntryName) ResolveScope(
        int scopeIndex, string archiveName, string selectedEntryName) => scopeIndex switch
        {
            0 => (archiveName, selectedEntryName),
            1 => (archiveName, null),
            2 => (null, null),
            _ => throw new ArgumentOutOfRangeException(nameof(scopeIndex), scopeIndex, "Unknown asset export scope.")
        };

    public static IReadOnlyList<ExportArtifact> Execute(
        string dataDirectory,
        string outputPath,
        ExportOptions options,
        string? category,
        string? entryName,
        Action<string>? note,
        Func<byte[], CancellationToken, byte[]>? decodeAudio,
        Func<IReadOnlyList<string>, bool> confirmOverwrite,
        CancellationToken cancellationToken,
        Action<ExportProgress>? progress = null) => AssetExporter.Export(
            dataDirectory,
            outputPath,
            options,
            category,
            entryName,
            note: note,
            cancellationToken: cancellationToken,
            progress: progress,
            allowExistingDestination: true,
            decodeAudio: decodeAudio,
            confirmOverwrite: confirmOverwrite);
}
