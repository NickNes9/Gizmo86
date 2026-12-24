using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Input;
using Avalonia.Threading;
using System.Runtime.CompilerServices;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Models;

namespace Gizmo86.Desktop.ViewModels;

public sealed record CharacterRigChoice(string Name, CharacterRig? Rig,
    CharacterRigAssociationKind AssociationKind = CharacterRigAssociationKind.Manual);

public sealed class PreviewAnimationLayer : INotifyPropertyChanged
{
    private readonly Action<PreviewAnimationLayer> _changed;
    private readonly Action<PreviewAnimationLayer> _remove;
    private AnimationClipSummary? _selectedClip;
    private AnimationBlendMode _blendMode = AnimationBlendMode.Override;
    private bool _onlyAnimatedBones = true;
    private double _weight = 1;
    private string _status = "Choose a clip.";

    internal PreviewAnimationLayer(int index, ObservableCollection<AnimationClipSummary> choices,
        Action<PreviewAnimationLayer> changed, Action<PreviewAnimationLayer> remove)
    {
        Label = $"Overlay {index}";
        Choices = choices;
        _changed = changed;
        _remove = remove;
        RemoveCommand = new LayerCommand(() => _remove(this));
    }

    public string Label { get; }
    public ObservableCollection<AnimationClipSummary> Choices { get; }
    public IReadOnlyList<AnimationBlendMode> BlendModes { get; } = Enum.GetValues<AnimationBlendMode>();
    public ICommand RemoveCommand { get; }
    public AnimationClipSummary? SelectedClip
    {
        get => _selectedClip;
        set
        {
            if (ReferenceEquals(_selectedClip, value)) return;
            _selectedClip = value;
            OnPropertyChanged();
            _status = value is null ? "Choose a clip." : "Loading…";
            OnPropertyChanged(nameof(Status));
            _changed(this);
        }
    }
    public AnimationBlendMode BlendMode
    {
        get => _blendMode;
        set
        {
            if (_blendMode == value) return;
            _blendMode = value;
            OnPropertyChanged();
            _changed(this);
        }
    }
    public bool OnlyAnimatedBones
    {
        get => _onlyAnimatedBones;
        set
        {
            if (_onlyAnimatedBones == value) return;
            _onlyAnimatedBones = value;
            OnPropertyChanged();
            _changed(this);
        }
    }
    public double Weight
    {
        get => _weight;
        set
        {
            double normalized = double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
            if (Math.Abs(_weight - normalized) < .001) return;
            _weight = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(WeightLabel));
            _changed(this);
        }
    }
    public string WeightLabel => $"{Weight:P0}";
    public string Status => _status;

    internal void SetStatus(string status)
    {
        if (_status == status) return;
        _status = status;
        OnPropertyChanged(nameof(Status));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private sealed class LayerCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
}

// What the right-hand pane shows, in words and in encoded image bytes.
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
public sealed class PreviewPane : INotifyPropertyChanged, IDisposable
{
    private sealed record DecodedAnimation(AnimationClip? Clip,
        AnimationClipChannelData? Channels, CharacterRig? Rig, string? Error);

    private PreviewResultKind _kind;
    private byte[]? _imageBytes;
    private int? _width;
    private int? _height;
    private string? _detail;
    private string _title = NothingSelectedTitle;
    private string _message = NothingSelectedMessage;
    private bool _hasSelection;
    private bool _hasImage;
    private bool _canFlipTexture;
    private bool _textureFlipVertical;
    private bool _showSkeleton;
    private bool _hasSkeletonChoices;
    private bool _isSkeletonPickerExpanded;
    private ModelRotation? _rotation;
    private ModelSurface? _surface;
    private CharacterRigChoice? _selectedSkeleton;
    private CharacterRig? _sourceSkeleton;
    private CharacterRig? _modelSkeleton;
    private string? _modelRigResolutionMethod;
    private CharacterRig? _animationRig;
    private CharacterRig? _animationSetRig;
    private CharacterRigChoice? _selectedAnimationSource;
    private IReadOnlyList<CharacterRig> _availableRigs = [];
    private IReadOnlyList<AnimationClipSummary> _availableAnimations = [];
    private Dictionary<CharacterRig, List<AnimationClipSummary>> _animationsByRig =
        new(ReferenceEqualityComparer.Instance);
    private string _modelEntryName = "";
    private string _sourceRigInference = "";
    private string _skeletonStatus = "";
    private AnimationClipSummary? _selectedAnimation;
    private string _animationStatus = "";
    private AnimationClip? _animationClip;
    private AnimationClipChannelData? _animationChannels;
    private string? _animationLoadError;
    private readonly System.Threading.Timer _animationTimer;
    private readonly Dictionary<string, DecodedAnimation> _decodedAnimations = new(StringComparer.OrdinalIgnoreCase);
    private ModelSurface? _baseSurface;
    private double _animationDurationSeconds;
    private double _animationPositionSeconds;
    private double _animationElapsedSeconds;
    private long _animationLastTimestamp;
    private bool _isAnimationPlaying;
    private bool _disposed;

    public PreviewPane()
    {
        _animationTimer = new System.Threading.Timer(_ => Avalonia.Threading.Dispatcher.UIThread.Post(AdvanceAnimation), null, Timeout.Infinite, Timeout.Infinite);
        AnimationPlayPauseCommand = new PreviewCommand(ToggleAnimationPlayback, () => CanPlayAnimation);
        AnimationStopCommand = new PreviewCommand(StopAnimationPlayback, () => CanStopAnimation);
        AnimationLayerAddCommand = new PreviewCommand(AddAnimationLayer, () => CanAddAnimationLayer);
    }
    public event EventHandler<string?>? AnimationSelectionRequested;
    public ICommand AnimationPlayPauseCommand { get; }
    public ICommand AnimationStopCommand { get; }
    public ICommand AnimationLayerAddCommand { get; }
    public bool CanPlayAnimation => _animationClip is not null && _animationChannels is not null &&
        _animationRig is not null && SelectedSkeleton?.Rig is not null &&
        _animationClip.BoneChannels.Count == _animationRig.Bones.Count &&
        AnimationPoseSampler.HasAnimatedKeys(_animationChannels);
    public bool CanStopAnimation => _animationClip is not null &&
        (IsAnimationPlaying || AnimationPositionSeconds > 0);
    public bool IsAnimationPlaying
    {
        get => _isAnimationPlaying;
        private set
        {
            if (_isAnimationPlaying == value) return;
            _isAnimationPlaying = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(AnimationPlayPauseLabel));
            RefreshAnimationCommands();
        }
    }
    public string AnimationPlayPauseLabel => IsAnimationPlaying ? "Pause" : "Play";
    public double AnimationPositionSeconds
    {
        get => _animationPositionSeconds;
        private set
        {
            if (Math.Abs(_animationPositionSeconds - value) < 0.001) return;
            _animationPositionSeconds = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(AnimationTimeLabel));
            RefreshAnimationCommands();
        }
    }
    public string AnimationTimeLabel =>
        $"{FormatAnimationTime(AnimationPositionSeconds)} / {FormatAnimationTime(_animationDurationSeconds)}";
    public ObservableCollection<string> SkeletonBoneLabels { get; } = [];
    public ObservableCollection<CharacterRigChoice> AnimationSourceChoices { get; } = [];
    public ObservableCollection<AnimationClipSummary> AnimationChoices { get; } = [];
    public ObservableCollection<PreviewAnimationLayer> AnimationLayers { get; } = [];
    public bool HasAnimationSourceChoices => AnimationSourceChoices.Count > 0;
    public bool HasAnimationChoices => AnimationChoices.Count > 0;
    public bool HasAnimationLayers => AnimationLayers.Count > 0;
    public CharacterRigChoice? SelectedAnimationSource
    {
        get => _selectedAnimationSource;
        set
        {
            if (ReferenceEquals(_selectedAnimationSource, value)) return;
            _selectedAnimationSource = value;
            OnPropertyChanged();
            RefreshAnimationChoices();
        }
    }
    public bool CanAddAnimationLayer => CanPlayAnimation;
    public AnimationClipSummary? SelectedAnimation
    {
        get => _selectedAnimation;
        set
        {
            if (ReferenceEquals(_selectedAnimation, value)) return;
            _selectedAnimation = value;
            _animationRig = value is null
                ? null
                : AnimationRigAssociationResolver.Resolve(value.Name, value.BoneChannelCount, _availableRigs);
            OnPropertyChanged();
            ResetAnimationPlayback(clearSurface: false);
            _animationClip = null;
            _animationChannels = null;
            _animationLoadError = null;
            if (_baseSurface is not null) Surface = _baseSurface;
            if (value is not null && _decodedAnimations.TryGetValue(value.Name, out DecodedAnimation? cached))
                SetBaseAnimation(cached, resetPosition: false);
            else if (value is not null)
                AnimationSelectionRequested?.Invoke(this, value.Name);
            RefreshAnimationStatus();
            RefreshAnimationCommands();
            if (_animationClip is not null && _animationChannels is not null)
                ApplyAnimationPose();
        }
    }
    public string AnimationStatus
    {
        get => _animationStatus;
        private set
        {
            if (_animationStatus == value) return;
            _animationStatus = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasAnimationStatus));
        }
    }
    public bool HasAnimationStatus => !string.IsNullOrWhiteSpace(_animationStatus);
    public ModelSurface? Surface
    {
        get => _surface;
        private set { _surface = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasSurface)); OnPropertyChanged(nameof(ShowsRenderedImage)); }
    }
    public bool HasSurface => _surface is not null;

    private static readonly CharacterRigChoice NoSkeleton = new("(No skeleton)", null);
    public ObservableCollection<CharacterRigChoice> SkeletonChoices { get; } = [];
    public bool HasSkeletonChoices
    {
        get => _hasSkeletonChoices;
        private set
        {
            if (_hasSkeletonChoices == value) return;
            _hasSkeletonChoices = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowSkeletonPicker));
            OnPropertyChanged(nameof(ShowRigOverrideToggle));
        }
    }
    public bool HasSelectedSkeleton => SelectedSkeleton?.Rig is not null;
    public bool HasAutomaticSkeleton => SelectedSkeleton?.AssociationKind is
        CharacterRigAssociationKind.ModelName or CharacterRigAssociationKind.KnownAlias or CharacterRigAssociationKind.InferredAlias;
    public bool ShowRigOverrideToggle => HasSkeletonChoices;
    public string SkeletonPickerToggleLabel => "Preview on rig...";
    public bool ShowSkeletonPicker => HasSkeletonChoices && IsSkeletonPickerExpanded;
    public bool IsSkeletonPickerExpanded
    {
        get => _isSkeletonPickerExpanded;
        set
        {
            if (_isSkeletonPickerExpanded == value) return;
            _isSkeletonPickerExpanded = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowSkeletonPicker));
        }
    }
    public CharacterRigChoice? SelectedSkeleton
    {
        get => _selectedSkeleton;
        set
        {
            value ??= NoSkeleton;
            if (ReferenceEquals(_selectedSkeleton, value)) return;
            _selectedSkeleton = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedSkeleton));
            OnPropertyChanged(nameof(HasAutomaticSkeleton));
            OnPropertyChanged(nameof(ShowRigOverrideToggle));
            OnPropertyChanged(nameof(SkeletonPickerToggleLabel));
            OnPropertyChanged(nameof(ShowSkeletonPicker));
            if (_baseSurface is not null)
            {
                _baseSurface = _baseSurface with { Skeleton = value.Rig, SourceSkeleton = _sourceSkeleton, PoseSkinningMatrices = null };
                if (_animationClip is not null && _animationChannels is not null)
                    ApplyAnimationPose();
                else
                    Surface = _baseSurface;
            }
            ShowSkeleton = value.Rig is not null;
            RefreshSkeletonBones(value.Rig);
            RefreshSkeletonStatus();
            RefreshAnimationStatus();
            RefreshAnimationCommands();
        }
    }
    public bool ShowSkeleton
    {
        get => _showSkeleton;
        set { if (_showSkeleton != value) { _showSkeleton = value; OnPropertyChanged(); } }
    }
    public string SkeletonStatus
    {
        get => _skeletonStatus;
        private set
        {
            if (_skeletonStatus == value) return;
            _skeletonStatus = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSkeletonStatus));
        }
    }
    public bool HasSkeletonStatus => !string.IsNullOrWhiteSpace(_skeletonStatus);

    public void ShowAudio(string name, string detail)
    {
        Clear();
        HasSelection = true;
        Kind = PreviewResultKind.Ready;
        Title = name;
        Caption = detail;
        Message = "Use Play/Pause, Stop and the seek bar. Cues may offer several clips; engine mixing, random selection and effects are not simulated.";
    }

    public void ShowBinkVideo(string name, int width, int height, double framesPerSecond, bool hasAudio, bool reachedFrameLimit)
    {
        Clear();
        HasSelection = true;
        Kind = PreviewResultKind.Ready;
        Title = name;
        Width = width;
        Height = height;
        Caption = $"Bink video · {width} × {height} · {framesPerSecond:0} fps preview";
        Hint = null;
        Message = hasAudio
            ? reachedFrameLimit
                ? "Use Play/Pause and the seek bar to control the preview. Video is sampled at 15 fps and this preview is limited to the first 80 seconds."
                : "Use Play/Pause and the seek bar to control the video and audio together. The video preview is sampled at 15 fps."
            : "Showing the first video frame. No audio track was decoded for playback controls.";
    }

    public void SetVideoFrame(byte[] imageBytes)
    {
        ArgumentNullException.ThrowIfNull(imageBytes);
        ImageBytes = imageBytes;
    }

    public void ShowSurface(ModelSurface surface, IReadOnlyList<CharacterRig>? rigs = null,
        string? modelEntryName = null, string? skeletonLoadError = null,
        IReadOnlyList<AnimationClipSummary>? animations = null, string? animationLoadError = null,
        bool verifiedOriginalSkinPalette = false, string? previewDescription = null)
    {
        Clear();
        HasSelection = true;
        Kind = PreviewResultKind.Ready;
        SurfacePart[] previewParts = SetSkeletonChoices(rigs ?? [], modelEntryName ?? surface.Name,
            surface.Parts, verifiedOriginalSkinPalette);
        if (!string.IsNullOrWhiteSpace(skeletonLoadError))
            SkeletonStatus = $"Skeleton archive could not be read: {skeletonLoadError}";
        _baseSurface = surface with { Parts = previewParts, Skeleton = SelectedSkeleton?.Rig,
            SourceSkeleton = _sourceSkeleton, PoseSkinningMatrices = null };
        Surface = _baseSurface;
        _availableAnimations = animations ?? [];
        BuildAnimationGroups();
        RefreshAnimationChoices();
        // Do not start an arbitrary animation just because a model was selected. The player
        // chooses a clip explicitly after reviewing the model in its reference pose.
        SelectedAnimation = null;
        if (!string.IsNullOrWhiteSpace(animationLoadError))
            AnimationStatus = $"Animation list could not be read: {animationLoadError}";
        else
            RefreshAnimationStatus();
        Title = surface.Name;
        Caption = $"{surface.VertexCount:N0} vertices · {surface.TriangleCount:N0} triangles · {surface.Parts.Length:N0} geometry parts";
        Hint = "Left drag: rotate · Wheel: zoom · Right/middle drag: pan · Fit: reset camera";
        int textured = surface.Parts.Count(p => p.Uvs.Length > 0 && surface.Textures.ContainsKey(p.MaterialId));
        int untextured = surface.Parts.Count(p => surface.UntexturedMaterialIds.Contains(p.MaterialId));
        int unresolved = surface.Parts.Count(p => !surface.Textures.ContainsKey(p.MaterialId) &&
            !surface.UntexturedMaterialIds.Contains(p.MaterialId));
        int helpers = surface.Parts.Count(p => surface.HiddenMaterialIds.Contains(p.MaterialId));
        Message = previewDescription ??
            ($"{textured:N0} parts have a linked base texture." +
             (untextured > 0 ? $" {untextured:N0} parts have no base texture by design." : "") +
             (unresolved > 0 ? $" {unresolved:N0} parts have an unresolved base texture." : "") +
             (helpers > 0 ? $" {helpers:N0} helper parts are hidden by default." : ""));
    }

    private SurfacePart[] SetSkeletonChoices(IReadOnlyList<CharacterRig> rigs, string modelEntryName, SurfacePart[] parts,
        bool verifiedOriginalSkinPalette)
    {
        _availableRigs = rigs;
        _modelEntryName = modelEntryName;
        int[] paletteBoneIndices = parts.SelectMany(part => part.Skinning?.BonePalette ?? [])
            .Where(index => index >= 0).Distinct().ToArray();
        CharacterRigAssociationResult associationResult =
            CharacterRigAssociationResolver.ResolveDetailed(modelEntryName, rigs, paletteBoneIndices);
        CharacterRigAssociation? association = associationResult.Association;
        // Nicole's clothing meshes can reference the player palette's joints 68/69 while
        // their authored model association is still the 68-joint NPC rig. Keep that known
        // model-name association so ResolveSkinSource can prove the player-to-NPC name map;
        // do not apply this fallback to unrelated rigs with genuinely incompatible palettes.
        string modelKey = NormalizeRigName(modelEntryName);
        if (association is null && associationResult.ResolutionMethod == "skin-palette-out-of-range" &&
            (modelKey.StartsWith("nichole", StringComparison.Ordinal) ||
             modelKey.StartsWith("nicole", StringComparison.Ordinal)))
        {
            association = CharacterRigAssociationResolver.ResolveDetailed(modelEntryName, rigs).Association;
        }
        _modelRigResolutionMethod = associationResult.ResolutionMethod;
        CharacterRig? associatedRig = association?.Rig;
        _modelSkeleton = associatedRig;
        SurfacePart[] resolvedParts = association is { SkinPaletteOffset: not 0 } paletteAssociation && associatedRig is not null
            ? ModelSkinPaletteRemapper.Apply(parts, associatedRig, paletteAssociation.SkinPaletteOffset)
            : parts;
        _sourceSkeleton = ResolveSkinSource(modelEntryName, resolvedParts, associatedRig, rigs, out _sourceRigInference);
        if (verifiedOriginalSkinPalette && associatedRig is not null)
        {
            if (ModelSkinning.FindMissingPaletteBone(resolvedParts, associatedRig) is null)
            {
                _sourceSkeleton = associatedRig;
                _sourceRigInference = $"Verified disposable retarget profile: restored original bind palette for {_sourceSkeleton.Name}.";
            }
        }
        SkeletonChoices.Clear();
        SkeletonChoices.Add(NoSkeleton);
        IsSkeletonPickerExpanded = false;

        // The archive has 268 character records. Keep the preview choices to the model's own rig
        // plus the three player rigs that have a known, useful retarget path.
        var candidates = new List<CharacterRig>();
        if (associatedRig is not null) candidates.Add(associatedRig);
        if (_sourceSkeleton is not null && !candidates.Contains(_sourceSkeleton)) candidates.Add(_sourceSkeleton);
        foreach (string name in new[] { "Harry", "nichole_AS_HARRY", "nativeathletemodel" })
        {
            CharacterRig[] matches = rigs.Where(rig => NormalizeRigName(rig.Name) == NormalizeRigName(name)).ToArray();
            if (matches.Length == 1 && !candidates.Contains(matches[0])) candidates.Add(matches[0]);
        }
        foreach (CharacterRig rig in candidates)
        {
            CharacterRigAssociationKind kind = ReferenceEquals(rig, associatedRig)
                ? association!.Kind
                : CharacterRigAssociationKind.Manual;
            string label = ReferenceEquals(rig, associatedRig)
                ? $"Original · {rig.Name} · {rig.Bones.Count} joints"
                : $"{PlayerRigLabel(rig.Name)} · {rig.Bones.Count} joints";
            SkeletonChoices.Add(new CharacterRigChoice(label, rig, kind));
        }
        HasSkeletonChoices = candidates.Count > 0;
        CharacterRig? preferred = association?.Rig;
        SelectedSkeleton = preferred is null
            ? NoSkeleton
            : SkeletonChoices.FirstOrDefault(choice => ReferenceEquals(choice.Rig, preferred)) ?? NoSkeleton;
        RefreshSkeletonStatus();
        return resolvedParts;
    }

    private void BuildAnimationGroups()
    {
        _animationsByRig = new(ReferenceEqualityComparer.Instance);
        AnimationSourceChoices.Clear();
        foreach (AnimationClipSummary animation in _availableAnimations)
        {
            CharacterRig? rig = AnimationRigAssociationResolver.Resolve(animation.Name, animation.BoneChannelCount, _availableRigs);
            if (rig is null) continue;
            if (!_animationsByRig.TryGetValue(rig, out List<AnimationClipSummary>? group))
                _animationsByRig.Add(rig, group = []);
            group.Add(animation);
        }

        _selectedAnimationSource = null;
        OnPropertyChanged(nameof(SelectedAnimationSource));
        foreach ((CharacterRig rig, List<AnimationClipSummary> clips) in _animationsByRig
                     .OrderBy(pair => pair.Key.Name, StringComparer.OrdinalIgnoreCase))
            AnimationSourceChoices.Add(new CharacterRigChoice(
                $"{rig.Name} · {clips.Count:N0} clips", rig, CharacterRigAssociationKind.Manual));

        CharacterRig? preferred = ResolveAnimationSetRig(_modelEntryName, _modelSkeleton,
            _availableRigs, _animationsByRig);
        SelectedAnimationSource = AnimationSourceChoices.FirstOrDefault(choice =>
            ReferenceEquals(choice.Rig, preferred));
        OnPropertyChanged(nameof(HasAnimationSourceChoices));
    }

    private void RefreshAnimationChoices()
    {
        AnimationChoices.Clear();
        _animationSetRig = SelectedAnimationSource?.Rig;
        if (_animationSetRig is not null && _animationsByRig.TryGetValue(_animationSetRig, out List<AnimationClipSummary>? group))
            foreach (AnimationClipSummary animation in group.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
                AnimationChoices.Add(animation);

        if (_selectedAnimation is not null && !AnimationChoices.Contains(_selectedAnimation))
            SelectedAnimation = null;
        OnPropertyChanged(nameof(HasAnimationChoices));
        RefreshAnimationStatus();
    }

    private static CharacterRig? ResolveAnimationSetRig(string modelEntryName, CharacterRig? modelRig,
        IReadOnlyList<CharacterRig> rigs, IReadOnlyDictionary<CharacterRig, List<AnimationClipSummary>> groups)
    {
        if (modelRig is null || groups.Count == 0) return null;
        if (groups.TryGetValue(modelRig, out List<AnimationClipSummary>? direct) && direct.Count > 0)
            return modelRig;

        CharacterRig? harry = rigs.SingleOrDefault(rig => NormalizeRigName(rig.Name) == "harry");
        if (harry is null || !groups.ContainsKey(harry)) return null;

        string modelKey = NormalizeRigName(modelEntryName);
        string rigKey = NormalizeRigName(modelRig.Name);
        if (modelKey.StartsWith("nicole", StringComparison.Ordinal) ||
            modelKey.StartsWith("nichole", StringComparison.Ordinal) ||
            rigKey.StartsWith("nicole", StringComparison.Ordinal) ||
            rigKey.StartsWith("nichole", StringComparison.Ordinal))
            return harry;

        // Some appearance variants use the Harry player skeleton but have their own character
        // record name. Reuse Harry's set only when at least 30 named joints agree; rigs with a
        // model-specific animation family above always keep that family's own clips.
        int sharedBones = CountSharedNamedBones(harry, modelRig);
        return sharedBones >= 30 ? harry : null;
    }

    private static int CountSharedNamedBones(CharacterRig left, CharacterRig right)
    {
        HashSet<string> leftNames = left.Bones.Select(bone => NormalizeBoneName(bone.Name))
            .Where(name => name.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
        HashSet<string> rightNames = right.Bones.Select(bone => NormalizeBoneName(bone.Name))
            .Where(name => name.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
        leftNames.IntersectWith(rightNames);
        return leftNames.Count;
    }

    private static string NormalizeBoneName(string name)
    {
        string key = new(name.Trim().TrimStart('?').Where(char.IsLetterOrDigit).ToArray());
        key = key.ToLowerInvariant();
        if (key.StartsWith("bip02", StringComparison.Ordinal)) key = "bip01" + key[5..];
        return key;
    }

    private static CharacterRig? ResolveSkinSource(string modelEntryName, SurfacePart[] parts,
        CharacterRig? associatedRig, IReadOnlyList<CharacterRig> rigs, out string inference)
    {
        inference = "";
        if (associatedRig is null) return null;

        int[] missing = parts.SelectMany(part => part.Skinning?.BonePalette ?? [])
            .Where(index => index >= associatedRig.Bones.Count)
            .Distinct()
            .Order()
            .ToArray();
        if (missing.Length == 0) return associatedRig;

        string modelKey = NormalizeRigName(modelEntryName);
        if (!modelKey.StartsWith("nichole", StringComparison.Ordinal) &&
            !modelKey.StartsWith("nicole", StringComparison.Ordinal))
            return associatedRig;

        CharacterRig[] playerCandidates = rigs
            .Where(rig => NormalizeRigName(rig.Name) == "nicholeasharry")
            .ToArray();
        if (playerCandidates.Length != 1) return associatedRig;
        CharacterRig playerRig = playerCandidates[0];

        // Nicole clothing meshes carry palette indices 68/69 although the NPC rig ends at 67.
        // Use the player rig as an inferred skin source only when each such palette index exists
        // there and its joint name uniquely matches a joint in the associated NPC rig.
        foreach (int index in missing)
        {
            if (index >= playerRig.Bones.Count) return associatedRig;
            string targetName = NormalizeRigName(playerRig.Bones[index].Name);
            if (string.IsNullOrEmpty(targetName) ||
                associatedRig.Bones.Count(bone => NormalizeRigName(bone.Name) == targetName) != 1)
                return associatedRig;
        }

        inference = $"Skin source inferred from palette joints {string.Join(", ", missing)}: " +
                    $"{associatedRig.Name} names match {playerRig.Name}.";
        return playerRig;
    }

    private void RefreshSkeletonStatus()
    {
        if (!HasSkeletonChoices)
        {
            SkeletonStatus = "No character skeleton archive was found beside this model.";
            return;
        }
        if (SelectedSkeleton?.Rig is not { } rig)
        {
            SkeletonStatus = _modelRigResolutionMethod switch
            {
                "skin-palette-out-of-range" => "Automatic rig binding was withheld: the candidate rig does not contain every joint referenced by this mesh. Choose a rig only when its model association is known.",
                "skin-palette-range-ambiguous" => "Automatic rig binding was withheld: multiple candidate rigs contain the referenced joints. Choose a rig only when its model association is known.",
                _ => "No automatic rig match. Choose a rig only if you know this model's association."
            };
            return;
        }
        string matchDescription = _modelRigResolutionMethod == "unique-skin-palette-range" &&
            SelectedSkeleton.AssociationKind != CharacterRigAssociationKind.Manual
            ? "model-name match disambiguated by compatible skin palette"
            : SelectedSkeleton.AssociationKind switch
            {
                CharacterRigAssociationKind.ModelName => "matched to the model name",
                CharacterRigAssociationKind.KnownAlias => "matched from the character archive mapping",
                CharacterRigAssociationKind.InferredAlias => "using the documented base-character rig",
                _ => "selected manually"
            };
        int? missingBone = _sourceSkeleton is null ? null : ModelSkinning.FindMissingPaletteBone(_surface?.Parts ?? [], _sourceSkeleton);
        string skinning = _sourceSkeleton is null
            ? "Skin binding is unavailable because this mesh has no confirmed source rig."
            : missingBone is int missing
                ? $"Skin retarget is paused: the mesh references bone {missing}, but {_sourceSkeleton.Name} has only {_sourceSkeleton.Bones.Count} joints. Mesh stays in its original bind shape."
                : $"{_sourceRigInference}{(_sourceRigInference.Length > 0 ? " " : "")}" +
                  $"Skin binding preview: {_sourceSkeleton.Name} → {rig.Name}.";
        SkeletonStatus = $"{skinning} Orange overlay: {rig.Name}, {rig.Bones.Count} joints · {matchDescription}.";
    }

    private void RefreshAnimationStatus()
    {
        if (AnimationChoices.Count == 0)
        {
            AnimationStatus = _availableAnimations.Count == 0
                ? "No animation clips were found."
                : _animationSetRig is null
                    ? "Choose an animation set to preview this model."
                    : $"No clips were found for {_animationSetRig.Name}.";
            return;
        }
        if (SelectedAnimation is null)
        {
            string previewTargetDescription = SelectedSkeleton?.Rig is { } targetRig
                ? $" on the {targetRig.Name} model rig"
                : " on the selected model";
            AnimationStatus = $"{AnimationChoices.Count:N0} clips found in the {_animationSetRig?.Name} animation set. Select one to load it{previewTargetDescription}.";
            return;
        }
        if (_animationLoadError is not null)
        {
            AnimationStatus = $"{SelectedAnimation.Name}: keyframes could not be decoded. {_animationLoadError}";
            return;
        }
        if (_animationClip is null || _animationChannels is null)
        {
            string source = _animationRig is null ? " Animation source rig is unresolved."
                : $" Animation source rig: {_animationRig.Name} ({_animationRig.Bones.Count} joints).";
            string previewTargetLoading = SelectedSkeleton?.Rig is { } targetRig
                ? $" Preview target rig: {targetRig.Name} ({targetRig.Bones.Count} joints)."
                : " Preview target rig: unresolved.";
            AnimationStatus = $"{SelectedAnimation.Name}: loading and decoding compressed keyframes…{source}{previewTargetLoading}";
            return;
        }

        AnimationCompressedTrack[] tracks = _animationChannels.Bones.SelectMany(bone => new[]
        {
            bone.Rotation.CompressedTrack,
            bone.Scale.CompressedTrack,
            bone.Translation.CompressedTrack
        }).Where(track => track is not null).Cast<AnimationCompressedTrack>().ToArray();
        int keyCount = tracks.Sum(track => track.KeyCount);
        long tickSpan = tracks.Select(track => track.TotalTimeTicks).DefaultIfEmpty().Max();
        double previewDuration = AnimationPoseSampler.GetPreviewDurationSeconds(_animationClip, _animationChannels);
        string duration = $" Preview length: {previewDuration:0.000} s from the clip duration field when available.";
        string rig = _animationRig is null
            ? " The animation source rig was not found."
            : _animationClip.BoneChannels.Count == _animationRig.Bones.Count
                ? $" Source rig: {_animationRig.Name} ({_animationRig.Bones.Count} joints)."
                : $" Channel mismatch: the clip has {_animationClip.BoneChannels.Count} channels, but {_animationRig.Name} has {_animationRig.Bones.Count} joints; playback is blocked.";
        string target = SelectedSkeleton?.Rig is { } selectedRig
            ? $" Preview rig: {selectedRig.Name}."
            : " No preview rig is selected.";
        string playback = CanPlayAnimation
            ? IsAnimationPlaying
                ? " Looping preview is playing; pause it to rotate or pan the model."
                : " Looping preview is ready; add overlay clips to combine motions."
            : " This clip has no moving keyframes or no compatible preview rig is selected.";
        int selectedLayers = AnimationLayers.Count(layer => layer.SelectedClip is not null);
        string layerSummary = selectedLayers == 0
            ? " No overlay clips are active."
            : $" {selectedLayers} overlay clip{(selectedLayers == 1 ? " is" : "s are")} active.";
        AnimationStatus = $"{SelectedAnimation.Name}: decoded {tracks.Length:N0} compressed tracks and {keyCount:N0} keys over {tickSpan:N0} ticks." +
                          duration + rig + target + playback + layerSummary;
    }

    public void SetDecodedAnimation(string clipName, AnimationClip clip, AnimationClipChannelData channels)
    {
        CharacterRig? rig = AnimationRigAssociationResolver.Resolve(clipName, clip.BoneChannels.Count, _availableRigs);
        string? error = rig is null
            ? "No character rig matches this animation's name."
            : clip.BoneChannels.Count != rig.Bones.Count || channels.Bones.Count != rig.Bones.Count
                ? $"The clip has {clip.BoneChannels.Count} channels, but {rig.Name} has {rig.Bones.Count} joints. Playback is blocked to avoid applying channels to the wrong joints."
                : null;
        var decoded = new DecodedAnimation(clip, channels, rig, error);
        _decodedAnimations[clipName] = decoded;
        if (string.Equals(SelectedAnimation?.Name, clipName, StringComparison.OrdinalIgnoreCase))
            SetBaseAnimation(decoded, resetPosition: true);
        foreach (PreviewAnimationLayer layer in AnimationLayers.Where(layer =>
                     string.Equals(layer.SelectedClip?.Name, clipName, StringComparison.OrdinalIgnoreCase)))
            layer.SetStatus(error ?? "Ready");
        RefreshAnimationStatus();
        RefreshAnimationCommands();
        if (_animationClip is not null && _animationChannels is not null)
            ApplyAnimationPose();
    }

    public void SetAnimationLoadError(string clipName, string error)
    {
        AnimationClipSummary? summary = _availableAnimations.FirstOrDefault(animation =>
            string.Equals(animation.Name, clipName, StringComparison.OrdinalIgnoreCase));
        CharacterRig? rig = summary is null
            ? AnimationRigAssociationResolver.Resolve(clipName, _availableRigs)
            : AnimationRigAssociationResolver.Resolve(clipName, summary.BoneChannelCount, _availableRigs);
        _decodedAnimations[clipName] = new(null, null, rig, error);
        if (string.Equals(SelectedAnimation?.Name, clipName, StringComparison.OrdinalIgnoreCase))
        {
            _animationLoadError = error;
            _animationClip = null;
            _animationChannels = null;
            ResetAnimationPlayback(clearSurface: false);
            if (_baseSurface is not null) Surface = _baseSurface;
        }
        foreach (PreviewAnimationLayer layer in AnimationLayers.Where(layer =>
                     string.Equals(layer.SelectedClip?.Name, clipName, StringComparison.OrdinalIgnoreCase)))
            layer.SetStatus($"Could not load: {error}");
        RefreshAnimationStatus();
        RefreshAnimationCommands();
    }

    private void SetBaseAnimation(DecodedAnimation decoded, bool resetPosition)
    {
        _animationClip = decoded.Clip;
        _animationChannels = decoded.Channels;
        _animationRig = decoded.Rig;
        _animationLoadError = decoded.Error;
        _animationDurationSeconds = decoded.Clip is not null && decoded.Channels is not null
            ? AnimationPoseSampler.GetPreviewDurationSeconds(decoded.Clip, decoded.Channels)
            : 0;
        if (resetPosition)
        {
            AnimationPositionSeconds = 0;
            _animationElapsedSeconds = 0;
        }
    }

    private void AddAnimationLayer()
    {
        if (!CanAddAnimationLayer) return;
        var layer = new PreviewAnimationLayer(AnimationLayers.Count + 1, AnimationChoices,
            OnAnimationLayerChanged, RemoveAnimationLayer);
        AnimationLayers.Add(layer);
        OnPropertyChanged(nameof(HasAnimationLayers));
        RefreshAnimationCommands();
        RefreshAnimationStatus();
    }

    private void RemoveAnimationLayer(PreviewAnimationLayer layer)
    {
        if (!AnimationLayers.Remove(layer)) return;
        OnPropertyChanged(nameof(HasAnimationLayers));
        if (_animationClip is not null && _animationChannels is not null)
            ApplyAnimationPose();
        RefreshAnimationStatus();
    }

    private void OnAnimationLayerChanged(PreviewAnimationLayer layer)
    {
        if (layer.SelectedClip is { } selected)
        {
            if (_decodedAnimations.TryGetValue(selected.Name, out DecodedAnimation? decoded))
                layer.SetStatus(decoded.Error ?? "Ready");
            else
            {
                layer.SetStatus("Loading…");
                AnimationSelectionRequested?.Invoke(this, selected.Name);
            }
        }
        if (_animationClip is not null && _animationChannels is not null)
            ApplyAnimationPose();
        RefreshAnimationStatus();
    }

    private void ToggleAnimationPlayback()
    {
        if (IsAnimationPlaying)
        {
            _animationTimer.Change(Timeout.Infinite, Timeout.Infinite);
            IsAnimationPlaying = false;
            RefreshAnimationStatus();
            return;
        }
        StartAnimationPlayback();
    }

    private void StartAnimationPlayback()
    {
        if (!CanPlayAnimation) return;
        if (_animationDurationSeconds <= 0) _animationDurationSeconds = 1;
        if (AnimationPositionSeconds >= _animationDurationSeconds)
            AnimationPositionSeconds = 0;
        _animationLastTimestamp = Stopwatch.GetTimestamp();
        IsAnimationPlaying = true;
        _animationTimer.Change(50, 50);
        RefreshAnimationStatus();
        ApplyAnimationPose();
    }

    private void StopAnimationPlayback()
    {
        _animationTimer.Change(Timeout.Infinite, Timeout.Infinite);
        IsAnimationPlaying = false;
        AnimationPositionSeconds = 0;
        _animationElapsedSeconds = 0;
        ApplyAnimationPose();
        RefreshAnimationStatus();
    }

    private void ResetAnimationPlayback(bool clearSurface)
    {
        _animationTimer.Change(Timeout.Infinite, Timeout.Infinite);
        IsAnimationPlaying = false;
        AnimationPositionSeconds = 0;
        _animationElapsedSeconds = 0;
        _animationDurationSeconds = 0;
        _animationLastTimestamp = 0;
        if (clearSurface) _baseSurface = null;
        OnPropertyChanged(nameof(AnimationTimeLabel));
        RefreshAnimationCommands();
    }

    private void AdvanceAnimation()
    {
        if (_disposed || !IsAnimationPlaying || _animationDurationSeconds <= 0) return;
        long now = Stopwatch.GetTimestamp();
        double elapsed = _animationLastTimestamp == 0
            ? 0
            : Stopwatch.GetElapsedTime(_animationLastTimestamp, now).TotalSeconds;
        _animationLastTimestamp = now;
        double step = Math.Clamp(elapsed, 0, .25);
        _animationElapsedSeconds += step;
        AnimationPositionSeconds = (AnimationPositionSeconds + step) % _animationDurationSeconds;
        ApplyAnimationPose();
    }

    private void ApplyAnimationPose()
    {
        if (_baseSurface is null) return;
        if (_animationClip is null || _animationChannels is null || _animationRig is null ||
            _animationLoadError is not null ||
            SelectedSkeleton?.Rig is not { } targetRig)
        {
            Surface = _baseSurface;
            return;
        }

        CharacterRig? skinSource = _sourceSkeleton is not null &&
            ModelSkinning.FindMissingPaletteBone(_baseSurface.Parts, _sourceSkeleton) is null
                ? _sourceSkeleton
                : null;
        try
        {
            double normalizedPosition = _animationDurationSeconds <= 0
                ? 0
                : AnimationPositionSeconds / _animationDurationSeconds;
            var layers = new List<AnimationPoseLayer>
            {
                new(_animationClip, _animationChannels, _animationRig, normalizedPosition)
            };
            foreach (PreviewAnimationLayer overlay in AnimationLayers)
            {
                if (overlay.SelectedClip is not { } selection ||
                    !_decodedAnimations.TryGetValue(selection.Name, out DecodedAnimation? decoded) ||
                    decoded.Clip is null || decoded.Channels is null || decoded.Rig is null || decoded.Error is not null)
                    continue;

                double duration = AnimationPoseSampler.GetPreviewDurationSeconds(decoded.Clip, decoded.Channels);
                double layerPosition = duration <= 0
                    ? 0
                    : (_animationElapsedSeconds % duration) / duration;
                layers.Add(new AnimationPoseLayer(decoded.Clip, decoded.Channels, decoded.Rig,
                    layerPosition, (float)overlay.Weight, overlay.BlendMode, overlay.OnlyAnimatedBones));
            }

            AnimationPoseSample pose = AnimationPoseSampler.SampleLayers(layers, targetRig, skinSource);
            Surface = _baseSurface with
            {
                Skeleton = pose.Rig,
                SourceSkeleton = skinSource,
                PoseSkinningMatrices = skinSource is null ? null : pose.SourceSkinningMatrices
            };
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or
                                   InvalidOperationException or OverflowException)
        {
            _animationTimer.Change(Timeout.Infinite, Timeout.Infinite);
            IsAnimationPlaying = false;
            AnimationStatus = $"{SelectedAnimation?.Name}: preview pose could not be built. {ex.Message}";
        }
    }

    private void RefreshAnimationCommands()
    {
        (AnimationPlayPauseCommand as PreviewCommand)?.RaiseCanExecuteChanged();
        (AnimationStopCommand as PreviewCommand)?.RaiseCanExecuteChanged();
        (AnimationLayerAddCommand as PreviewCommand)?.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(CanPlayAnimation));
        OnPropertyChanged(nameof(CanStopAnimation));
        OnPropertyChanged(nameof(CanAddAnimationLayer));
    }

    private static string FormatAnimationTime(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0) seconds = 0;
        int minutes = (int)(seconds / 60);
        return $"{minutes:00}:{seconds % 60:00.00}";
    }

    private sealed class PreviewCommand(Action execute, Func<bool> canExecute) : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute();
        public void Execute(object? parameter)
        {
            if (CanExecute(parameter)) execute();
        }
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private static string PlayerRigLabel(string name) => NormalizeRigName(name) switch
    {
        "nicholeasharry" => "Nicole Player",
        "nativeathletemodel" => "Native Athlete Player",
        _ => "Harry Player"
    };

    private static string NormalizeRigName(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private void RefreshSkeletonBones(CharacterRig? rig)
    {
        SkeletonBoneLabels.Clear();
        if (rig is null) return;
        var children = Enumerable.Range(0, rig.Bones.Count).ToLookup(index => rig.Bones[index].ParentIndex);
        var visited = new HashSet<int>();
        void AddBranch(int index, int depth)
        {
            if (!visited.Add(index)) return;
            CharacterBone bone = rig.Bones[index];
            string parent = bone.ParentIndex < 0 ? "root"
                : bone.ParentIndex < rig.Bones.Count ? rig.Bones[bone.ParentIndex].Name : "unresolved parent";
            string indent = new(' ', depth * 2);
            SkeletonBoneLabels.Add($"{indent}{(depth == 0 ? "" : "└─ ")}{bone.Index,3}  {bone.Name}  ← {parent}");
            foreach (int child in children[index]) AddBranch(child, depth + 1);
        }
        for (int index = 0; index < rig.Bones.Count; index++)
            if (rig.Bones[index].ParentIndex < 0 || rig.Bones[index].ParentIndex >= rig.Bones.Count)
                AddBranch(index, 0);
        // Keep malformed/cyclic components visible too, without recursing forever.
        for (int index = 0; index < rig.Bones.Count; index++) AddBranch(index, 0);
    }
    private string? _caption;
    private string? _hint;
    private PreviewRenderMode _renderMode = PreviewRenderMode.Textured;
    public PreviewRenderMode RenderMode
    {
        get => _renderMode;
        set
        {
            if (_renderMode == value) return;
            _renderMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasTexturedLightingOption));
        }
    }
    public bool HasTexturedLightingOption => RenderMode == PreviewRenderMode.Textured;
    private bool _texturedLightingEnabled = true;
    public bool TexturedLightingEnabled
    {
        get => _texturedLightingEnabled;
        set { if (_texturedLightingEnabled != value) { _texturedLightingEnabled = value; OnPropertyChanged(); } }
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
    private bool _showPartBounds;
    public bool ShowPartBounds
    {
        get => _showPartBounds;
        set { if (_showPartBounds != value) { _showPartBounds = value; OnPropertyChanged(); } }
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

    public byte[]? ImageBytes
    {
        get => _imageBytes;
        private set { if (!ReferenceEquals(_imageBytes, value)) { _imageBytes = value; RefreshHasImage(); OnPropertyChanged(); } }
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

    public bool CanFlipTexture
    {
        get => _canFlipTexture;
        private set { if (_canFlipTexture != value) { _canFlipTexture = value; OnPropertyChanged(); } }
    }

    public bool TextureFlipVertical
    {
        get => _textureFlipVertical;
        set
        {
            if (_textureFlipVertical == value) return;
            _textureFlipVertical = value;
            OnPropertyChanged();
        }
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
        bool next = _hasSelection && _imageBytes is not null;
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
        ClearSkeletonState();
        HasSelection = false;
        Kind = default;
        CanFlipTexture = false;
        TextureFlipVertical = false;
        ImageBytes = null;
        Width = null;
        Height = null;
        Detail = null;
        Rotation = null;
        Caption = null;
        Hint = null;
        Title = NothingSelectedTitle;
        Message = NothingSelectedMessage;
    }

    private void ClearSkeletonState()
    {
        ResetAnimationPlayback(clearSurface: true);
        _animationClip = null;
        _animationChannels = null;
        _animationLoadError = null;
        _animationRig = null;
        _animationSetRig = null;
        _selectedAnimationSource = null;
        _decodedAnimations.Clear();
        AnimationLayers.Clear();
        OnPropertyChanged(nameof(HasAnimationLayers));
        _modelSkeleton = null;
        _modelRigResolutionMethod = null;
        _availableRigs = [];
        _availableAnimations = [];
        _animationsByRig.Clear();
        _modelEntryName = "";
        AnimationSelectionRequested?.Invoke(this, null);
        _sourceSkeleton = null;
        _selectedSkeleton = NoSkeleton;
        OnPropertyChanged(nameof(SelectedSkeleton));
        OnPropertyChanged(nameof(HasSelectedSkeleton));
        OnPropertyChanged(nameof(HasAutomaticSkeleton));
        OnPropertyChanged(nameof(ShowRigOverrideToggle));
        OnPropertyChanged(nameof(SkeletonPickerToggleLabel));
        OnPropertyChanged(nameof(ShowSkeletonPicker));
        SkeletonChoices.Clear();
        SkeletonChoices.Add(NoSkeleton);
        SkeletonBoneLabels.Clear();
        AnimationChoices.Clear();
        AnimationSourceChoices.Clear();
        _selectedAnimation = null;
        OnPropertyChanged(nameof(SelectedAnimation));
        OnPropertyChanged(nameof(HasAnimationChoices));
        OnPropertyChanged(nameof(SelectedAnimationSource));
        OnPropertyChanged(nameof(HasAnimationSourceChoices));
        AnimationStatus = "";
        HasSkeletonChoices = false;
        ShowSkeleton = false;
        SkeletonStatus = "";
        RefreshAnimationCommands();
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
        ClearSkeletonState();
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(format);

        CanFlipTexture = result.Kind == PreviewResultKind.Ready && result.Png is not null &&
            (format.Kind is AssetKind.Texture or AssetKind.Image);
        TextureFlipVertical = CanFlipTexture && format.Kind == AssetKind.Texture;

        HasSelection = true;
        Kind = result.Kind;
        ImageBytes = result.Png;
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

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _animationTimer.Change(Timeout.Infinite, Timeout.Infinite);
        Clear();
        _animationTimer.Dispose();
    }
    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
