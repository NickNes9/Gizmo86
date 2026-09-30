using System.ComponentModel;
using System.Runtime.CompilerServices;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Catalog;

namespace Gizmo86.Desktop.ViewModels;

// The identity a cached thumbnail is filed under: the archive, the entry's stored name, and the
// entry's payload offset. All three, and the name is one of them because a rename is a different
// entry - serving the old PNG under a new name would show the user one texture's pixels labelled as
// another's. The offset is the third field rather than a fourth identity: it is what tells two
// archives apart, and what tells an entry from a standalone file carrying the same name.
public readonly record struct ThumbnailKey(string Archive, string EntryName, long Offset)
{
    // The sentinel the four standalone .arc files are keyed under. Negative, and that is the whole
    // mechanism: ArcArchiveReader.Read rejects an entry whose offset points inside the 4-byte
    // header, so no PayloadOffset the catalog can report is below zero and this value cannot be one
    // of them. The smallest offset anywhere in the installed game is 4.
    public const long StandaloneFileOffset = -1;

    public static ThumbnailKey ForEntry(AssetCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new ThumbnailKey(entry.Archive, entry.EntryName, entry.PayloadOffset);
    }

    // The file name is both the archive and the entry name, because that is what it is: one file in
    // the data directory, with no entry inside anything.
    public static ThumbnailKey ForStandaloneFile(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        return new ThumbnailKey(fileName, fileName, StandaloneFileOffset);
    }
}

// One row of the middle pane: an archive's entry, with the numbers the catalog read out of the
// archive's table and the format its own leading bytes probed as.
//
// The row holds PNG bytes for its thumbnail and never a decoded image. That is what keeps this type
// - and the model that owns it - free of Avalonia, and it is why the window's PreviewImage control
// exists to turn the bytes into something drawable and to own disposing it.
public sealed class CatalogEntryRow : INotifyPropertyChanged
{
    private byte[]? _thumbnail;

    public CatalogEntryRow(AssetCatalogEntry entry, AssetFormat format)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(format);
        Entry = entry;
        Format = format;
        Key = ThumbnailKey.ForEntry(entry);
    }

    public AssetCatalogEntry Entry { get; }

    public AssetFormat Format { get; }

    public ThumbnailKey Key { get; }

    // The stored name, verbatim. Sixteen entry names in this install carry trailing spaces and are
    // not trimmed here either, because the name is part of the cache key above and trimming it would
    // file two entries under one key.
    public string Name => Entry.EntryName;

    public string SizeText => $"{Entry.PayloadSize:N0} B";

    public string OffsetText => $"0x{Entry.PayloadOffset:X}";

    public string CrcText => $"0x{Entry.StoredCrc:X8}";

    // The detector's two fields and nothing else. Detail on a texture entry is that entry's interior
    // name, its dimensions and its pixel format, or the header's own refusal message.
    public string FormatText => Format.Detail is null ? Format.Name : $"{Format.Name} — {Format.Detail}";

    // PNG bytes, or null until the thumbnail has been produced. Set by the model that owns the cache
    // and not from the view, so the only way a row acquires an image is through the provider.
    public byte[]? Thumbnail
    {
        get => _thumbnail;
        internal set
        {
            if (!ReferenceEquals(_thumbnail, value))
            {
                _thumbnail = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasThumbnail));
                OnPropertyChanged(nameof(ThumbnailPlaceholder));
            }
        }
    }

    public bool HasThumbnail => _thumbnail is not null;

    // What a grid cell shows before its bytes arrive, and what it shows for an entry nothing can
    // render. Neither is an error: on this install 1,703 of 1,703 textures render, and the entries
    // that do not are the majority of the catalog by count.
    public string ThumbnailPlaceholder => _thumbnail is null ? "no preview" : "";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
