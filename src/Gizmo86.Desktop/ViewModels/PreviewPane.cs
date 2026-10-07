using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Models;

namespace Gizmo86.Desktop.ViewModels;

// What the right-hand pane shows, in words and in PNG bytes.
//
// Four outcomes and an empty pane, and the rule that governs all five is that a state the tool is in
// is not an error the user caused. Unsupported in particular is the majority of this catalog by entry
// count - on the installed game the preview provider claims 1,703 entries and none of the other
// archives' 14,619 - so it is worded as "nothing here renders that" and never as a failure. Undecodable
// is worded the same way, and for a second reason: it is also where a whole image family this build
// does not read arrives, because the provider claims AssetKind.Image and the detector calls a PNG one.
// The provider's own Detail is carried verbatim wherever it has one, because the decoder's diagnosis of
// a file is worth more to a reader than any wording invented here - and here it is the Caption, not the
// title, that says whether the bytes are a file this build mishandles or a family it never claimed to
// read.
//
// No image type appears on this type. The bytes go to the window's PreviewImage, which owns the
// Avalonia Bitmap and disposing it; that is the entire reason the model can be tested with no
// Avalonia application running. A model additionally puts its vertices here rather than only its PNG,
// because a turn cannot be done with a rendered image: a drag redraws from the same vertices at
// interactive speed, so ModelRotation holds them and ModelSpinPreview asks it for a projection.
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
    private ModelRotation? _rotation;
    private ModelSurface? _surface;
    public ModelSurface? Surface
    {
        get => _surface;
        private set { _surface = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasSurface)); OnPropertyChanged(nameof(ShowsRenderedImage)); }
    }
    public bool HasSurface => _surface is not null;

    public void ShowAudio(string name, string detail)
    {
        Clear();
        HasSelection = true;
        Kind = PreviewResultKind.Ready;
        Title = name;
        Caption = detail;
        Message = "Use Play/Pause, Stop and the seek bar. Cues may offer several clips; engine mixing, random selection and effects are not simulated.";
    }

    public void ShowSurface(ModelSurface surface)
    {
        Clear();
        HasSelection = true;
        Kind = PreviewResultKind.Ready;
        Surface = surface;
        Title = surface.Name;
        Caption = $"{surface.VertexCount:N0} vertices · {surface.TriangleCount:N0} triangles · {surface.Parts.Length:N0} geometry parts";
        Hint = "Left drag: rotate · Wheel: zoom · Right/middle drag: pan · Fit: reset camera";
        int textured = surface.Parts.Count(p => p.Uvs.Length > 0 && surface.Textures.ContainsKey(p.MaterialId));
        int collision = surface.Parts.Count(p => surface.CollisionMaterialIds.Contains(p.MaterialId));
        Message = $"{textured:N0} parts have a linked base texture. Unresolved materials are shaded grey." +
            (collision > 0 ? $" {collision:N0} parts with collision/helper shaders are hidden." : "");
    }
    private string? _caption;
    private string? _hint;
    private PreviewRenderMode _renderMode = PreviewRenderMode.Textured;
    public PreviewRenderMode RenderMode
    {
        get => _renderMode;
        set { if (_renderMode != value) { _renderMode = value; OnPropertyChanged(); } }
    }
    private bool _showHelpers;
    public bool ShowHelpers
    {
        get => _showHelpers;
        set { if (_showHelpers != value) { _showHelpers = value; OnPropertyChanged(); } }
    }
    private bool _helpersOnly;
    public bool HelpersOnly
    {
        get => _helpersOnly;
        set { if (_helpersOnly != value) { _helpersOnly = value; OnPropertyChanged(); } }
    }
    public IReadOnlyList<PreviewRenderMode> RenderModeItems { get; } = Enum.GetValues<PreviewRenderMode>();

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

    // What the provider said about what it drew, verbatim, or null where it had nothing to qualify.
    //
    // This was carried on this type from the start and bound to nothing at all: Preview.Message is
    // what the window showed, and for a Ready outcome that is the format's own name and the probe's
    // one-line detail - the provider's own words never reached the screen. That cost exactly one
    // thing in this build, because exactly one provider returns a Detail for a successful decode:
    // ModelPointPreviewProvider, whose Detail ends "Faces are not decoded, so this is not the model's
    // surface." That sentence is the reason the file writes it, and no user of the pane could read it.
    //
    // For a model this is ModelRotation's caption rather than the provider's, because the one thing
    // the provider cannot know is how much of the model the interactive view is actually drawing.
    public string? Caption
    {
        get => _caption;
        private set { if (_caption != value) { _caption = value; OnPropertyChanged(); } }
    }

    // How to turn a picture that can be turned, or null where there is nothing to turn. Separate from
    // Caption rather than appended to it: it is an instruction rather than a statement about the
    // file, and it is the only text on this pane that changes when the selection does.
    public string? Hint
    {
        get => _hint;
        private set { if (_hint != value) { _hint = value; OnPropertyChanged(); } }
    }

    // The vertices behind a model preview, so the window can draw it from something other than the
    // rendered PNG. Null for every other kind, and a null here is what CanRotate reports.
    public ModelRotation? Rotation
    {
        get => _rotation;
        private set
        {
            if (ReferenceEquals(_rotation, value)) return;
            _rotation = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanRotate));
            OnPropertyChanged(nameof(ShowsRenderedImage));
        }
    }

    // Whether this pane's picture can be turned. Raised from Rotation's setter rather than derived in
    // the getter, for the reason HasImage gives: the window binds this name to the control's
    // IsVisible, and a OneWay binding reads its source once at bind time and again only when the
    // source raises the name.
    public bool CanRotate => _rotation is not null;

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
        OnPropertyChanged(nameof(ShowsRenderedImage));
    }

    /// <summary>
    /// Whether the finished PNG is what the window should draw, as opposed to the turning picture.
    ///
    /// Both are in the visual tree at once and this is what chooses between them, rather than the
    /// window swapping one control for another: PreviewImage releases its decoded bitmap when it
    /// leaves the visual tree, and an <c>IsVisible</c> collapse does not detach anything, so the
    /// picture the user was not looking at stays decoded and comes back without a decode.
    /// </summary>
    public bool ShowsRenderedImage => _hasImage && _rotation is null && _surface is null;

    // Drops back to the empty state. Called when the selection stops being an entry the pane can be
    // about, because leaving the last image up while the list underneath it has been replaced would
    // be showing one entry's pixels beside another entry's name.
    public void Clear()
    {
        Surface = null;
        HasSelection = false;
        Kind = default;
        Png = null;
        Width = null;
        Height = null;
        Detail = null;
        Rotation = null;
        Caption = null;
        Hint = null;
        Title = NothingSelectedTitle;
        Message = NothingSelectedMessage;
    }

    // Shows one provider outcome. format is the classification the entry was probed as, and it is
    // what the unsupported wording names - it is the only thing known about a file nothing will render.
    //
    // modelBytes is the entry's own payload, supplied only for a model, and read here rather than by
    // the control that will draw it: the vertices have to be parsed once, and the pane is the only
    // place that knows which entry the bytes belong to. It is a copy-free view over the same array the
    // provider was given, so nothing is duplicated.
    public void Show(PreviewResult result, AssetFormat format, ReadOnlyMemory<byte>? modelBytes = null)
    {
        Surface = null;
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(format);

        HasSelection = true;
        Kind = result.Kind;
        Png = result.Png;
        Width = result.Width;
        Height = result.Height;
        Detail = result.Detail;

        // Only a model is turned, and only when it read: a picture the provider could not produce has
        // no vertices to turn, and offering a drag on it would be offering a control that does
        // nothing. Read before the words below so Caption can be the rotation's, which is the one
        // that knows how much of the model is actually being drawn.
        Rotation = modelBytes is { } bytes ? ModelRotation.Read(bytes.Span) : null;

        switch (result.Kind)
        {
            case PreviewResultKind.Ready:
                Title = $"{result.Width} × {result.Height}";
                Message = format.Detail is null ? format.Name : $"{format.Name} — {format.Detail}";
                break;
            case PreviewResultKind.Unsupported:
                Title = "No preview available";
                Message = $"No preview provider in this build claims {format.Name}, so it cannot be displayed yet. You can inspect metadata/hex or export its original bytes.";
                break;
            case PreviewResultKind.Undecodable:
                // Named as this build's limit rather than as a fault in the file, because
                // Undecodable is also what a whole image family the codecs do not read arrives as -
                // AssetKind.Image claims a PNG and this build reads a bitmap and an 8-bit greyscale
                // Targa - so "the decoder refused these bytes" would read as a verdict on the user's
                // file about something that is a statement about us. The decoder's own reason is
                // carried below verbatim, and it is that reason which says which of the two it is.
                Title = "This build cannot read these bytes";
                Message = result.Detail ?? "This build could not read these bytes and reported no reason.";
                break;
            default:
                // Failed means claimed work went wrong - a read that threw, a payload that would not
                // fit in memory - which is a narrower thing than it was before the unrecognised-bytes
                // case moved to Undecodable above, and this wording is the older one because it still
                // describes what is left.
                Title = "Could not be read";
                Message = result.Detail ?? "Reading this entry failed and reported no reason.";
                break;
        }

        // The provider's own words for every kind it has words for, and ModelRotation's for a model -
        // which is the same counts and the same faces caveat plus what the interactive view dropped.
        // The Hint is the only text here that depends on the selection rather than on the file, and
        // both are set from values that cannot change while a drag is in progress: a drag moves
        // ModelRotation.Yaw and Pitch and nothing else, so the caveat stays on screen throughout.
        Caption = Rotation?.Caption ?? result.Detail;
        Hint = Rotation is null ? null : ModelRotation.Hint;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
