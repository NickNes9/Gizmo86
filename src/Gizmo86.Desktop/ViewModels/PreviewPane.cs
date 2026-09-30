using System.ComponentModel;
using System.Runtime.CompilerServices;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Previews;

namespace Gizmo86.Desktop.ViewModels;

// What the right-hand pane shows, in words and in PNG bytes.
//
// Four outcomes and an empty pane, and the rule that governs all five is that a state the tool is in
// is not an error the user caused. Unsupported in particular is the majority of this catalog by entry
// count - on the installed game the preview provider claims 1,703 entries and none of the other
// archives' 14,619 - so it is worded as "nothing here renders that" and never as a failure. The
// provider's own Detail is carried verbatim wherever it has one, because the decoder's diagnosis of a
// file is worth more to a reader than any wording invented here.
//
// No image type appears on this type. The bytes go to the window's PreviewImage, which owns the
// Avalonia Bitmap and disposing it; that is the entire reason the model can be tested with no
// Avalonia application running.
public sealed class PreviewPane : INotifyPropertyChanged
{
    private PreviewResultKind _kind;
    private byte[]? _png;
    private int? _width;
    private int? _height;
    private string? _detail;
    private string _title = NothingSelectedTitle;
    private string _message = NothingSelectedMessage;
    private bool _hasSelection;
    private bool _hasImage;

    private const string NothingSelectedTitle = "Nothing selected";
    private const string NothingSelectedMessage = "Choose an archive, then an entry, to preview it.";

    public bool HasSelection
    {
        get => _hasSelection;
        private set { if (_hasSelection != value) { _hasSelection = value; RefreshHasImage(); OnPropertyChanged(); } }
    }

    public PreviewResultKind Kind
    {
        get => _kind;
        private set { if (_kind != value) { _kind = value; OnPropertyChanged(); } }
    }

    public byte[]? Png
    {
        get => _png;
        private set { if (!ReferenceEquals(_png, value)) { _png = value; RefreshHasImage(); OnPropertyChanged(); } }
    }

    public int? Width
    {
        get => _width;
        private set { if (_width != value) { _width = value; OnPropertyChanged(); } }
    }

    public int? Height
    {
        get => _height;
        private set { if (_height != value) { _height = value; OnPropertyChanged(); } }
    }

    // The provider's own Detail, unchanged, or null where the outcome carries none.
    public string? Detail
    {
        get => _detail;
        private set { if (_detail != value) { _detail = value; OnPropertyChanged(); } }
    }

    public string Title
    {
        get => _title;
        private set { if (_title != value) { _title = value; OnPropertyChanged(); } }
    }

    public string Message
    {
        get => _message;
        private set { if (_message != value) { _message = value; OnPropertyChanged(); } }
    }

    // Whether there is an image to draw. Checks the bytes rather than the Kind alone, because
    // PreviewResultKind.Ready is the enum's zero value and an empty pane would otherwise report it.
    //
    // Raised from the two setters whose fields decide it rather than from Show and Clear, because the
    // window binds this name to the image control's IsVisible and a OneWay binding reads its source
    // once at bind time and again only when the source raises the name again. A version that
    // recomputed this in the getters never raised it, so the control was collapsed from first layout
    // for the life of the window and no outcome was ever drawn.
    public bool HasImage => _hasImage;

    private void RefreshHasImage()
    {
        bool next = _hasSelection && _png is not null;
        if (_hasImage == next)
            return;
        _hasImage = next;
        OnPropertyChanged(nameof(HasImage));
    }

    // Drops back to the empty state. Called when the selection stops being an entry the pane can be
    // about, because leaving the last image up while the list underneath it has been replaced would
    // be showing one entry's pixels beside another entry's name.
    public void Clear()
    {
        HasSelection = false;
        Kind = default;
        Png = null;
        Width = null;
        Height = null;
        Detail = null;
        Title = NothingSelectedTitle;
        Message = NothingSelectedMessage;
    }

    // Shows one provider outcome. format is the classification the entry was probed as, and it is
    // what the unsupported wording names - it is the only thing known about a file nothing will render.
    public void Show(PreviewResult result, AssetFormat format)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(format);

        HasSelection = true;
        Kind = result.Kind;
        Png = result.Png;
        Width = result.Width;
        Height = result.Height;
        Detail = result.Detail;

        switch (result.Kind)
        {
            case PreviewResultKind.Ready:
                Title = $"{result.Width} × {result.Height}";
                Message = format.Detail is null ? format.Name : $"{format.Name} — {format.Detail}";
                break;
            case PreviewResultKind.Unsupported:
                Title = "No preview available";
                Message = $"No preview provider in this build claims {format.Name}, so there is nothing to draw. The entry is listed and its bytes are untouched.";
                break;
            case PreviewResultKind.Undecodable:
                Title = "The decoder refused these bytes";
                Message = result.Detail ?? "The decoder refused these bytes and reported no reason.";
                break;
            default:
                Title = "Could not be read";
                Message = result.Detail ?? "Reading this entry failed and reported no reason.";
                break;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
