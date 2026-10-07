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

    // Set only on a row that came out of a search across the whole install. A global search returns
    // entries from every archive at once, so two rows can carry the same name and the pane has to say
    // which archive each came from - without this column a result is unattributable.
    public string ArchiveText { get; init; } = "";

    // Whether this row is a global result, which is what shows that column. A row from browsing one
    // archive leaves it false and the column collapses to nothing, rather than repeating the same
    // archive name down 1,703 rows.
    public bool IsGlobalResult { get; init; }

    // Set when the row is a loose file rather than an entry inside an archive, and the absolute path
    // it was found at. Null for every archived entry, and every archived read path here goes through
    // the archive's own table instead - which is why this is a separate field rather than an entry
    // with an empty Archive field: an entry with no archive is not something the reader can open.
    public string? LoosePath { get; init; }
    public string? AudioAlias { get; init; }

    // The stored name, verbatim. Sixteen entry names in this install carry trailing spaces and are
    // not trimmed here either, because the name is part of the cache key above and trimming it would
    // file two entries under one key.
    public string Name => LoosePath is null ? Entry.EntryName : Path.GetFileName(LoosePath);

    // What the browser lists: the stored name with the format's own extension appended, so a texture
    // reads `quickclaw_body.txfl` rather than `quickclaw_body` and a list of 1,703 bare names can be
    // scanned for the kind of thing it holds. Name stays untouched above it, because this is a
    // display aid and not a rename - nothing writes this string to a file.
    //
    // Appended only when the stored name carries no extension of its own. That one rule keeps three
    // awkward cases out: the game's own `brush.arc`, which is a bitmap wearing an archive name and
    // would otherwise read `brush.arc.bmp`; a loose `aa2c667b.geb`, which would read
    // `aa2c667b.geb.wav`; and `a_aj_trench_edge.no_alpha`, a texture whose name genuinely ends in
    // something dot-shaped. And a format with no extension of its own appends nothing at all.
    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(AudioAlias)) return $"{AudioAlias} · {Name}";
            string extension = Format.Extension;
            if (extension.Length == 0 || Path.GetExtension(Name).Length > 0)
                return Name;
            return Name + extension;
        }
    }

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
