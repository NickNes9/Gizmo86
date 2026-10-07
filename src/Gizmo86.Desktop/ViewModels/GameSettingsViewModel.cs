using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Desktop.ViewModels;

public sealed record DisplayModeOption(DisplayModeChoice Mode, string Text, string Note);
public sealed record GameResolutionOption(int Index, string Text);
public sealed record DistanceClipRow(int Value, int Minimum, int Maximum, bool RequiresClipping);

public sealed class GraphicsOptionRow(string name, bool isOn, bool canToggle) : INotifyPropertyChanged
{
    private bool _isOn = isOn;
    public string Name { get; } = name;
    public bool CanToggle { get; } = canToggle;
    public bool IsOn
    {
        get => _isOn;
        set { if (_isOn == value) return; _isOn = value; PropertyChanged?.Invoke(this, new(nameof(IsOn))); }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Edits a pending draft. Only explicit Apply writes settings.</summary>
public sealed class GameSettingsViewModel : INotifyPropertyChanged
{
    private readonly IGameSettingsStore _store;
    private readonly Func<GameInstallLocation?> _locate;
    private readonly Func<string> _shimSourcePath;
    private readonly IGameSettingsWriter? _writer;
    private readonly Func<string> _backupDirectory;
    private GameSettingsDraft? _appliedDraft;
    private string? _appliedDirectory;
    private bool _loading, _loaded, _settingsEditable, _canChangeShim, _helperTrusted;
    private int _displayWidth, _displayHeight;
    private DisplayModeOption? _selectedMode;
    private VideoScalingMode _selectedVideoScalingMode = VideoScalingMode.Fit;
    private PresentationMode _selectedPresentation = PresentationMode.Windowed;
    private float _fovScale = 1.0f;
    private int _customWidth = 1280, _customHeight = 720, _distanceValue = 50;
    private bool _distanceClippingEnabled;
    private string _notice = "", _settingsStatus = "", _shimStatus = "", _memoryStatus = "";
    private string _bindingValues = "—", _bindingsText = "—", _undecodedText = "", _resolutionText = "—";

    public GameSettingsViewModel(IGameSettingsStore store, Func<GameInstallLocation?> locate,
        Func<string> shimSourcePath, IGameSettingsWriter? writer = null, Func<string>? backupDirectory = null)
    {
        _store = store; _locate = locate; _shimSourcePath = shimSourcePath; _writer = writer;
        _backupDirectory = backupDirectory ?? (() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86", "backup"));
        ApplySettingsCommand = new Relay(ApplySettings, () => CanApplySettings);
        RestoreDefaultsCommand = new Relay(RestoreSettings, () => CanRestoreDefaults);
        ApplyGraphicsCommand = ApplyDistanceCommand = ApplyGameResolutionCommand = ApplySettingsCommand;
        RestoreSettingsCommand = RestoreDefaultsCommand;
        ToggleMemoryCommand = new Relay(ToggleLargeAddressAware, () => CanPatchMemory);
        LaunchGameCommand = new Relay(LaunchGame, () => CanLaunchGame);
        Load();
    }

    public static GameSettingsViewModel CreateDefault()
    {
        IGameSettingsStore store = OperatingSystem.IsWindows() ? new AspyrGameSettingsStore() : new UnavailableGameSettingsStore();
        var registry = store as AspyrGameSettingsStore;
        Func<GameInstallLocation?> locate = () => OperatingSystem.IsWindows() && registry is not null ? registry.ReadInstallLocation() : null;
        IGameSettingsWriter? writer = OperatingSystem.IsWindows() && registry is not null ? new AspyrGameSettingsWriter(registry) : null;
        return new(store, locate, () => Path.Combine(AppContext.BaseDirectory, DisplayShim.PackagedShimFileName), writer);
    }

    public string Subtitle => "Display, graphics, video and controls for Pitfall";
    public ObservableCollection<GraphicsOptionRow> GraphicsOptionRows { get; } = [];
    public IEnumerable<GraphicsOptionRow> GraphicsOptionsWithoutDistance => GraphicsOptionRows;
    public bool CanToggleDistanceClipping => SettingsEditable;
    public ObservableCollection<DisplayModeOption> Modes { get; } = [];
    public ObservableCollection<GameResolutionOption> GameResolutions { get; } = [];
    public IReadOnlyList<VideoScalingMode> VideoScalingModes { get; } = Enum.GetValues<VideoScalingMode>();
    public IReadOnlyList<string> NamedOnlyOptions => GameSettingsVocabulary.GraphicsOptions
        .Where(o => o.Support == GameSettingSupport.NamedOnly).Select(o => o.Name).ToList();
    public IReadOnlyList<GameEngineActionRow> EngineActions => GameSettingsVocabulary.EngineActions
        .Select(a => new GameEngineActionRow(a.Name, a.Meaning, a.Ordinal?.ToString() ?? "")).ToList();
    public DisplayModeOption? SelectedMode
    {
        get => _selectedMode;
        set
        {
            if (!Set(ref _selectedMode, value)) return;
            OnPropertyChanged(nameof(IsCustomResolution)); OnPropertyChanged(nameof(ModeNote)); DraftChanged();
        }
    }
    public bool IsCustomResolution => SelectedMode?.Text == "Custom";
    public int CustomWidth { get => _customWidth; set { if (Set(ref _customWidth, value)) DraftChanged(); } }
    public int CustomHeight { get => _customHeight; set { if (Set(ref _customHeight, value)) DraftChanged(); } }
    public int DistanceValue
    {
        get => _distanceValue;
        set { if (Set(ref _distanceValue, value)) { OnPropertyChanged(nameof(DistanceNote)); DraftChanged(); } }
    }
    public bool DistanceClippingEnabled
    {
        get => _distanceClippingEnabled;
        set
        {
            if (!Set(ref _distanceClippingEnabled, value)) return;
            OnPropertyChanged(nameof(DistanceActive)); OnPropertyChanged(nameof(DistanceNote)); DraftChanged();
        }
    }
    public bool DistanceActive => DistanceClippingEnabled;
    public string DistanceNote => DistanceActive ? $"Far clip distance: {DistanceValue} of 100."
        : "Enable distance clipping to use this distance.";
    public PresentationMode SelectedPresentation
    {
        get => _selectedPresentation;
        set { if (Set(ref _selectedPresentation, value)) { OnPropertyChanged(nameof(IsWindowedPresentation)); OnPropertyChanged(nameof(IsBorderlessFullscreen)); DraftChanged(); } }
    }
    /// <summary>
    /// The optional view multiplier, matching what the display helper reads. One keeps the
    /// game's own field of view; the measured example is 1.2 turning 50 degrees into 58.46.
    /// </summary>
    public float FovScale
    {
        get => _fovScale;
        set
        {
            float clamped = Math.Clamp(value, DisplayShim.MinimumFovScale, DisplayShim.MaximumFovScale);
            if (Math.Abs(_fovScale - clamped) < 0.001f) return;
            _fovScale = clamped;
            OnPropertyChanged(nameof(FovNote));
            DraftChanged();
        }
    }

    public string FovNote => _fovScale <= 1.001f
        ? "The game's own field of view."
        : $"Wider view: {_fovScale:0.00}x the game's field of view (1.2 turns 50 degrees into 58.46).";

    public bool IsWindowedPresentation
    {
        get => _selectedPresentation == PresentationMode.Windowed;
        set { if (value) SelectedPresentation = PresentationMode.Windowed; }
    }
    public bool IsBorderlessFullscreen
    {
        get => _selectedPresentation == PresentationMode.BorderlessFullscreen;
        set { if (value) SelectedPresentation = PresentationMode.BorderlessFullscreen; }
    }
    public static IReadOnlyList<PresentationMode> PresentationModes { get; } =
        new[] { PresentationMode.Windowed, PresentationMode.BorderlessFullscreen };
    public VideoScalingMode SelectedVideoScalingMode
    {
        get => _selectedVideoScalingMode;
        set { if (Set(ref _selectedVideoScalingMode, value)) DraftChanged(); }
    }
    // Kept for existing callers: unified display settings always require the helper.
    public bool ModernGraphicsEnabled { get => true; set { } }
    public bool AntiAliasing { get => Flag("full screen anti-aliasing"); set => SetFlag("full screen anti-aliasing", value); }
    public bool DetailedShadows { get => Flag("Detailed Shadows"); set => SetFlag("Detailed Shadows", value); }
    public bool HiResWater { get => Flag("Enable hi-res water"); set => SetFlag("Enable hi-res water", value); }
    public GameGraphicsOptions GraphicsToggles => ReadRows();
    public GameResolutionOption? SelectedGameResolution
    {
        get => GameResolutions.FirstOrDefault(r => GameSettingsVocabulary.Resolutions[r.Index].Width == SelectedMode?.Mode.Width &&
            GameSettingsVocabulary.Resolutions[r.Index].Height == SelectedMode?.Mode.Height);
        set
        {
            if (value is null) return;
            GameResolution r = GameSettingsVocabulary.Resolutions[value.Index];
            SelectedMode = Modes.FirstOrDefault(m => m.Mode.Width == r.Width && m.Mode.Height == r.Height);
        }
    }
    public bool HasPendingChanges => _appliedDraft is null || GetDraft() != _appliedDraft ||
        !string.Equals(_locate()?.GameDirectory, _appliedDirectory, StringComparison.OrdinalIgnoreCase);
    public bool CanApplySettings => SettingsEditable && CanChangeShim && HasPendingChanges && DraftIsValid;
    public bool CanRestoreDefaults => SettingsEditable && !_loading;
    public bool CanLaunchGame => OperatingSystem.IsWindows() && _helperTrusted && _appliedDraft is not null && !HasPendingChanges && _locate()?.IsPlausible == true;
    public string LaunchHint => HasPendingChanges ? "Apply settings before launching." : "Launch with the applied settings.";
    public string ModeNote => SelectedMode?.Note ?? "";
    public bool SettingsEditable { get => _settingsEditable; private set => Set(ref _settingsEditable, value); }
    public bool CanChangeShim { get => _canChangeShim; private set => Set(ref _canChangeShim, value); }
    public string Notice { get => _notice; private set { if (Set(ref _notice, value)) OnPropertyChanged(nameof(ApplyNotice)); } }
    public string ApplyNotice => Notice;
    public string SettingsStatus { get => _settingsStatus; private set => Set(ref _settingsStatus, value); }
    public string ShimStatus { get => _shimStatus; private set => Set(ref _shimStatus, value); }
    public string MemoryStatus { get => _memoryStatus; private set => Set(ref _memoryStatus, value); }
    public string BindingsText { get => _bindingsText; private set => Set(ref _bindingsText, value); }
    public string BindingValues { get => _bindingValues; private set => Set(ref _bindingValues, value); }
    public string UndecodedText { get => _undecodedText; private set => Set(ref _undecodedText, value); }
    public string ResolutionText { get => _resolutionText; private set => Set(ref _resolutionText, value); }
    public bool CanPatchMemory => _locate()?.IsPlausible == true;
    private bool DraftIsValid => SelectedMode is not null && DistanceValue is >= 1 and <= 100 &&
        (!IsCustomResolution || (CustomWidth is >= 320 and <= 16384 && CustomHeight is >= 240 and <= 16384));

    /// <summary>
    /// The keyboard page as the game currently holds it: one line per labelled slot, giving the
    /// action, the key the launcher shows for it and the registry name it lives in. The two
    /// unlabelled slots are kept in the list rather than filtered out, because the launcher
    /// still writes them and an empty slot is not the same thing as a slot that does not exist.
    /// </summary>
    private string DescribeBindings(GameSettingsSnapshot snapshot)
    {
        IReadOnlyList<GameControlBinding> slots = GameSettingsVocabulary.ControlBindings(gamepad: false);
        var lines = new List<string>(slots.Count);
        for (int i = 0; i < slots.Count && i < snapshot.KeyboardBindings.Count; i++)
            lines.Add(GameInputBindings.Describe(slots[i], snapshot.KeyboardBindings[i], gamepad: false));

        int gamepadCount = snapshot.GamepadBindings.Count;
        lines.Add(string.Empty);
        lines.Add(gamepadCount == 0
            ? "gamepad: no gamepad bindings found."
            : $"gamepad: the same {gamepadCount} rows in the same order; no gamepad was attached to read them back.");
        return string.Join(Environment.NewLine, lines);
    }

    public void SetDisplaySize(int width, int height)
    {
        if (_displayWidth == width && _displayHeight == height) return;
        _displayWidth = width; _displayHeight = height; RebuildModeNotes();
    }

    public void Load()
    {
        if (_loaded && HasPendingChanges) return;
        _loading = true;
        try
        {
            if (Modes.Count == 0)
            {
                foreach (DisplayModeChoice mode in DisplayModes.All)
                    Modes.Add(new(mode, mode.IsNative ? "Current desktop size" : mode.Label, ""));
                Modes.Add(new(new("Custom", 1280, 720, "custom", false), "Custom", ""));
            }
            if (GameResolutions.Count == 0)
                for (int i = 0; i < GameSettingsVocabulary.KnownResolutionCount; i++) GameResolutions.Add(new(i, GameSettingsVocabulary.Resolutions[i].Name));
            GameSettingsRead read = _store.Read();
            SettingsStatus = read.Reason;
            SettingsEditable = _writer?.SupportsCapturedRestore == true && read.Snapshot is not null;
            GameInstallLocation? location = _locate();
            CanChangeShim = location?.IsPlausible == true;
            DisplayShimStatus status = DisplayShim.Inspect(location?.GameDirectory ?? "");
            ShimStatus = status.Message;
            DisplayShimOutcome ownership = location?.IsPlausible == true
                ? OwnedDisplayPreparation.ValidateExisting(location.GameDirectory, _shimSourcePath(), _backupDirectory())
                : DisplayShimOutcome.Failed("The game was not found on this computer.");
            CanChangeShim = location?.IsPlausible == true && ownership.Success;
            _helperTrusted = status.IsInstalled && ownership.Success && location is not null &&
                DisplayShim.HasWindowedConfiguration(location.GameDirectory);
            if (!ownership.Success) { ShimStatus = ownership.Message; Notice = ownership.Message; }
            GameSettingsSnapshot? snapshot = read.Snapshot;
            foreach (GraphicsOptionRow row in GraphicsOptionRows) row.PropertyChanged -= RowChanged;
            GraphicsOptionRows.Clear();
            if (snapshot is not null)
            {
                foreach ((GameGraphicsOption option, bool enabled) in snapshot.Graphics.AsVocabulary())
                {
                    if (option.Name == "Enable distance clipping") continue;
                    var row = new GraphicsOptionRow(option.Name, enabled, option.CanToggle && SettingsEditable);
                    row.PropertyChanged += RowChanged; GraphicsOptionRows.Add(row);
                }
                _distanceClippingEnabled = snapshot.Graphics.EnableDistanceClipping;
                _distanceValue = snapshot.Distance;
                ResolutionText = snapshot.Resolution.ToString();
                BindingsText = DescribeBindings(snapshot);
                BindingValues = "";
                UndecodedText = snapshot.HasUndecodedOptionBits ? $"Unidentified graphics bits: 0x{snapshot.UndecodedOptionBits:X}" : "";
            }
            DisplayModeChoice? actual = status.IsInstalled && location is not null ? DisplayShim.ReadMode(location.GameDirectory) : null;
            if (actual is null && snapshot?.ResolutionIsKnown == true)
                actual = new(snapshot.Resolution.Name, snapshot.Resolution.Width, snapshot.Resolution.Height, "", false);
            _selectedMode = actual is null ? Modes.FirstOrDefault(m => m.Mode.Width == 1280 && m.Mode.Height == 720)
                : Modes.FirstOrDefault(m => m.Text != "Custom" && m.Mode.Width == actual.Width && m.Mode.Height == actual.Height);
            if (_selectedMode is null && actual is not null)
            {
                _customWidth = actual.Width; _customHeight = actual.Height; _selectedMode = Modes.First(m => m.Text == "Custom");
            }
            _selectedVideoScalingMode = status.IsInstalled && location is not null
                ? DisplayShim.ReadVideoScalingMode(location.GameDirectory) : VideoScalingMode.Fit;
            _selectedPresentation = status.IsInstalled && location is not null
                ? DisplayShim.ReadPresentationMode(location.GameDirectory) : PresentationMode.Windowed;
            _fovScale = status.IsInstalled && location is not null
                ? DisplayShim.ReadFovScale(location.GameDirectory) : 1.0f;
            _appliedDraft = _helperTrusted && snapshot is not null ? GetDraft() : null;
            _appliedDirectory = _appliedDraft is null ? null : location?.GameDirectory;
            RefreshMemory(); RebuildModeNotes(); _loaded = true; OnPropertyChanged("");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { Notice = $"Settings could not be read: {ex.Message}"; SettingsEditable = false; _appliedDraft = null; }
        finally { _loading = false; DraftChanged(); }
    }

    private GameSettingsDraft? GetDraft()
    {
        if (SelectedMode is null) return null;
        DisplayModeChoice mode = IsCustomResolution ? new($"{CustomWidth} x {CustomHeight}", CustomWidth, CustomHeight, "custom", false) : SelectedMode.Mode;
        return new(ReadRows(), DistanceValue, mode, SelectedVideoScalingMode, SelectedPresentation, FovScale);
    }
    private GameGraphicsOptions ReadRows() => new(Flag("full screen anti-aliasing"), Flag("Detailed Shadows"), Flag("Enable hi-res water"),
        Flag("Enable fog"), Flag("Particles"), Flag("High quality models"), DistanceClippingEnabled);
    private bool Flag(string name) => GraphicsOptionRows.FirstOrDefault(r => r.Name == name)?.IsOn == true;
    private void SetFlag(string name, bool value) { GraphicsOptionRow? row = GraphicsOptionRows.FirstOrDefault(r => r.Name == name); if (row is not null) row.IsOn = value; }
    private void RowChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(AntiAliasing)); OnPropertyChanged(nameof(DetailedShadows)); OnPropertyChanged(nameof(HiResWater)); DraftChanged();
    }
    private void DraftChanged()
    {
        if (_loading) return;
        OnPropertyChanged(nameof(HasPendingChanges)); OnPropertyChanged(nameof(CanApplySettings)); OnPropertyChanged(nameof(CanLaunchGame)); OnPropertyChanged(nameof(LaunchHint));
        ((Relay)ApplySettingsCommand).Raise(); ((Relay)LaunchGameCommand).Raise(); ((Relay)RestoreDefaultsCommand).Raise();
    }
    private void RebuildModeNotes()
    {
        DisplayModeOption? chosen = _selectedMode;
        for (int i = 0; i < Modes.Count; i++)
        {
            DisplayModeOption old = Modes[i];
            string note = old.Text == "Custom" ? "Enter width and height. Takes effect on the next launch."
                : old.Mode.IsNative ? "Uses the current desktop resolution."
                : _displayWidth > 0 && DisplayModes.ExceedsDisplay(old.Mode, _displayWidth, _displayHeight)
                    ? "Larger than the current display; the window may extend beyond its edges." : "Takes effect on the next launch.";
            Modes[i] = old with { Note = note }; if (ReferenceEquals(old, chosen)) _selectedMode = Modes[i];
        }
        OnPropertyChanged(nameof(SelectedMode)); OnPropertyChanged(nameof(ModeNote));
    }

    public void ApplySettings()
    {
        GameSettingsDraft? draft = GetDraft();
        GameInstallLocation? location = _locate();
        if (!CanApplySettings || draft is null || _writer is null || location?.IsPlausible != true)
        { Notice = "Choose valid settings and a supported game installation before applying."; return; }
        if (GameIsRunning(location.GameDirectory)) { Notice = "Close Pitfall before applying settings."; return; }
        GameSettingsWriteResult result = GameSettingsApplication.Apply(_writer, draft, location.GameDirectory, _shimSourcePath(), _backupDirectory());
        Notice = result.Message;
        _appliedDraft = result.Success ? draft : null;
        _appliedDirectory = result.Success ? location.GameDirectory : null;
        _helperTrusted = result.Success;
        if (result.Success)
        {
            ShimStatus = "Display helper prepared for the applied settings.";
            ResolutionText = draft.Resolution.IsNative ? "Current desktop size" : draft.Resolution.Label;
        }
        DraftChanged();
    }
    public void ApplyGraphicsToggles() => ApplySettings();
    public void ApplyGameResolution() => ApplySettings();
    public void ApplyDistance() => ApplySettings();
    public void RestoreSettings()
    {
        if (!CanRestoreDefaults) return;
        DistanceValue = GameSettingsDefaults.Distance;
        DistanceClippingEnabled = DistanceClippingEnabled; // unchanged: no proven default
        GameResolution r = GameSettingsVocabulary.Resolutions[GameSettingsDefaults.ResolutionIndex];
        SelectedMode = Modes.FirstOrDefault(m => m.Mode.Width == r.Width && m.Mode.Height == r.Height) ?? SelectedMode;
        SelectedVideoScalingMode = GameSettingsDefaults.VideoScaling;
        SelectedPresentation = PresentationMode.Windowed;
        Notice = $"Defaults staged: {r.Name}, distance {GameSettingsDefaults.Distance}, video {GameSettingsDefaults.VideoScaling}, windowed presentation. " +
            GameSettingsDefaults.GraphicsBoundaryText + " Apply settings to commit, or keep editing to adjust.";
        DraftChanged();
    }

    private void LaunchGame()
    {
        if (!CanLaunchGame) { Notice = LaunchHint; return; }
        GameInstallLocation? location = _locate();
        if (location?.IsPlausible != true) { Notice = "The game was not found on this computer."; return; }
        if (GameIsRunning(location.GameDirectory)) { Notice = "This game copy is already running."; return; }
        try
        {
            DisplayShimOutcome ownership = OwnedDisplayPreparation.ValidateExisting(location.GameDirectory, _shimSourcePath(), _backupDirectory());
            if (!ownership.Success || !DisplayShim.Inspect(location.GameDirectory).IsInstalled ||
                !DisplayShim.HasWindowedConfiguration(location.GameDirectory))
            {
                _helperTrusted = false; Notice = ownership.Success ? "Apply settings to prepare the display helper." : ownership.Message;
                DraftChanged(); return;
            }
            OwnedDisplayPreparation.EnsureOrdinaryPath(Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName));
            Process.Start(new ProcessStartInfo(Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName))
            { WorkingDirectory = location.GameDirectory, UseShellExecute = true });
            Notice = "Pitfall launched with the applied settings.";
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        { Notice = $"The game could not be started: {ex.Message}"; }
    }
    private static bool GameIsRunning(string directory)
    {
        string executable = Path.Combine(directory, GameInstallLocation.ExecutableName);
        foreach (Process running in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable)))
        {
            using (running)
            {
                try { if (string.Equals(running.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase)) return true; }
                catch (Win32Exception) { return true; }
                catch (InvalidOperationException) { }
            }
        }
        return false;
    }
    public void ToggleLargeAddressAware()
    {
        GameInstallLocation? location = _locate();
        if (location?.IsPlausible != true) return;
        if (GameIsRunning(location.GameDirectory)) { Notice = "Close Pitfall before changing its memory setting."; return; }
        try
        {
            OwnedDisplayPreparation.EnsureOrdinaryPath(Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName));
            LargeAddressAwareStatus status = LargeAddressAwarePatch.Inspect(location.GameDirectory);
            LargeAddressAwareResult result = status.State == LargeAddressAwareState.Applied
                ? LargeAddressAwarePatch.Restore(location.GameDirectory, _backupDirectory())
                : LargeAddressAwarePatch.Apply(location.GameDirectory, _backupDirectory());
            Notice = result.Message; RefreshMemory();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Notice = $"Memory setting could not be changed: {ex.Message}"; }
    }
    private void RefreshMemory()
    {
        GameInstallLocation? location = _locate();
        MemoryStatus = location is null ? "The game was not found on this computer." : LargeAddressAwarePatch.Inspect(location.GameDirectory).Message;
    }

    public System.Windows.Input.ICommand ApplySettingsCommand { get; }
    public System.Windows.Input.ICommand RestoreDefaultsCommand { get; }
    public System.Windows.Input.ICommand ApplyGraphicsCommand { get; }
    public System.Windows.Input.ICommand ApplyDistanceCommand { get; }
    public System.Windows.Input.ICommand ApplyGameResolutionCommand { get; }
    public System.Windows.Input.ICommand RestoreSettingsCommand { get; }
    public System.Windows.Input.ICommand ToggleMemoryCommand { get; }
    public System.Windows.Input.ICommand LaunchGameCommand { get; }
    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value; OnPropertyChanged(name); return true;
    }
    private sealed class Relay(Action action, Func<bool> canExecute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute();
        public void Execute(object? parameter) { if (canExecute()) action(); }
        public void Raise() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
public sealed class UnavailableGameSettingsStore : IGameSettingsStore
{
    public GameSettingsRead Read() => GameSettingsRead.Unsupported("This build cannot read the game's settings on this platform.");
}
