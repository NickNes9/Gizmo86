using System.ComponentModel;
using System.Runtime.CompilerServices;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Catalog;

namespace Gizmo86.Desktop.ViewModels;

// The identity a cached thumbnail is filed under: the archive, the entry's stored name, and the
// entry's payload offset. The name is one field because a rename is a different entry - serving the
// old PNG under a new name would show the user one texture's pixels labelled as another's. The offset
// is the third for the same reason the reader matches an entry on name and offset together: an
// archive rewritten between the catalog's read and the browser's puts the same name at a different
// position, and a key without the offset would serve one entry's bytes for another.
//
// The four standalone .arc files are not keyed at all. They are whole files read from the data
// directory, they are previewed in the pane rather than in the grid, and they never enter the
// thumbnail cache, so there is no key for them to collide with.
public readonly record struct ThumbnailKey(string Archive, string EntryName, long Offset)
{
    public static ThumbnailKey ForEntry(AssetCatalogEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new ThumbnailKey(entry.Archive, entry.EntryName, entry.PayloadOffset);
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
    private bool _noPreview;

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
                OnPropertyChanged(nameof(ThumbnailPlaceholder));
            }
        }
    }

    // What a grid cell shows before its bytes arrive, and what it shows for an entry nothing can
    // render. Neither is an error: on this install 1,703 of 1,703 textures render, and the entries
    // that do not are the majority of the catalog by count.
    //
    // Empty and "no preview" are two different answers rather than one, because before the model has
    // been asked this row knows nothing about its own future, and saying "no preview" would be a
    // claim about a texture whose decode is in flight. The row cannot work that out for itself -
    // whether a provider claims a format is the provider's business, not a fact about a payload -
    // so the model says so through MarkNoPreview, and the XAML still binds this one name.
    public string ThumbnailPlaceholder => _thumbnail is null && _noPreview ? "no preview" : "";

    // Set by the model that owns the cache, and only there, at the point it has established that no
    // provider claims this row's format. A row that is never asked stays false, which is the honest
    // answer for a cell the grid has not built yet.
    internal void MarkNoPreview()
    {
        if (_noPreview)
            return;
        _noPreview = true;
        OnPropertyChanged(nameof(ThumbnailPlaceholder));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
