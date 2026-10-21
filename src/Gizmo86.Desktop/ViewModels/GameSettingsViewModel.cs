using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Threading;
using Gizmo86.Core.Control;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Memory;

namespace Gizmo86.Desktop.ViewModels;

public sealed record DisplayModeOption(DisplayModeChoice Mode, string Text, string Note);
public sealed record GameResolutionOption(int Index, string Text);
public sealed record DistanceClipRow(int Value, int Minimum, int Maximum, bool RequiresClipping);
public sealed record KeyboardBindingOption(int Value, string Name)
{
    public override string ToString() => Name;
}

public sealed class KeyboardBindingRow(
    int slot, string label, string registryName, IReadOnlyList<KeyboardBindingOption> options,
    int value, bool isEditable) : INotifyPropertyChanged
{
    private int _value = value;
    private KeyboardBindingOption? _selectedKey = options.FirstOrDefault(option => option.Value == value);

    public int Slot { get; } = slot;
    public string Label { get; } = label;
    public string RegistryName { get; } = registryName;
    public string SlotText { get; } = registryName;
    public IReadOnlyList<KeyboardBindingOption> Options { get; } = options;
    public bool IsEditable { get; } = isEditable;
    public int Value => _value;
    public KeyboardBindingOption? SelectedKey
    {
        get => _selectedKey;
        set
        {
            if (ReferenceEquals(_selectedKey, value)) return;
            _selectedKey = value;
            if (value is not null) _value = value.Value;
            PropertyChanged?.Invoke(this, new(nameof(SelectedKey)));
            PropertyChanged?.Invoke(this, new(nameof(Value)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class GamepadBindingRow(
    int slot, string label, string registryName, IReadOnlyList<KeyboardBindingOption> options,
    int value, bool isEditable) : INotifyPropertyChanged
{
    private int _value = value;
    private KeyboardBindingOption? _selectedButton = options.FirstOrDefault(option => option.Value == value);

    public int Slot { get; } = slot;
    public string Label { get; } = label;
    public string RegistryName { get; } = registryName;
    public string SlotText { get; } = registryName;
    public IReadOnlyList<KeyboardBindingOption> Options { get; } = options;
    public bool IsEditable { get; } = isEditable;
    public int Value => _value;
    public KeyboardBindingOption? SelectedButton
    {
        get => _selectedButton;
        set
        {
            if (ReferenceEquals(_selectedButton, value)) return;
            _selectedButton = value;
            if (value is not null) _value = value.Value;
            PropertyChanged?.Invoke(this, new(nameof(SelectedButton)));
            PropertyChanged?.Invoke(this, new(nameof(Value)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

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
    private readonly Func<GameInstallLocation?> _detectedLocate;
    private readonly Func<string> _shimSourcePath;
    private readonly IGameSettingsWriter? _writer;
    private readonly Func<string> _backupDirectory;
    private readonly Func<MemoryWatchGizmoAction, bool>? _recordGizmoAction;
    private readonly string _cheatPreferencesPath;
    private readonly string _speedrunTimerPath;
    private readonly DispatcherTimer _liveGameMonitor = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _characterMonitor = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _speedApplyTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private int? _characterMonitorProcessId;
    private string? _characterMonitorExecutablePath;
    private int? _runtimeTelemetryProcessId;
    private string? _runtimeTelemetryExecutablePath;
    private int _runtimeTelemetryGeneration;
    private bool _runtimeTelemetryReadPending, _runtimeTelemetryLastReadSucceeded;
    private uint? _currentLevelCrc;
    private DateTimeOffset? _lastRuntimeTelemetryAt;
    private PcRuntimeTelemetrySnapshot? _lastRuntimeTelemetry;
    private GameSettingsDraft? _appliedDraft;
    private string? _verifiedHelperDirectory;
    private GameSettingsDraft? _baselineDraft;
    private string? _baselineDirectory;
    private bool _loading, _loaded, _settingsEditable, _canChangeShim, _helperTrusted, _helperNeedsUpdate, _isPitfallRunning, _hasMatchingRunningGame;
    private string? _selectedInstallRoot;
    private string _gameInstallStatus = "";
    private Process? _launchedGameProcess;
    private int _displayWidth, _displayHeight;
    private DisplayModeOption? _selectedMode;
    private VideoScalingMode _selectedVideoScalingMode = VideoScalingMode.Fit;
    private PresentationMode _selectedPresentation = PresentationMode.Windowed;
    private float _fovScale = 1.0f;
    private bool _skipIntro, _showFpsCounter = GameSettingsDefaults.ShowFpsCounter;
    private bool _modernHudCorners = GameSettingsDefaults.ModernHudCorners, _hudPositionMigrationPending;
    private int _customWidth = 1280, _customHeight = 720, _distanceValue = 50;
    private bool _distanceClippingEnabled;
    private string _notice = "", _settingsStatus = "", _shimStatus = "", _memoryStatus = "";
    private string _bindingsText = "—", _undecodedText = "", _resolutionText = "—";
    private string _selectedCharacterCheat = "Pitfall Harry", _selectedSpeedCheat = "Normal (100%)";
    private int _speedPercent = 100;
    private double _stClaireMotionPercent = 100;
    private bool _bottomlessCanteenCheat, _hyperpunchCheat, _stinkBombsCheat, _pitfall1Cheat, _pitfall2Cheat, _isApplyingLiveCheats;
    private bool _isApplyingLaunchCheats, _liveCheatApplyQueued, _batchingControlCheats;
    private bool _isApplyingLiveSpeed, _liveSpeedApplyQueued, _speedSelectionPending;
    private string? _pendingSpeedPreviousChoice;
    private int? _pendingSpeedPreviousPercent;
    private bool _isCheckingSelectedCharacter;
    private int _characterMismatchSamples, _characterMismatchProcessId;
    private uint _characterMismatchActorAddress, _characterMismatchResourceAddress, _characterMismatchResourceKey;
    private string? _characterMismatchTarget;
    private int _lastCharacterRestoreProcessId;
    private uint _lastCharacterRestoreActorAddress, _lastCharacterRestoreResourceAddress, _lastCharacterRestoreResourceKey;
    private string? _lastCharacterRestoreTarget;
    private DateTime _nextCharacterRestoreUtc;
    private int _healthCurrent = 10, _healthMaximum = 10, _canteenCurrent = 5, _canteenMaximum = 5;
    private bool _liveResourceAmountsLoaded, _isReadingLiveResourceAmounts, _isApplyingLiveResourceAmounts, _liveResourceApplyQueued;
    private CancellationTokenSource? _liveResourceApplyDelay;
    private bool _liveInventoryLoaded, _isReadingLiveInventory, _isChangingLiveInventoryItem;
    private string _liveInventoryStatus = "Start Pitfall and read current inventory before using add or remove.";
    private int _liveIdolCount;
    private bool _liveIdolCountLoaded, _isReadingLiveIdolCount, _isSettingLiveIdolCount;
    private string _liveIdolCountStatus = "Start Pitfall and read the idol count before editing.";
    private bool _liveMoveUnlocksLoaded, _isReadingLiveMoveUnlocks, _isChangingLiveMoveUnlock;
    private string _liveMoveUnlockStatus = "Start Pitfall and read the player ability flags before changing them.";
    private bool _globalTimerEnabled, _levelSplitsEnabled, _timerWasInGameplay;
    private long _globalElapsedTicks, _lastSpeedrunTimestamp;
    private uint? _timerLevelCrc;
    private int? _timerGameProcessId;
    private uint? _pendingResumeLevelCrc;
    private int? _pendingResumeSplitVisit, _pendingResumeGameProcessId;
    private SpeedrunLevelSplit? _activeLevelSplit;
    private SpeedrunLevelSplit? _suspendedLevelSplit;
    private uint? _suspendedLevelCrc;
    private int? _suspendedGameProcessId;
    private long _suspendedAtTimestamp;
    private string _speedrunTimerStatus = "Timers are off. Enable either timer to begin recording loaded gameplay.";
    private string? _speedrunTimerSaveError;
    private string _cheatPreferencesStatus = "Cheat selections are saved automatically.";
    private string _liveCheatStatus = "Cheat selections will be applied the next time Pitfall launches through Gizmo.";
    private string _liveResourceStatus = "Start Pitfall and read the current values. Amount changes apply immediately while the game is running.";

    public GameSettingsViewModel(IGameSettingsStore store, Func<GameInstallLocation?> locate,
        Func<string> shimSourcePath, IGameSettingsWriter? writer = null, Func<string>? backupDirectory = null,
        Func<MemoryWatchGizmoAction, bool>? recordGizmoAction = null)
    {
        _store = store; _detectedLocate = locate; _selectedInstallRoot = GameInstallPreferenceStore.Load();
        _shimSourcePath = shimSourcePath; _writer = writer;
        _recordGizmoAction = recordGizmoAction;
        _backupDirectory = backupDirectory ?? (() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86", "backup"));
        _cheatPreferencesPath = ResolveCheatPreferencesPath();
        _speedrunTimerPath = Path.Combine(Path.GetDirectoryName(_cheatPreferencesPath)!, "speedrun-timers.json");
        CharacterPreview = new CharacterModelPreviewViewModel();
        LoadCheatPreferences();
        LoadSpeedrunTimerState();
        ApplySettingsCommand = new Relay(ApplySettings, () => CanApplySettings);
        RestoreDefaultsCommand = new Relay(RestoreSettings, () => CanRestoreDefaults);
        ApplyGraphicsCommand = ApplyDistanceCommand = ApplyGameResolutionCommand = ApplySettingsCommand;
        RestoreSettingsCommand = RestoreDefaultsCommand;
        ToggleMemoryCommand = new Relay(ToggleLargeAddressAware, () => CanPatchMemory);
        LaunchGameCommand = new Relay(LaunchGame, () => CanRunLaunchAction);
        ReadLiveResourceAmountsCommand = new Relay(ReadLiveResourceAmounts, () => CanReadLiveResourceAmounts);
        ReadLiveInventoryCommand = new Relay(ReadLiveInventory, () => CanReadLiveInventory);
        ReadLiveIdolCountCommand = new Relay(ReadLiveIdolCount, () => CanReadLiveIdolCount);
        SetLiveIdolCountCommand = new Relay(() => _ = SetLiveIdolCountAsync(), () => CanSetLiveIdolCount);
        ReadLiveMoveUnlocksCommand = new Relay(ReadLiveMoveUnlocks, () => CanReadLiveMoveUnlocks);
        ApplyCharacterModelCommand = new Relay(() => _ = ApplyLiveCheatsAsync(), () => CanApplyCharacterModel);
        ClearGlobalTimerCommand = new Relay(ClearGlobalTimer, () => true);
        ClearLevelSplitsCommand = new Relay(ClearLevelSplits, () => true);
        foreach (PcLiveInventoryItem item in PcLiveResourceAmountService.InventoryItems)
        {
            var row = new LiveInventoryItemRow(item.Id, item.Name);
            row.AddCommand = new Relay(() => _ = ChangeLiveInventoryItemAsync(row, true),
                () => CanChangeLiveInventory && row.Owned != true);
            row.RemoveCommand = new Relay(() => _ = ChangeLiveInventoryItemAsync(row, false),
                () => CanChangeLiveInventory && row.Owned != false);
            LiveInventoryItems.Add(row);
        }
        foreach (PcLiveMoveUnlock move in PcLiveResourceAmountService.MoveUnlocks)
        {
            var row = new LiveMoveUnlockRow(move.Id, move.Name,
                (item, unlocked) => { _ = SetLiveMoveUnlockAsync(item, unlocked); });
            LiveMoveUnlocks.Add(row);
        }
        _liveGameMonitor.Tick += (_, _) =>
        {
            RefreshLiveCheatAvailability();
            RefreshSpeedrunTimers();
        };
        _speedApplyTimer.Tick += (_, _) =>
        {
            _speedApplyTimer.Stop();
            ApplySettledSpeedSelection();
        };
        _characterMonitor.Tick += (_, _) =>
        {
            if (_characterMonitorProcessId is int processId && _characterMonitorExecutablePath is string executablePath)
                _ = MonitorSelectedCharacterAsync(processId, executablePath);
        };
        Load();
        _ = CharacterPreview.LoadAsync(SelectedCharacterCheat, GameDataDirectory);
        RefreshLiveCheatAvailability();
        _liveGameMonitor.Start();
        _characterMonitor.Start();
    }

    public static GameSettingsViewModel CreateDefault(Func<MemoryWatchGizmoAction, bool>? recordGizmoAction = null)
    {
        IGameSettingsStore store = OperatingSystem.IsWindows() ? new AspyrGameSettingsStore() : new UnavailableGameSettingsStore();
        var registry = store as AspyrGameSettingsStore;
        Func<GameInstallLocation?> locate = () => OperatingSystem.IsWindows() && registry is not null ? registry.ReadInstallLocation() : null;
        IGameSettingsWriter? writer = OperatingSystem.IsWindows() && registry is not null ? new AspyrGameSettingsWriter(registry) : null;
        return new(store, locate, () => Path.Combine(AppContext.BaseDirectory, DisplayShim.PackagedShimFileName),
            writer, recordGizmoAction: recordGizmoAction);
    }

    public string Subtitle => "Display, graphics, video and controls for Pitfall";
    public string GameInstallExecutablePath
    {
        get
        {
            GameInstallLocation? location = LocateGameInstall();
            if (location?.IsPlausible == true)
                return Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName);
            return _selectedInstallRoot is null
                ? "No Pitfall installation was detected. Choose the folder containing Game, or Game itself."
                : $"{_selectedInstallRoot} — game executable not found";
        }
    }
    public string? GameDataDirectory
    {
        get
        {
            GameInstallLocation? location = LocateGameInstall();
            if (location?.IsPlausible != true) return null;
            string dataDirectory = Path.Combine(location.GameDirectory, "data");
            return Directory.Exists(dataDirectory) ? dataDirectory : null;
        }
    }
    public CharacterModelPreviewViewModel CharacterPreview { get; }
    public string GameInstallStatusText
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_gameInstallStatus)) return _gameInstallStatus;
            if (_selectedInstallRoot is not null)
                return LocateGameInstall()?.IsPlausible == true
                    ? "Using the selected installation. Gizmo will launch this copy."
                    : "The saved folder is unavailable. Choose another folder or use the detected installation.";
            return LocateGameInstall()?.IsPlausible == true
                ? "Using the installation recorded by Pitfall in Windows."
                : "No valid installation is recorded. Choose the folder containing Game, or Game itself.";
        }
    }
    public bool CanChangeGameInstall => !_isPitfallRunning && !_hasMatchingRunningGame;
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
    public bool SkipIntro
    {
        get => _skipIntro;
        set { if (Set(ref _skipIntro, value)) DraftChanged(); }
    }
    public bool ShowFpsCounter
    {
        get => _showFpsCounter;
        set { if (Set(ref _showFpsCounter, value)) DraftChanged(); }
    }
    public bool ModernHudCorners
    {
        get => _modernHudCorners;
        set { if (Set(ref _modernHudCorners, value)) DraftChanged(); }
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
    private bool HasUnappliedDraftChanges => _baselineDraft is null || !DraftsEqual(GetDraft(), _baselineDraft) ||
        !string.Equals(LocateGameInstall()?.GameDirectory, _baselineDirectory, StringComparison.OrdinalIgnoreCase);
    public bool HasPendingChanges => _hudPositionMigrationPending || HasUnappliedDraftChanges;
    private bool HelperPreparationRequired => _helperNeedsUpdate || !_helperTrusted || _hudPositionMigrationPending ||
        !string.Equals(LocateGameInstall()?.GameDirectory, _verifiedHelperDirectory, StringComparison.OrdinalIgnoreCase);
    public bool CanApplySettings => SettingsEditable && CanChangeShim && (HasPendingChanges || HelperPreparationRequired) && DraftIsValid;
    public bool CanRestoreDefaults => SettingsEditable && !_loading;
    public bool CanLaunchGame
    {
        get
        {
            GameInstallLocation? location = LocateGameInstall();
            if (!OperatingSystem.IsWindows() || HasUnappliedDraftChanges || location?.IsPlausible != true ||
                !string.Equals(location.GameDirectory, _baselineDirectory, StringComparison.OrdinalIgnoreCase))
                return false;

            bool appliedHelperMatches = _helperTrusted &&
                string.Equals(location.GameDirectory, _verifiedHelperDirectory, StringComparison.OrdinalIgnoreCase);
            return (appliedHelperMatches && !_helperNeedsUpdate && !_hudPositionMigrationPending) ||
                (HelperPreparationRequired && CanApplySettings);
        }
    }
    public bool IsPitfallRunning
    {
        get => _isPitfallRunning;
        private set
        {
            if (!Set(ref _isPitfallRunning, value)) return;
            OnPropertyChanged(nameof(CanChangeGameInstall));
            OnPropertyChanged(nameof(CanRunLaunchAction));
            OnPropertyChanged(nameof(LaunchButtonText));
            OnPropertyChanged(nameof(LaunchHint));
            ((Relay)LaunchGameCommand).Raise();
            ((Relay)ApplyCharacterModelCommand).Raise();
        }
    }
    public bool CanRunLaunchAction => IsPitfallRunning || _hasMatchingRunningGame || CanLaunchGame;
    public bool CanApplyCharacterModel => IsPitfallRunning || _hasMatchingRunningGame;
    public string LaunchButtonText => IsPitfallRunning || _hasMatchingRunningGame ? "Exit Pitfall" : "Launch Pitfall";
    public string LaunchHint => IsPitfallRunning || _hasMatchingRunningGame
        ? "Pitfall is running. Exit Pitfall immediately ends the process and releases mouse capture."
        : HasUnappliedDraftChanges && LocateGameInstall()?.IsPlausible == true
        ? "Apply settings before launching."
        : HelperPreparationRequired ? "Launch will prepare Gizmo's windowed helper using the current settings."
        : SelectedLaunchCheatCount > 0 ? "Launch Pitfall with the saved cheat selection."
        : _helperTrusted ? "Launch with the applied settings."
        : "Choose a supported PC game installation.";
    public string ModeNote => SelectedMode?.Note ?? "";
    public bool SettingsEditable { get => _settingsEditable; private set => Set(ref _settingsEditable, value); }
    public bool CanChangeShim { get => _canChangeShim; private set => Set(ref _canChangeShim, value); }
    public string Notice { get => _notice; private set { if (Set(ref _notice, value)) OnPropertyChanged(nameof(ApplyNotice)); } }
    public string ApplyNotice => Notice;
    public string SettingsStatus { get => _settingsStatus; private set => Set(ref _settingsStatus, value); }
    public string ShimStatus { get => _shimStatus; private set => Set(ref _shimStatus, value); }
    public string MemoryStatus { get => _memoryStatus; private set => Set(ref _memoryStatus, value); }
    public string CheatPreferencesStatus { get => _cheatPreferencesStatus; private set => Set(ref _cheatPreferencesStatus, value); }
    public string LiveCheatStatus { get => _liveCheatStatus; private set => Set(ref _liveCheatStatus, value); }
    public string? CurrentLevel => _currentLevelCrc is uint crc ? $"0x{crc:X8}" : null;
    public string CurrentLevelName => _currentLevelCrc is uint crc ? PcLevelNames.Resolve(crc) : "Waiting for a loaded level";
    public uint? CurrentLevelCrc => _currentLevelCrc;
    public bool CurrentLevelIsFresh => _lastRuntimeTelemetryAt is DateTimeOffset sampled &&
        _runtimeTelemetryLastReadSucceeded && DateTimeOffset.UtcNow - sampled < TimeSpan.FromSeconds(3);
    public bool GlobalTimerEnabled
    {
        get => _globalTimerEnabled;
        set
        {
            if (_globalTimerEnabled == value) return;
            RefreshSpeedrunTimers();
            if (!Set(ref _globalTimerEnabled, value)) return;
            RefreshSpeedrunTimers(accrue: false);
            SaveSpeedrunTimerState();
            OnPropertyChanged(nameof(GlobalTimerStateText));
        }
    }
    public bool LevelSplitsEnabled
    {
        get => _levelSplitsEnabled;
        set
        {
            if (_levelSplitsEnabled == value) return;
            RefreshSpeedrunTimers();
            if (!Set(ref _levelSplitsEnabled, value)) return;
            if (!value) ClearSuspendedSplit();
            RefreshSpeedrunTimers(accrue: false);
            SaveSpeedrunTimerState();
            OnPropertyChanged(nameof(LevelSplitsStateText));
        }
    }
    public long GlobalElapsedTicks => _globalElapsedTicks;
    public string GlobalElapsedText => SpeedrunLevelSplit.Format(_globalElapsedTicks);
    public string GlobalTimerStateText => !_globalTimerEnabled ? "Off" : _timerWasInGameplay ? "Running" : "Waiting for gameplay";
    public string LevelSplitsStateText => !_levelSplitsEnabled ? "Off" : _activeLevelSplit is not null ? "Current visit running" : "Waiting for gameplay";
    public string SpeedrunTimerStatus { get => _speedrunTimerStatus; private set => Set(ref _speedrunTimerStatus, value); }
    public ObservableCollection<SpeedrunLevelSplit> LevelSplits { get; } = [];
    public bool HasLevelSplits => LevelSplits.Count > 0;
    public bool NoLevelSplits => LevelSplits.Count == 0;
    public System.Windows.Input.ICommand ClearGlobalTimerCommand { get; }
    public System.Windows.Input.ICommand ClearLevelSplitsCommand { get; }
    public float? HarryX => _lastRuntimeTelemetry?.HarryX;
    public float? HarryY => _lastRuntimeTelemetry?.HarryY;
    public float? HarryZ => _lastRuntimeTelemetry?.HarryZ;
    public event Action<string?, string>? CurrentLevelChanged;
    public bool IsApplyingLiveCheats
    {
        get => _isApplyingLiveCheats;
        private set => Set(ref _isApplyingLiveCheats, value);
    }
    public decimal? HealthCurrent
    {
        get => _healthCurrent;
        set
        {
            if (value is not decimal amount) return;
            int next = (int)Math.Clamp(decimal.Truncate(amount), 0, _healthMaximum);
            if (Set(ref _healthCurrent, next)) QueueLiveResourceAmountApply();
        }
    }
    public decimal? HealthMaximum
    {
        get => _healthMaximum;
        set
        {
            if (value is not decimal amount) return;
            int next = (int)Math.Clamp(decimal.Truncate(amount), 1, 10);
            if (!Set(ref _healthMaximum, next)) return;
            if (_healthCurrent > next) { _healthCurrent = next; OnPropertyChanged(nameof(HealthCurrent)); }
            QueueLiveResourceAmountApply();
        }
    }
    public decimal? CanteenCurrent
    {
        get => _canteenCurrent;
        set
        {
            if (value is not decimal amount) return;
            int next = (int)Math.Clamp(decimal.Truncate(amount), 0, _canteenMaximum);
            if (Set(ref _canteenCurrent, next)) QueueLiveResourceAmountApply();
        }
    }
    public decimal? CanteenMaximum
    {
        get => _canteenMaximum;
        set
        {
            if (value is not decimal amount) return;
            int next = (int)Math.Clamp(decimal.Truncate(amount), 1, 10);
            if (!Set(ref _canteenMaximum, next)) return;
            if (_canteenCurrent > next) { _canteenCurrent = next; OnPropertyChanged(nameof(CanteenCurrent)); }
            QueueLiveResourceAmountApply();
        }
    }
    public string LiveResourceStatus { get => _liveResourceStatus; private set => Set(ref _liveResourceStatus, value); }
    public bool CanReadLiveResourceAmounts => _hasMatchingRunningGame && !_isReadingLiveResourceAmounts;
    public bool CanEditLiveResourceAmounts => _hasMatchingRunningGame && _liveResourceAmountsLoaded;
    public decimal? LiveIdolCount
    {
        get => _liveIdolCount;
        set
        {
            if (value is not decimal amount) return;
            Set(ref _liveIdolCount, (int)Math.Clamp(decimal.Truncate(amount), 0, byte.MaxValue));
            OnPropertyChanged(nameof(CanSetLiveIdolCount));
            ((Relay)SetLiveIdolCountCommand).Raise();
        }
    }
    public string LiveIdolCountStatus { get => _liveIdolCountStatus; private set => Set(ref _liveIdolCountStatus, value); }
    public bool CanReadLiveIdolCount => _hasMatchingRunningGame && !_isReadingLiveIdolCount && !_isSettingLiveIdolCount;
    public bool CanEditLiveIdolCount => _hasMatchingRunningGame && _liveIdolCountLoaded && !_isReadingLiveIdolCount && !_isSettingLiveIdolCount;
    public bool CanSetLiveIdolCount => CanEditLiveIdolCount;
    public ObservableCollection<LiveInventoryItemRow> LiveInventoryItems { get; } = [];
    public string LiveInventoryStatus { get => _liveInventoryStatus; private set => Set(ref _liveInventoryStatus, value); }
    public bool CanReadLiveInventory => _hasMatchingRunningGame && !_isReadingLiveInventory && !_isChangingLiveInventoryItem;
    public bool CanChangeLiveInventory => _hasMatchingRunningGame && _liveInventoryLoaded &&
        !_isReadingLiveInventory && !_isChangingLiveInventoryItem;
    public ObservableCollection<LiveMoveUnlockRow> LiveMoveUnlocks { get; } = [];
    public string LiveMoveUnlockStatus { get => _liveMoveUnlockStatus; private set => Set(ref _liveMoveUnlockStatus, value); }
    public bool CanReadLiveMoveUnlocks => _hasMatchingRunningGame &&
        !_isReadingLiveMoveUnlocks && !_isChangingLiveMoveUnlock;
    public bool CanChangeLiveMoveUnlocks => _hasMatchingRunningGame && _liveMoveUnlocksLoaded &&
        !_isReadingLiveMoveUnlocks && !_isChangingLiveMoveUnlock;
    public string BindingsText { get => _bindingsText; private set => Set(ref _bindingsText, value); }
    public ObservableCollection<KeyboardBindingRow> KeyboardBindingRows { get; } = [];
    public ObservableCollection<GamepadBindingRow> GamepadBindingRows { get; } = [];
    public string UndecodedText { get => _undecodedText; private set => Set(ref _undecodedText, value); }
    public string ResolutionText { get => _resolutionText; private set => Set(ref _resolutionText, value); }
    public IReadOnlyList<string> CharacterCheatOptions { get; } =
    [
        "Pitfall Harry", "Nicole", "Old School Harry", "Native Athlete", "Harry Snow Gear",
        "Harry Super (invisible; resource issue)",
        "Nicole Stage 1 (retarget test)", "Nicole Stage 2 (retarget test)", "Nicole Stage 3 (retarget test)",
        "Nicole Stage 5 (retarget test)", "Nicole Stage 6 (retarget test)", "Nicole Snow Gear (retarget test)",
        "Leech (retarget test)", "Mole (retarget test)", "Native Chief (retarget test)", "Pusca (retarget test)",
        "Renegade Native (retarget test)", "Shaman (retarget test)", "Spinja (retarget test)",
        "Henchman (retarget test)", "Explorer 1 (retarget test)", "Explorer 2 (retarget test)",
        "Explorer 3 (retarget test)", "Bush Ninja (retarget test)", "Renegade Bush Ninja (retarget test)",
        "StClaire (retarget test)", "Generic Native (retarget test)", "Bittenbinder (retarget test)",
        "Graham (retarget test)", "Micah (Nicole player path; retarget test)", "Kevin McCallister - Dead Model (static; no rig)",
        "SnowBowler (model import needed)"
    ];
    private static readonly IReadOnlyDictionary<string, string> CharacterChoiceLabelMigrations = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Harry Snow Gear (experimental)"] = "Harry Snow Gear",
        ["Harry Super (failed: invisible; retarget needed)"] = "Harry Super (invisible; resource issue)",
        ["Nicole Stage 1 (failed: broken mesh; retarget needed)"] = "Nicole Stage 1 (retarget test)",
        ["Nicole Stage 2 (failed: broken mesh; retarget needed)"] = "Nicole Stage 2 (retarget test)",
        ["Nicole Stage 3 (failed: broken mesh; retarget needed)"] = "Nicole Stage 3 (retarget test)",
        ["Nicole Stage 5 (failed: broken mesh; retarget needed)"] = "Nicole Stage 5 (retarget test)",
        ["Nicole Stage 6 (failed: broken mesh; retarget needed)"] = "Nicole Stage 6 (retarget test)",
        ["Nicole Snow Gear (failed: broken mesh; retarget needed)"] = "Nicole Snow Gear (retarget test)",
        ["Leech (failed: broken mesh; retarget needed)"] = "Leech (retarget test)",
        ["Mole (failed: broken mesh; retarget needed)"] = "Mole (retarget test)",
        ["Native Chief (failed: broken mesh; retarget needed)"] = "Native Chief (retarget test)",
        ["Pusca (failed: broken mesh; retarget needed)"] = "Pusca (retarget test)",
        ["Renegade Native (failed: broken mesh; retarget needed)"] = "Renegade Native (retarget test)",
        ["Shaman (failed: broken mesh; retarget needed)"] = "Shaman (retarget test)",
        ["Spinja (failed: broken mesh; retarget needed)"] = "Spinja (retarget test)",
        ["Henchman (failed: broken mesh; retarget needed)"] = "Henchman (retarget test)",
        ["Explorer 1 (failed: broken mesh; retarget needed)"] = "Explorer 1 (retarget test)",
        ["Explorer 2 (failed: broken mesh; retarget needed)"] = "Explorer 2 (retarget test)",
        ["Explorer 3 (failed: broken mesh; retarget needed)"] = "Explorer 3 (retarget test)",
        ["Bush Ninja (failed: broken mesh; retarget needed)"] = "Bush Ninja (retarget test)",
        ["Renegade Bush Ninja (failed: broken mesh; retarget needed)"] = "Renegade Bush Ninja (retarget test)",
        ["StClaire (untested)"] = "StClaire (retarget test)",
        ["Generic Native (untested)"] = "Generic Native (retarget test)",
        ["Bittenbinder (untested)"] = "Bittenbinder (retarget test)",
        ["Graham (untested)"] = "Graham (retarget test)",
        ["Micah (untested)"] = "Micah (Nicole player path; retarget test)",
        ["Micah (retarget test)"] = "Micah (Nicole player path; retarget test)",
        ["Kevin McCallister - Dead Model (untested)"] = "Kevin McCallister - Dead Model (static; no rig)"
    };
    public IReadOnlyList<string> SpeedCheatOptions { get; } =
        ["Super Slow Motion (33%)", "Slow Motion (50%)", "Normal (100%)", "Fast Motion (150%)", "Custom"];

    private const int MinimumSpeedPercent = 10;
    private const int MaximumSpeedPercent = 700;

    private static string NormalizeSpeedChoice(string? value) => value?.Trim() switch
    {
        "Global Super Slow Motion" or "Super Slow Motion (33%)" => "Super Slow Motion (33%)",
        "Global Slow Motion" or "Slow Motion (50%)" => "Slow Motion (50%)",
        "None" or "Normal" or "Normal (100%)" => "Normal (100%)",
        "Global Fast Motion" or "Fast Motion (150%)" => "Fast Motion (150%)",
        "Custom" => "Custom",
        _ => "Normal (100%)"
    };

    private static int? PresetSpeedPercent(string choice) => choice switch
    {
        "Super Slow Motion (33%)" => 33,
        "Slow Motion (50%)" => 50,
        "Normal (100%)" => 100,
        "Fast Motion (150%)" => 150,
        _ => null
    };

    private static string SpeedChoiceForPercent(int percent) => percent switch
    {
        33 => "Super Slow Motion (33%)",
        50 => "Slow Motion (50%)",
        100 => "Normal (100%)",
        150 => "Fast Motion (150%)",
        _ => "Custom"
    };

    private static bool IsKnownSpeedChoice(string choice) =>
        choice is "None" or "Normal" or "Normal (100%)" or "Custom" or
            "Global Slow Motion" or "Slow Motion (50%)" or
            "Global Super Slow Motion" or "Super Slow Motion (33%)" or
            "Global Fast Motion" or "Fast Motion (150%)";
    public string SelectedCharacterCheat
    {
        get => _selectedCharacterCheat;
        set
        {
            string choice = CharacterCheatOptions.Contains(value) ? value : "Pitfall Harry";
            string previous = _selectedCharacterCheat;
            if (!Set(ref _selectedCharacterCheat, choice)) return;
            RecordGizmoAction("launch_cheat_selection", "changed", CheatSelectionOutcome(), Guid.NewGuid().ToString("N"),
                CurrentExecutablePath(), null, new { field = "character", previousValue = previous,
                    selectedValue = choice, selection = CreateLaunchCheatSelection() });
            SaveCheatPreferences();
            LaunchCheatSelectionChanged();
            _ = CharacterPreview.LoadAsync(choice, GameDataDirectory);
        }
    }
    public string SelectedSpeedCheat
    {
        get => _selectedSpeedCheat;
        set
        {
            string choice = NormalizeSpeedChoice(value);
            string previous = _selectedSpeedCheat;
            int previousPercent = _speedPercent;
            bool modeChanged = Set(ref _selectedSpeedCheat, choice);
            int? presetPercent = PresetSpeedPercent(choice);
            bool percentChanged = presetPercent is int percent && Set(ref _speedPercent, percent);
            if (!modeChanged && !percentChanged) return;
            OnPropertyChanged(nameof(SpeedPercent));
            OnPropertyChanged(nameof(SelectedLaunchCheatCount));
            OnPropertyChanged(nameof(LaunchHint));
            QueueSettledSpeedApply(previous, previousPercent);
        }
    }
    public int SpeedPercent
    {
        get => _speedPercent;
        set
        {
            int choice = Math.Clamp(value, MinimumSpeedPercent, MaximumSpeedPercent);
            string previousChoice = _selectedSpeedCheat;
            int previousPercent = _speedPercent;
            string speedChoice = SpeedChoiceForPercent(choice);
            bool percentChanged = Set(ref _speedPercent, choice);
            bool modeChanged = Set(ref _selectedSpeedCheat, speedChoice, nameof(SelectedSpeedCheat));
            if (!percentChanged && !modeChanged) return;
            OnPropertyChanged(nameof(SelectedLaunchCheatCount));
            OnPropertyChanged(nameof(LaunchHint));
            QueueSettledSpeedApply(previousChoice, previousPercent);
        }
    }
    public double StClaireMotionPercent
    {
        get => _stClaireMotionPercent;
        set
        {
            double choice = Math.Clamp(Math.Round(value / 5.0) * 5.0, 0.0, 100.0);
            int previous = (int)_stClaireMotionPercent;
            if (!Set(ref _stClaireMotionPercent, choice)) return;
            RecordGizmoAction("launch_cheat_selection", "changed", CheatSelectionOutcome(),
                Guid.NewGuid().ToString("N"), CurrentExecutablePath(), null,
                new { field = "StClaireMotionPercent", previousValue = previous,
                    selectedValue = (int)choice, selection = CreateLaunchCheatSelection() });
            SaveCheatPreferences();
            LaunchCheatSelectionChanged();
        }
    }
    public bool BottomlessCanteenCheat { get => _bottomlessCanteenCheat; set => SetLaunchCheat(ref _bottomlessCanteenCheat, value); }
    public bool HyperpunchCheat { get => _hyperpunchCheat; set => SetLaunchCheat(ref _hyperpunchCheat, value); }
    public bool StinkBombsCheat { get => _stinkBombsCheat; set => SetLaunchCheat(ref _stinkBombsCheat, value); }
    public bool Pitfall1Cheat { get => _pitfall1Cheat; set => SetLaunchCheat(ref _pitfall1Cheat, value); }
    public bool Pitfall2Cheat { get => _pitfall2Cheat; set => SetLaunchCheat(ref _pitfall2Cheat, value); }
    public int SelectedLaunchCheatCount => CreateLaunchCheatSelection().SelectedCount;
    public System.Windows.Input.ICommand ReadLiveResourceAmountsCommand { get; }
    public System.Windows.Input.ICommand ReadLiveInventoryCommand { get; }
    public System.Windows.Input.ICommand ReadLiveIdolCountCommand { get; }
    public System.Windows.Input.ICommand SetLiveIdolCountCommand { get; }
    public System.Windows.Input.ICommand ReadLiveMoveUnlocksCommand { get; }
    public System.Windows.Input.ICommand ApplyCharacterModelCommand { get; }
    public bool CanPatchMemory => LocateGameInstall()?.IsPlausible == true;
    private bool DraftIsValid => SelectedMode is not null && DistanceValue is >= 1 and <= 100 &&
        (!IsCustomResolution || (CustomWidth is >= 320 and <= 16384 && CustomHeight is >= 240 and <= 16384));

    /// <summary>
    /// The keyboard page as the game currently holds it: one line per labelled slot, giving the
    /// action, the key the launcher shows for it and the registry name it lives in. The two
    /// unlabelled slots are kept in the list rather than filtered out, because the launcher
    /// still writes them and an empty slot is not the same thing as a slot that does not exist.
    /// </summary>
    private string DescribeGamepadBindings(GameSettingsSnapshot snapshot)
    {
        IReadOnlyList<GameControlBinding> slots = GameSettingsVocabulary.ControlBindings(gamepad: true);
        var lines = new List<string> { "Gamepad bindings are shown for reference; editing is waiting for a physical-device mapping check." };
        int gamepadCount = snapshot.GamepadBindings.Count;
        for (int i = 0; i < slots.Count && i < gamepadCount; i++)
            lines.Add(GameInputBindings.Describe(slots[i], snapshot.GamepadBindings[i], gamepad: true));
        return string.Join(Environment.NewLine, lines);
    }

    private static IReadOnlyList<KeyboardBindingOption> KeyboardOptionsFor(int currentValue)
    {
        var options = new List<KeyboardBindingOption>
        {
            new(GameInputBindings.Unbound, "Unbound"),
            new(GameInputBindings.NeverAssigned, "Not assigned"),
        };
        options.AddRange(GameInputBindings.KnownKeyboardValues
            .Select(value => new KeyboardBindingOption(value, GameInputBindings.KeyboardKeyName(value))));
        if (options.All(option => option.Value != currentValue))
            options.Add(new(currentValue, GameInputBindings.KeyboardKeyName(currentValue)));
        return options;
    }

    private static IReadOnlyList<KeyboardBindingOption> GamepadOptionsFor(int currentValue)
    {
        var options = new List<KeyboardBindingOption>
        {
            new(GameInputBindings.Unbound, "Unbound"),
        };
        options.AddRange(Enumerable.Range(0, 20).Select(value => new KeyboardBindingOption(value,
            value == GameInputBindings.NeverAssigned
                ? "A (0; existing 0 may also mean unassigned)"
                : $"{GameInputBindings.GamepadButtonName(value)} ({value})")));
        if (options.All(option => option.Value != currentValue))
            options.Add(new(currentValue, $"{GameInputBindings.GamepadButtonName(currentValue)} ({currentValue}; preserved)"));
        return options;
    }

    private void BindingChanged(object? sender, PropertyChangedEventArgs e) => DraftChanged();

    public void SetDisplaySize(int width, int height)
    {
        if (_displayWidth == width && _displayHeight == height) return;
        _displayWidth = width; _displayHeight = height; RebuildModeNotes();
    }

    private bool IsInstalledHelperOutdated(string gameDirectory)
    {
        try
        {
            string packagedPath = _shimSourcePath();
            string installedPath = DisplayShim.ShimPath(gameDirectory);
            if (!File.Exists(packagedPath) || !File.Exists(installedPath)) return true;
            using FileStream packaged = new(packagedPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using FileStream installed = new(installedPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return !CryptographicOperations.FixedTimeEquals(SHA256.HashData(packaged), SHA256.HashData(installed));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return true;
        }
    }

    private GameInstallLocation? LocateGameInstall()
    {
        if (_selectedInstallRoot is null) return _detectedLocate();
        try
        {
            // An unavailable explicit choice must not silently redirect a launch to another copy.
            return GameInstallLocation.FromRoot(_selectedInstallRoot);
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
        {
            return new GameInstallLocation(_selectedInstallRoot, _selectedInstallRoot, false);
        }
    }

    public bool SelectGameInstallFolder(string folder)
    {
        if (!CanChangeGameInstall)
        {
            _gameInstallStatus = "Close the selected Pitfall copy before changing its install folder.";
            OnPropertyChanged(nameof(GameInstallStatusText));
            return false;
        }
        if (HasPendingChanges)
        {
            _gameInstallStatus = "Apply settings or restore defaults before changing the install folder.";
            OnPropertyChanged(nameof(GameInstallStatusText));
            return false;
        }

        GameInstallLocation selected;
        try
        {
            selected = GameInstallLocation.FromRoot(folder);
        }
        catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException)
        {
            _gameInstallStatus = $"That folder could not be opened: {error.Message}";
            OnPropertyChanged(nameof(GameInstallStatusText));
            return false;
        }

        if (!selected.IsPlausible)
        {
            _gameInstallStatus = $"Pitfall was not found in “{folder}” or its Game subfolder.";
            OnPropertyChanged(nameof(GameInstallStatusText));
            return false;
        }
        if (!GameInstallPreferenceStore.Save(selected.Root))
        {
            _gameInstallStatus = "Gizmo could not save this folder choice.";
            OnPropertyChanged(nameof(GameInstallStatusText));
            return false;
        }

        _selectedInstallRoot = selected.Root;
        _gameInstallStatus = "Selected install saved. The launch button now targets this executable.";
        Load(force: true);
        OnPropertyChanged(nameof(GameInstallExecutablePath));
        OnPropertyChanged(nameof(GameDataDirectory));
        OnPropertyChanged(nameof(GameInstallStatusText));
        _ = CharacterPreview.LoadAsync(SelectedCharacterCheat, GameDataDirectory);
        RefreshLaunchAvailability();
        return true;
    }

    public void SetGameInstallStatus(string message)
    {
        _gameInstallStatus = message;
        OnPropertyChanged(nameof(GameInstallStatusText));
    }

    public bool UseDetectedGameInstall()
    {
        if (!CanChangeGameInstall)
        {
            _gameInstallStatus = "Close the selected Pitfall copy before changing its install folder.";
            OnPropertyChanged(nameof(GameInstallStatusText));
            return false;
        }
        if (HasPendingChanges)
        {
            _gameInstallStatus = "Apply settings or restore defaults before changing the install folder.";
            OnPropertyChanged(nameof(GameInstallStatusText));
            return false;
        }
        if (!GameInstallPreferenceStore.Clear())
        {
            _gameInstallStatus = "Gizmo could not clear the saved folder choice.";
            OnPropertyChanged(nameof(GameInstallStatusText));
            return false;
        }

        _selectedInstallRoot = null;
        _gameInstallStatus = "Using the installation recorded by Pitfall in Windows.";
        Load(force: true);
        OnPropertyChanged(nameof(GameInstallExecutablePath));
        OnPropertyChanged(nameof(GameDataDirectory));
        OnPropertyChanged(nameof(GameInstallStatusText));
        _ = CharacterPreview.LoadAsync(SelectedCharacterCheat, GameDataDirectory);
        RefreshLaunchAvailability();
        return true;
    }

    public void Load(bool force = false)
    {
        if (_loaded && HasPendingChanges && !force) return;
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
            GameInstallLocation? location = LocateGameInstall();
            CanChangeShim = location?.IsPlausible == true;
            DisplayShimStatus status = DisplayShim.Inspect(location?.GameDirectory ?? "");
            ShimStatus = status.Message;
            DisplayShimOutcome ownership = location?.IsPlausible == true
                ? OwnedDisplayPreparation.ValidateExisting(location.GameDirectory, _shimSourcePath(), _backupDirectory())
                : DisplayShimOutcome.Failed("The game was not found on this computer.");
            CanChangeShim = location?.IsPlausible == true && ownership.Success;
            _helperTrusted = status.IsInstalled && ownership.Success && location is not null &&
                DisplayShim.HasWindowedConfiguration(location.GameDirectory);
            _helperNeedsUpdate = CanChangeShim && location is not null &&
                (!_helperTrusted || IsInstalledHelperOutdated(location.GameDirectory));
            if (_helperNeedsUpdate)
                ShimStatus = _helperTrusted
                    ? "A newer Gizmo helper is available. Apply settings before launching Pitfall."
                    : "Apply settings to install Gizmo's windowed helper before launching Pitfall.";
            if (!ownership.Success) { ShimStatus = ownership.Message; Notice = ownership.Message; }
            GameSettingsSnapshot? snapshot = read.Snapshot;
            foreach (KeyboardBindingRow row in KeyboardBindingRows) row.PropertyChanged -= BindingChanged;
            KeyboardBindingRows.Clear();
            foreach (GamepadBindingRow row in GamepadBindingRows) row.PropertyChanged -= BindingChanged;
            GamepadBindingRows.Clear();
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
                IReadOnlyList<GameControlBinding> keyboardSlots = GameSettingsVocabulary.ControlBindings(gamepad: false);
                for (int i = 0; i < keyboardSlots.Count && i < snapshot.KeyboardBindings.Count; i++)
                {
                    GameControlBinding binding = keyboardSlots[i];
                    string label = binding.Label ?? "Unlabelled slot";
                    var row = new KeyboardBindingRow(binding.Slot, label, binding.RegistryName,
                        KeyboardOptionsFor(snapshot.KeyboardBindings[i]), snapshot.KeyboardBindings[i],
                        binding.IsLabelled && SettingsEditable);
                    row.PropertyChanged += BindingChanged;
                    KeyboardBindingRows.Add(row);
                }
                IReadOnlyList<GameControlBinding> gamepadSlots = GameSettingsVocabulary.ControlBindings(gamepad: true);
                for (int i = 0; i < gamepadSlots.Count && i < snapshot.GamepadBindings.Count; i++)
                {
                    GameControlBinding binding = gamepadSlots[i];
                    string label = binding.Label ?? "Unlabelled slot";
                    var row = new GamepadBindingRow(binding.Slot, label, binding.RegistryName,
                        GamepadOptionsFor(snapshot.GamepadBindings[i]), snapshot.GamepadBindings[i],
                        binding.IsLabelled && SettingsEditable);
                    row.PropertyChanged += BindingChanged;
                    GamepadBindingRows.Add(row);
                }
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
            _skipIntro = status.IsInstalled && location is not null && DisplayShim.ReadSkipIntro(location.GameDirectory);
            _showFpsCounter = status.IsInstalled && location is not null
                ? DisplayShim.ReadShowFpsCounter(location.GameDirectory) : GameSettingsDefaults.ShowFpsCounter;
            _modernHudCorners = status.IsInstalled && location is not null && DisplayShim.ReadModernHudCorners(location.GameDirectory);
            _hudPositionMigrationPending = status.IsInstalled && location is not null &&
                DisplayShim.NeedsHudPositionMigration(location.GameDirectory);
            _appliedDraft = _helperTrusted && snapshot is not null ? GetDraft() : null;
            _verifiedHelperDirectory = _helperTrusted ? location?.GameDirectory : null;
            _baselineDraft = GetDraft();
            _baselineDirectory = location?.GameDirectory;
            RefreshMemory(); RebuildModeNotes(); _loaded = true; OnPropertyChanged("");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Notice = $"Settings could not be read: {ex.Message}"; SettingsEditable = false;
            _appliedDraft = null; _baselineDraft = null; _baselineDirectory = null;
        }
        finally { _loading = false; DraftChanged(); }
    }

    private GameSettingsDraft? GetDraft()
    {
        if (SelectedMode is null) return null;
        DisplayModeChoice mode = IsCustomResolution ? new($"{CustomWidth} x {CustomHeight}", CustomWidth, CustomHeight, "custom", false) : SelectedMode.Mode;
        return new(ReadRows(), DistanceValue, mode, SelectedVideoScalingMode, SelectedPresentation, FovScale, SkipIntro,
            KeyboardBindingRows.Select(row => row.Value).ToArray(), ModernHudCorners, ShowFpsCounter,
            GamepadBindingRows.Select(row => row.Value).ToArray());
    }

    private static bool DraftsEqual(GameSettingsDraft? left, GameSettingsDraft? right)
    {
        if (left is null || right is null) return left is null && right is null;
        return left.Graphics == right.Graphics && left.Distance == right.Distance &&
            left.Resolution == right.Resolution && left.VideoScaling == right.VideoScaling &&
            left.Presentation == right.Presentation && left.FovScale.Equals(right.FovScale) &&
            left.SkipIntro == right.SkipIntro && left.ModernHudCorners == right.ModernHudCorners &&
            left.ShowFpsCounter == right.ShowFpsCounter &&
            (left.KeyboardBindings ?? Array.Empty<int>()).SequenceEqual(right.KeyboardBindings ?? Array.Empty<int>()) &&
            (left.GamepadBindings ?? Array.Empty<int>()).SequenceEqual(right.GamepadBindings ?? Array.Empty<int>());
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
        OnPropertyChanged(nameof(HasPendingChanges)); OnPropertyChanged(nameof(CanApplySettings)); OnPropertyChanged(nameof(CanLaunchGame)); OnPropertyChanged(nameof(CanRunLaunchAction)); OnPropertyChanged(nameof(LaunchHint));
        ((Relay)ApplySettingsCommand).Raise(); ((Relay)LaunchGameCommand).Raise(); ((Relay)RestoreDefaultsCommand).Raise();
    }
    public void RefreshLaunchAvailability()
    {
        OnPropertyChanged(nameof(CanLaunchGame));
        OnPropertyChanged(nameof(CanRunLaunchAction));
        OnPropertyChanged(nameof(LaunchHint));
        ((Relay)LaunchGameCommand).Raise();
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
        GameInstallLocation? location = LocateGameInstall();
        string? executablePath = location?.IsPlausible == true
            ? Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName)
            : null;
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("game_settings_apply", "started", "pending", correlationId,
            executablePath, null, new { requestedSettings = draft });
        if (!CanApplySettings || draft is null || _writer is null || location?.IsPlausible != true)
        {
            Notice = "Choose valid settings and a supported game installation before applying.";
            RecordGizmoAction("game_settings_apply", "completed", "rejected", correlationId,
                executablePath, null, new { message = Notice, requestedSettings = draft });
            return;
        }
        if (GameIsRunning(location.GameDirectory))
        {
            Notice = "Close Pitfall before applying settings.";
            RecordGizmoAction("game_settings_apply", "completed", "rejected", correlationId,
                executablePath, null, new { message = Notice, requestedSettings = draft });
            return;
        }
        GameSettingsWriteResult result = GameSettingsApplication.Apply(_writer, draft, location.GameDirectory,
            _shimSourcePath(), _backupDirectory());
        Notice = result.Message;
        RecordGizmoAction("game_settings_apply", "completed", result.Success ? "applied" : "failed",
            correlationId, executablePath, null, new { message = result.Message, requestedSettings = draft });
        _appliedDraft = result.Success ? draft : null;
        _verifiedHelperDirectory = result.Success ? location.GameDirectory : null;
        _helperTrusted = result.Success;
        _helperNeedsUpdate = false;
        if (result.Success)
        {
            _hudPositionMigrationPending = false;
            _baselineDraft = draft;
            _baselineDirectory = location.GameDirectory;
            ShimStatus = "Display helper prepared for the applied settings.";
            ResolutionText = draft.Resolution.IsNative ? "Current desktop size" : draft.Resolution.Label;
        }
        else
        {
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
        SkipIntro = false;
        ShowFpsCounter = GameSettingsDefaults.ShowFpsCounter;
        ModernHudCorners = GameSettingsDefaults.ModernHudCorners;
        Notice = $"Defaults staged: {r.Name}, distance {GameSettingsDefaults.Distance}, video {GameSettingsDefaults.VideoScaling}, widescreen HUD placement, windowed presentation. " +
            GameSettingsDefaults.GraphicsBoundaryText + " Apply settings to commit, or keep editing to adjust.";
        DraftChanged();
    }

    public GizmoControlResponse HandleControlRequest(GizmoControlRequest request)
    {
        switch (request.Command.Trim().ToLowerInvariant())
        {
            case "status":
                return new(true, "Gizmo control is ready.", new
                {
                    gameExecutable = GameInstallExecutablePath,
                    gameRunning = IsPitfallRunning || _hasMatchingRunningGame,
                    canLaunch = CanLaunchGame,
                    settingsPending = HasPendingChanges,
                    character = SelectedCharacterCheat,
                    speed = SelectedSpeedCheat,
                    speedPercent = SpeedPercent,
                    launchCheatCount = SelectedLaunchCheatCount,
                    liveCheatStatus = LiveCheatStatus,
                    currentLevel = CurrentLevel,
                    currentLevelName = CurrentLevelName,
                    currentLevelCrc = CurrentLevelCrc,
                    currentLevelFresh = CurrentLevelIsFresh,
                    speedrunTimers = CreateSpeedrunTimerStatus(),
                    harryX = _lastRuntimeTelemetry?.HarryX,
                    harryY = _lastRuntimeTelemetry?.HarryY,
                    harryZ = _lastRuntimeTelemetry?.HarryZ,
                    keyboardBindings = GameInputBindings.LabelledSlotValues(
                        KeyboardBindingRows.Select(row => row.Value).ToArray()),
                    gamepadBindings = GameInputBindings.LabelledSlotValues(
                        GamepadBindingRows.Select(row => row.Value).ToArray())
                });
            case "apply":
                return ApplyControlConfiguration(request.Configuration);
            case "launch":
                if (IsPitfallRunning || _hasMatchingRunningGame)
                    return new(false, "Pitfall is already running.", new { gameExecutable = GameInstallExecutablePath });
                LaunchGame();
                return IsPitfallRunning
                    ? new(true, Notice, new { gameExecutable = GameInstallExecutablePath })
                    : new(false, Notice);
            case "stop":
                ExitPitfall();
                return new(true, Notice, new { gameRunning = IsPitfallRunning || _hasMatchingRunningGame });
            case "timer":
                return HandleSpeedrunTimerRequest(request.TimerTarget, request.TimerOperation);
            default:
                return new(false, $"Unknown Gizmo control command '{request.Command}'.");
        }
    }

    public async Task<GizmoControlResponse> HandleLiveInventoryControlRequestAsync(GizmoControlRequest request)
    {
        string operation = request.InventoryOperation?.Trim().ToLowerInvariant() ?? "";
        if (operation is not ("read" or "add" or "remove"))
            return new(false, "Inventory operation must be read, add, or remove.");

        string? executablePath = CurrentExecutablePath();
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
            return new(false, "No matching Pitfall process is running.");

        string correlationId = Guid.NewGuid().ToString("N");
        if (operation == "read")
        {
            RecordGizmoAction("live_inventory_read", "started", "pending", correlationId,
                executablePath, processId, new { source = "cli" });
            PcLiveInventoryResult read = await PcLiveResourceAmountService.ReadInventoryAsync(processId.Value, executablePath);
            if (read.Success && read.OwnedItems is { } items)
            {
                foreach (LiveInventoryItemRow row in LiveInventoryItems)
                    if (items.TryGetValue(row.Id, out bool owned)) row.SetOwned(owned);
                _liveInventoryLoaded = true;
                OnPropertyChanged(nameof(CanChangeLiveInventory));
                RaiseLiveInventoryCommands();
                LiveInventoryStatus = read.Message;
            }
            RecordGizmoAction("live_inventory_read", "completed", read.Success ? "read" : "failed",
                correlationId, executablePath, processId, new { source = "cli", read.Message, read.OwnedItems });
            return new(read.Success, read.Message, new { processId, executablePath, items = read.OwnedItems });
        }

        GizmoInventoryItem? item = GizmoInventoryProtocol.FindItem(request.InventoryItemId ?? "");
        if (item is null)
            return new(false, "Use one of the supported item IDs: canteen, sling, torch, shield, gas-mask, raft, pickaxes, tnt.");

        PcLiveInventoryResult before = await PcLiveResourceAmountService.ReadInventoryAsync(processId.Value, executablePath);
        if (!before.Success || before.OwnedItems is not { } ownership || !ownership.TryGetValue(item.Id, out bool wasOwned))
            return new(false, $"Inventory was not changed because ownership could not be verified: {before.Message}");
        foreach (LiveInventoryItemRow row in LiveInventoryItems)
            if (ownership.TryGetValue(row.Id, out bool owned)) row.SetOwned(owned);
        _liveInventoryLoaded = true;
        OnPropertyChanged(nameof(CanChangeLiveInventory));
        RaiseLiveInventoryCommands();

        bool desiredOwned = operation == "add";
        RecordGizmoAction(desiredOwned ? "live_inventory_item_add" : "live_inventory_item_remove",
            "started", "pending", correlationId, executablePath, processId,
            new { source = "cli", item.Id, item.Name, wasOwned, desiredOwned });
        if (wasOwned == desiredOwned)
        {
            string alreadyMessage = desiredOwned ? $"{item.Name} is already owned." : $"{item.Name} is already removed.";
            RecordGizmoAction(desiredOwned ? "live_inventory_item_add" : "live_inventory_item_remove",
                "completed", "already_in_requested_state", correlationId, executablePath, processId,
                new { source = "cli", item.Id, item.Name, wasOwned, desiredOwned });
            return new(true, alreadyMessage, new { item.Id, item.Name, owned = wasOwned, alreadyInRequestedState = true });
        }

        PcLiveInventoryGrantResult result = await PcLiveInventoryGrantService.ApplyAsync(
            processId.Value, executablePath, _shimSourcePath(), item.Id, desiredOwned);
        if (result.Success && result.State is { } actual)
            foreach (LiveInventoryItemRow row in LiveInventoryItems)
                if (row.Id == item.Id) row.SetOwned(actual.Owned);
        LiveInventoryStatus = result.Message;
        RecordGizmoAction(desiredOwned ? "live_inventory_item_add" : "live_inventory_item_remove",
            "completed", result.Success ? "applied" : "failed", correlationId, executablePath, processId,
            new { source = "cli", item.Id, item.Name, desiredOwned, result.Message,
                actualOwned = result.State?.Owned, quickSlotMask = result.State?.QuickSlotMask,
                resultState = result.State?.Status });
        return new(result.Success, result.Message, new { item.Id, item.Name,
            owned = result.State?.Owned, quickSlotMask = result.State?.QuickSlotMask,
            resultState = result.State?.Status });
    }

    public async Task<GizmoControlResponse> HandleRuntimeTelemetryControlRequestAsync()
    {
        string? executablePath = CurrentExecutablePath();
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
            return new(false, "No matching Pitfall process is running.");

        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("runtime_telemetry_read", "started", "pending", correlationId,
            executablePath, processId, new { source = "cli" });
        PcRuntimeTelemetryResult result = await PcLaunchCheatService.ReadRuntimeTelemetryAsync(
            processId.Value, executablePath);
        PcRuntimeTelemetrySnapshot? telemetry = result.Telemetry;
        RecordGizmoAction("runtime_telemetry_read", "completed", result.Success ? "read" : "failed",
            correlationId, executablePath, processId, new { source = "cli", result.Message,
                currentLevel = telemetry?.CurrentLevel,
                currentLevelName = telemetry is null ? null : PcLevelNames.Resolve(telemetry.CurrentLevelCrc),
                currentLevelCrc = telemetry?.CurrentLevelCrc,
                harryX = telemetry?.HarryX, harryY = telemetry?.HarryY, harryZ = telemetry?.HarryZ,
                positionW = telemetry?.PositionW, activeCharacter = telemetry?.ActiveCharacter });
        return new(result.Success, result.Message, telemetry is null ? null : new
        {
            processId,
            currentLevel = telemetry.CurrentLevel,
            currentLevelName = PcLevelNames.Resolve(telemetry.CurrentLevelCrc),
            currentLevelCrc = telemetry.CurrentLevelCrc,
            levelSource = "guarded ERLevel resource CRC",
            harryPosition = new { x = telemetry.HarryX, y = telemetry.HarryY, z = telemetry.HarryZ,
                rawW = telemetry.PositionW },
            positionSource = "EIPlayer::m_positionPlayer at actor +0x320",
            positionRuntimeValidated = false,
            activeCharacter = telemetry.ActiveCharacter
        });
    }

    private GizmoControlResponse ApplyControlConfiguration(GizmoControlConfiguration? configuration)
    {
        if (configuration is null)
            return new(false, "The apply command needs a JSON configuration.");

        string? configurationError = ValidateControlConfiguration(configuration);
        if (configurationError is not null) return new(false, configurationError);

        if (!string.IsNullOrWhiteSpace(configuration.InstallRoot))
        {
            GameInstallLocation selected = GameInstallLocation.FromRoot(configuration.InstallRoot);
            if (!selected.IsPlausible)
                return new(false, $"Pitfall was not found in '{configuration.InstallRoot}' or its Game subfolder.");
            if (!string.Equals(selected.Root, _selectedInstallRoot, StringComparison.OrdinalIgnoreCase) &&
                !SelectGameInstallFolder(configuration.InstallRoot))
                return new(false, GameInstallStatusText);
        }

        if (configuration.Settings is not null)
        {
            if (IsPitfallRunning || _hasMatchingRunningGame)
                return new(false, "Close Pitfall before applying game settings.");

            string? validation = StageControlSettings(configuration.Settings);
            if (validation is not null) return new(false, validation);

            if (CanApplySettings)
            {
                ApplySettings();
                if (HasPendingChanges) return new(false, Notice);
            }
            else if (HasPendingChanges)
            {
                return new(false, "The requested settings cannot be applied in the current Gizmo state.", new { notice = Notice });
            }
        }

        if (configuration.Cheats is not null)
        {
            string? validation = StageControlCheats(configuration.Cheats);
            if (validation is not null) return new(false, validation);
        }

        if (configuration.LaunchAfterApply)
        {
            if (IsPitfallRunning || _hasMatchingRunningGame)
                return new(true, "Settings and cheat selection were applied; Pitfall is already running.", new { liveCheatStatus = LiveCheatStatus });
            LaunchGame();
            if (!IsPitfallRunning) return new(false, Notice);
        }

        return new(true, "Gizmo configuration applied.", new
        {
            gameExecutable = GameInstallExecutablePath,
            gameRunning = IsPitfallRunning || _hasMatchingRunningGame,
            settingsPending = HasPendingChanges,
            character = SelectedCharacterCheat,
            speed = SelectedSpeedCheat,
            speedPercent = SpeedPercent,
            liveCheatStatus = LiveCheatStatus
        });
    }

    private string? ValidateControlConfiguration(GizmoControlConfiguration configuration)
    {
        if (!string.IsNullOrWhiteSpace(configuration.InstallRoot))
        {
            try
            {
                if (!GameInstallLocation.FromRoot(configuration.InstallRoot).IsPlausible)
                    return $"Pitfall was not found in '{configuration.InstallRoot}' or its Game subfolder.";
            }
            catch (Exception error) when (error is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
            {
                return $"The game folder could not be read: {error.Message}";
            }
        }

        if (configuration.Settings is { } settings)
        {
            if (settings.Distance is int distance &&
                distance is < GameSettingsVocabulary.DistanceMinimum or > GameSettingsVocabulary.DistanceMaximum)
                return $"Distance must be between {GameSettingsVocabulary.DistanceMinimum} and {GameSettingsVocabulary.DistanceMaximum}.";

            if (settings.Resolution is { } resolution &&
                !resolution.Equals("native", StringComparison.OrdinalIgnoreCase))
            {
                string[] dimensions = resolution.Trim().Split(['x', 'X'], StringSplitOptions.TrimEntries);
                if (dimensions.Length != 2 ||
                    !int.TryParse(dimensions[0], out int width) ||
                    !int.TryParse(dimensions[1], out int height) ||
                    width is < 320 or > 16384 || height is < 240 or > 16384)
                    return "Resolution must be 'native' or a width and height such as '1280x720'.";
            }

            if (settings.VideoScaling is { } videoScaling &&
                (!Enum.TryParse(videoScaling, ignoreCase: true, out VideoScalingMode parsedVideoScaling) ||
                 !Enum.IsDefined(parsedVideoScaling)))
                return "Video scaling must be Fit, Crop, or Stretch.";

            if (settings.Presentation is { } presentation &&
                (!Enum.TryParse(presentation, ignoreCase: true, out PresentationMode parsedPresentation) ||
                 !Enum.IsDefined(parsedPresentation)))
                return "Presentation must be Windowed or BorderlessFullscreen.";

            if (settings.FovScale is float fovScale &&
                (!float.IsFinite(fovScale) || fovScale < DisplayShim.MinimumFovScale || fovScale > DisplayShim.MaximumFovScale))
                return $"FOV scale must be between {DisplayShim.MinimumFovScale} and {DisplayShim.MaximumFovScale}.";
        }

        if (configuration.Cheats is { } cheats)
        {
            if (cheats.Character is { } character && !CharacterCheatOptions.Contains(character, StringComparer.Ordinal))
                return $"Unknown character '{character}'. Use an exact character choice from Gizmo.";
            if (cheats.Speed is { } speed && !IsKnownSpeedChoice(speed))
                return "Speed must be Normal, Super Slow Motion, Slow Motion, Fast Motion, or Custom.";
            if (cheats.SpeedPercent is int speedPercent && speedPercent is < MinimumSpeedPercent or > MaximumSpeedPercent)
                return $"Speed must be between {MinimumSpeedPercent}% and {MaximumSpeedPercent}%.";
        }
        return null;
    }
    private string? StageControlSettings(GizmoControlGameSettings settings)
    {
        int[]? mergedKeyboardBindings = null;
        if (settings.KeyboardBindings is { } keyboardEdits)
        {
            int[] current = KeyboardBindingRows.Select(row => row.Value).ToArray();
            if (!GameInputBindings.TryMergeSparseBindings(current, keyboardEdits, gamepad: false,
                    out mergedKeyboardBindings, out string? bindingError))
                return bindingError;
        }

        int[]? mergedGamepadBindings = null;
        if (settings.GamepadBindings is { } gamepadEdits)
        {
            int[] current = GamepadBindingRows.Select(row => row.Value).ToArray();
            if (!GameInputBindings.TryMergeSparseBindings(current, gamepadEdits, gamepad: true,
                    out mergedGamepadBindings, out string? bindingError))
                return bindingError;
        }

        if (settings.Distance is int distance)
        {
            if (distance is < GameSettingsVocabulary.DistanceMinimum or > GameSettingsVocabulary.DistanceMaximum)
                return $"Distance must be between {GameSettingsVocabulary.DistanceMinimum} and {GameSettingsVocabulary.DistanceMaximum}.";
            DistanceValue = distance;
        }

        if (settings.Resolution is { } resolution)
        {
            DisplayModeOption? mode;
            if (resolution.Equals("native", StringComparison.OrdinalIgnoreCase))
            {
                mode = Modes.FirstOrDefault(option => option.Mode.IsNative);
            }
            else
            {
                string[] dimensions = resolution.Trim().Split(['x', 'X'], StringSplitOptions.TrimEntries);
                if (dimensions.Length != 2 ||
                    !int.TryParse(dimensions[0], out int width) ||
                    !int.TryParse(dimensions[1], out int height) ||
                    width is < 320 or > 16384 || height is < 240 or > 16384)
                    return "Resolution must be 'native' or a width and height such as '1280x720'.";
                mode = Modes.FirstOrDefault(option => option.Text == "Custom");
                CustomWidth = width;
                CustomHeight = height;
            }
            if (mode is null) return $"Gizmo does not offer the requested resolution '{resolution}'.";
            SelectedMode = mode;
        }

        if (settings.VideoScaling is { } videoScaling)
        {
            if (!Enum.TryParse(videoScaling, ignoreCase: true, out VideoScalingMode parsedVideoScaling) ||
                !Enum.IsDefined(parsedVideoScaling))
                return "Video scaling must be Fit, Crop, or Stretch.";
            SelectedVideoScalingMode = parsedVideoScaling;
        }

        if (settings.Presentation is { } presentation)
        {
            if (!Enum.TryParse(presentation, ignoreCase: true, out PresentationMode parsedPresentation) ||
                !Enum.IsDefined(parsedPresentation))
                return "Presentation must be Windowed or BorderlessFullscreen.";
            SelectedPresentation = parsedPresentation;
        }

        if (settings.FovScale is float fovScale)
        {
            if (!float.IsFinite(fovScale) || fovScale < DisplayShim.MinimumFovScale || fovScale > DisplayShim.MaximumFovScale)
                return $"FOV scale must be between {DisplayShim.MinimumFovScale} and {DisplayShim.MaximumFovScale}.";
            FovScale = fovScale;
        }

        if (settings.SkipIntro is bool skipIntro) SkipIntro = skipIntro;
        if (settings.ModernHudCorners is bool modernHudCorners) ModernHudCorners = modernHudCorners;
        if (settings.ShowFpsCounter is bool showFpsCounter) ShowFpsCounter = showFpsCounter;

        if (settings.Graphics is { } graphics)
        {
            if (graphics.FullScreenAntiAliasing is bool aa) SetFlag("full screen anti-aliasing", aa);
            if (graphics.DetailedShadows is bool shadows) SetFlag("Detailed Shadows", shadows);
            if (graphics.HiResWater is bool water) SetFlag("Enable hi-res water", water);
            if (graphics.EnableFog is bool fog) SetFlag("Enable fog", fog);
            if (graphics.Particles is bool particles) SetFlag("Particles", particles);
            if (graphics.HighQualityModels is bool models) SetFlag("High quality models", models);
            if (graphics.EnableDistanceClipping is bool clipping) SetFlag("Enable distance clipping", clipping);
        }

        if (mergedKeyboardBindings is not null)
            foreach (int slot in settings.KeyboardBindings!.Keys)
            {
                KeyboardBindingRow row = KeyboardBindingRows.First(item => item.Slot == slot);
                row.SelectedKey = row.Options.FirstOrDefault(option => option.Value == mergedKeyboardBindings[slot]);
            }
        if (mergedGamepadBindings is not null)
            foreach (int slot in settings.GamepadBindings!.Keys)
            {
                GamepadBindingRow row = GamepadBindingRows.First(item => item.Slot == slot);
                row.SelectedButton = row.Options.FirstOrDefault(option => option.Value == mergedGamepadBindings[slot]);
            }

        return null;
    }

    private string? StageControlCheats(GizmoControlCheats cheats)
    {
        if (cheats.Character is { } character && !CharacterCheatOptions.Contains(character, StringComparer.Ordinal))
            return $"Unknown character '{character}'. Use an exact character choice from Gizmo.";
        if (cheats.Speed is { } speed && !IsKnownSpeedChoice(speed))
            return "Speed must be Normal, Super Slow Motion, Slow Motion, Fast Motion, or Custom.";
        if (cheats.SpeedPercent is int requestedSpeedPercent && requestedSpeedPercent is < MinimumSpeedPercent or > MaximumSpeedPercent)
            return $"Speed must be between {MinimumSpeedPercent}% and {MaximumSpeedPercent}%.";

        _batchingControlCheats = true;
        try
        {
            if (cheats.Character is not null) SelectedCharacterCheat = cheats.Character;
            if (cheats.Speed is not null) SelectedSpeedCheat = cheats.Speed;
            if (cheats.SpeedPercent is int speedPercent) SpeedPercent = speedPercent;
            if (cheats.BottomlessCanteen is bool canteen) BottomlessCanteenCheat = canteen;
            if (cheats.Hyperpunch is bool hyperpunch) HyperpunchCheat = hyperpunch;
            if (cheats.StinkBombs is bool stinkBombs) StinkBombsCheat = stinkBombs;
            if (cheats.Pitfall1 is bool pitfall1) Pitfall1Cheat = pitfall1;
            if (cheats.Pitfall2 is bool pitfall2) Pitfall2Cheat = pitfall2;
        }
        finally
        {
            _batchingControlCheats = false;
        }

        LaunchCheatSelectionChanged();
        return null;
    }
    private void LaunchGame()
    {
        if (_speedSelectionPending) ApplySettledSpeedSelection();
        if (IsPitfallRunning || _hasMatchingRunningGame)
        {
            ExitPitfall();
            return;
        }
        if (!CanLaunchGame) { Notice = LaunchHint; return; }
        GameInstallLocation? location = LocateGameInstall();
        if (location?.IsPlausible != true) { Notice = "The game was not found on this computer."; return; }
        if (GameIsRunning(location.GameDirectory)) { Notice = "This game copy is already running."; return; }
        if (HelperPreparationRequired)
        {
            ApplySettings();
            if (!_helperTrusted || _helperNeedsUpdate || _hudPositionMigrationPending ||
                !string.Equals(location.GameDirectory, _verifiedHelperDirectory, StringComparison.OrdinalIgnoreCase)) return;
        }

        string executablePath = Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName);
        string launchCorrelationId = Guid.NewGuid().ToString("N");
        PcLaunchCheatSelection cheatSelection = CreateLaunchCheatSelection();
        RecordGizmoAction("game_launch", "started", "pending", launchCorrelationId, executablePath, null,
            new { appliedSettings = _appliedDraft, requestedCheats = cheatSelection });
        try
        {
            DisplayShimOutcome ownership = OwnedDisplayPreparation.ValidateExisting(location.GameDirectory, _shimSourcePath(), _backupDirectory());
            DisplayShimStatus status = DisplayShim.Inspect(location.GameDirectory);
            bool appliedHelperReady = _helperTrusted &&
                string.Equals(location.GameDirectory, _verifiedHelperDirectory, StringComparison.OrdinalIgnoreCase) && ownership.Success &&
                status.IsInstalled && DisplayShim.HasWindowedConfiguration(location.GameDirectory);
            if (!appliedHelperReady)
            {
                _helperTrusted = false;
                Notice = ownership.Success
                    ? "Gizmo could not verify the display helper after preparing it. Launch was stopped to keep the desktop responsive."
                    : ownership.Message;
                RecordGizmoAction("game_launch", "completed", "rejected", launchCorrelationId,
                    executablePath, null, new { message = Notice });
                DraftChanged(); return;
            }
            OwnedDisplayPreparation.EnsureOrdinaryPath(executablePath);
            Process process = Process.Start(new ProcessStartInfo(executablePath)
            { WorkingDirectory = location.GameDirectory, UseShellExecute = true })
                ?? throw new InvalidOperationException("Windows did not return the launched game process.");
            RecordGizmoAction("game_launch", "completed", "launched", launchCorrelationId,
                executablePath, process.Id, new { appliedSettings = _appliedDraft, requestedCheats = cheatSelection });
            TrackLaunchedGame(process, executablePath, launchCorrelationId);
            if (cheatSelection.SelectedCount > 0)
            {
                string cheatCorrelationId = Guid.NewGuid().ToString("N");
                RecordGizmoAction("launch_cheats_apply", "started", "pending", cheatCorrelationId,
                    executablePath, process.Id, new { requestedCheats = cheatSelection });
                _isApplyingLaunchCheats = true;
                _liveCheatApplyQueued = false;
                LiveCheatStatus = "Applying saved cheat selections after Pitfall starts…";
                Notice = $"Pitfall launched. Waiting for initialization before applying {cheatSelection.SelectedCount} saved cheat selection(s)…";
                _ = FinishCheatLaunchAsync(process, executablePath, cheatSelection, cheatCorrelationId);
            }
            else
            {
                process.Dispose();
                Notice = "Pitfall launched with the applied settings.";
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Notice = $"The game could not be started: {ex.Message}";
            RecordGizmoAction("game_launch", "completed", "failed", launchCorrelationId,
                executablePath, null, new { error = ex.Message });
        }
    }

    private void TrackLaunchedGame(Process launchedProcess, string executablePath, string launchCorrelationId)
    {
        Process trackedProcess = Process.GetProcessById(launchedProcess.Id);
        _launchedGameProcess = trackedProcess;
        IsPitfallRunning = true;
        LiveCheatStatus = "Pitfall is running. Cheat selection changes apply automatically.";
        trackedProcess.Exited += (_, _) => Dispatcher.UIThread.Post(() => ClearTrackedGame(trackedProcess));
        trackedProcess.EnableRaisingEvents = true;
        QueueLaunchDesktopProbes(trackedProcess, executablePath, launchCorrelationId);
        if (trackedProcess.HasExited) ClearTrackedGame(trackedProcess);
    }

    private void QueueLaunchDesktopProbes(Process process, string executablePath, string launchCorrelationId)
    {
        _ = Task.Run(async () =>
        {
            // Sample startup and the first seconds of gameplay without releasing capture or
            // changing focus. These observations are attached to the launch in Memory Watch.
            foreach ((string stage, int delayMilliseconds) in new[]
                     {
                         ("launch_100ms", 100),
                         ("launch_500ms", 400),
                         ("launch_1500ms", 1_000),
                         ("launch_5s", 3_500),
                         ("launch_12s", 7_000)
                     })
            {
                await Task.Delay(delayMilliseconds).ConfigureAwait(false);
                WindowsLiveDesktopProbe? probe;
                try
                {
                    probe = WindowsDesktopRecovery.CaptureLiveProbe(process, stage);
                }
                catch (Exception error) when (error is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    break;
                }

                if (probe is null) break;
                Dispatcher.UIThread.Post(() => RecordGizmoAction(
                    "game_desktop_probe", stage, "captured", launchCorrelationId,
                    executablePath, probe.GameProcessId, probe));
                if (!probe.GameProcessRunning) break;
            }
        });
    }

    private void ClearTrackedGame(Process trackedProcess)
    {
        if (!ReferenceEquals(_launchedGameProcess, trackedProcess))
        {
            trackedProcess.Dispose();
            return;
        }
        WindowsDesktopRecovery.ReleaseGamePointer();
        _launchedGameProcess = null;
        IsPitfallRunning = false;
        LiveCheatStatus = "Pitfall is closed. Saved cheat selections will be applied at the next Gizmo launch.";
        trackedProcess.Dispose();
    }

    private void ExitPitfall()
    {
        string correlationId = Guid.NewGuid().ToString("N");
        string? executablePath = CurrentExecutablePath();
        try
        {
            var processIds = new List<int>();
            if (executablePath is not null && FindRunningGameProcessId(executablePath) is int exactProcessId)
                processIds.Add(exactProcessId);

            // The shell launch handle can go stale while the game remains open. Keep it as a
            // fallback, but always prefer the process whose image path matches the selected game.
            Process? tracked = _launchedGameProcess;
            if (tracked is not null)
            {
                try
                {
                    tracked.Refresh();
                    if (!tracked.HasExited && !processIds.Contains(tracked.Id))
                        processIds.Add(tracked.Id);
                }
                catch (Exception error) when (error is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    // A stale Process wrapper must not prevent resolving the live game by path.
                }
            }

            if (processIds.Count == 0)
            {
                TryReleaseGamePointer(null);
                IsPitfallRunning = false;
                Notice = "Pitfall is no longer running under the selected game path.";
                TryRecordGameExitAction("completed", "not_found", correlationId, executablePath,
                    null, new { message = Notice });
                return;
            }

            TryRecordGameExitAction("started", "pending", correlationId, executablePath,
                processIds[0], new { processIds });
            TryReleaseGamePointer(tracked);
            foreach (int processId in processIds)
                TerminatePitfallProcess(processId);

            // Some game builds spawn the renderer process after the launcher process. Resolve by
            // exact executable path once more so Exit closes the game the user can still see.
            for (int attempt = 0; attempt < 2 && executablePath is not null; attempt++)
            {
                int? remainingProcessId = FindRunningGameProcessId(executablePath);
                if (remainingProcessId is null) break;
                TerminatePitfallProcess(remainingProcessId.Value);
            }

            bool stillRunning = executablePath is not null && FindRunningGameProcessId(executablePath) is not null;
            if (!stillRunning)
            {
                if (ReferenceEquals(_launchedGameProcess, tracked))
                {
                    _launchedGameProcess = null;
                    tracked?.Dispose();
                }
                IsPitfallRunning = false;
                WindowsDesktopRecoverySnapshot? desktopRecovery = TryReleaseGamePointer(null);
                Notice = desktopRecovery?.TaskbarResponded switch
                {
                    false => "Pitfall ended, but the Windows taskbar did not answer Gizmo's check. Details were saved in Memory Watch.",
                    true => "Pitfall ended. Gizmo confirmed that the Windows taskbar is responding; pointer and hit-test details were saved in Memory Watch.",
                    _ => "Pitfall ended. Pointer and taskbar diagnostics were saved in Memory Watch."
                };
                RefreshLiveCheatAvailability();
                TryRecordGameExitAction("completed", "force_terminated", correlationId, executablePath,
                    processIds[0], new { message = Notice, desktopRecovery });
            }
            else
            {
                IsPitfallRunning = true;
                Notice = "Pitfall is still running. Gizmo kept its state so you can try Exit again.";
                TryRecordGameExitAction("completed", "still_running", correlationId, executablePath,
                    processIds[0], new { message = Notice });
            }
        }
        catch (Exception error)
        {
            TryReleaseGamePointer(null);
            Notice = $"Pitfall could not be ended: {error.Message}";
            TryRecordGameExitAction("completed", "failed", correlationId, executablePath,
                null, new { error = error.Message });
        }
    }

    private static void TerminatePitfallProcess(int processId)
    {
        using Process process = Process.GetProcessById(processId);
        TryReleaseGamePointer(process);
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
            if (!process.WaitForExit(5000))
                throw new TimeoutException($"Pitfall process {processId} did not exit within five seconds.");
        }
        TryReleaseGamePointer(process);
    }

    private static WindowsDesktopRecoverySnapshot? TryReleaseGamePointer(Process? process)
    {
        try
        {
            return WindowsDesktopRecovery.ReleaseGamePointer(process);
        }
        catch (Exception)
        {
            // Pointer release is best-effort and must never prevent process termination.
            return null;
        }
    }

    private void TryRecordGameExitAction(string stage, string outcome, string correlationId,
        string? executablePath, int? processId, object details)
    {
        try
        {
            RecordGizmoAction("game_exit", stage, outcome, correlationId,
                executablePath, processId, details);
        }
        catch
        {
            // Exit must still work if the optional memory-watch event log is unavailable.
        }
    }
    private async Task FinishCheatLaunchAsync(Process process, string executablePath,
        PcLaunchCheatSelection selection, string correlationId)
    {
        try
        {
            string result = await PcLaunchCheatService.ApplyAfterLaunchAsync(process, executablePath, selection);
            RecordGizmoAction("launch_cheats_apply", "completed", result.StartsWith("Applied ", StringComparison.Ordinal)
                    ? "applied" : "not_applied",
                correlationId, executablePath, process.Id, new { requestedCheats = selection, result });
            Dispatcher.UIThread.Post(() =>
            {
                LiveCheatStatus = result;
                Notice = result;
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception or System.Security.SecurityException)
        {
            RecordGizmoAction("launch_cheats_apply", "completed", "failed", correlationId,
                executablePath, process.Id, new { requestedCheats = selection, error = error.Message });
            process.Dispose();
            Dispatcher.UIThread.Post(() =>
            {
                LiveCheatStatus = $"Pitfall launched, but saved cheats could not be applied: {error.Message}";
                Notice = LiveCheatStatus;
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() =>
            {
                _isApplyingLaunchCheats = false;
                StartQueuedLiveCheatApply();
                StartQueuedLiveSpeedApply();
            });
        }
    }

    private async Task ApplyLiveCheatsAsync()
    {
        if (_isApplyingLaunchCheats || IsApplyingLiveCheats || _isApplyingLiveSpeed)
        {
            _liveCheatApplyQueued = true;
            return;
        }

        Process? process = _launchedGameProcess;
        GameInstallLocation? location = LocateGameInstall();
        if (location?.IsPlausible != true)
        {
            LiveCheatStatus = "Gizmo could not find the selected Pitfall installation. Your choices remain saved for the next launch.";
            return;
        }

        string executablePath = Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName);
        int processId;
        try
        {
            if (process is not null && !process.HasExited)
            {
                processId = process.Id;
            }
            else if (FindRunningGameProcessId(executablePath) is int detectedProcessId)
            {
                processId = detectedProcessId;
            }
            else
            {
                LiveCheatStatus = "Pitfall is no longer running. Your choices remain saved for the next launch.";
                return;
            }
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            LiveCheatStatus = $"Gizmo could not attach to the running Pitfall process: {error.Message}";
            return;
        }

        PcLaunchCheatSelection selection = CreateLaunchCheatSelection();
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("live_cheats_apply", "started", "pending", correlationId,
            executablePath, processId, new { requestedCheats = selection,
                stClaireMotionPercent = (int)StClaireMotionPercent });
        IsApplyingLiveCheats = true;
        LiveCheatStatus = "Applying the changed cheat selection automatically and checking the active player resource…";
        try
        {
            LiveCheatStatus = await PcLaunchCheatService.ApplyLiveCheatsAsync(
                processId, executablePath, _shimSourcePath(), selection,
                (int)StClaireMotionPercent);
            RecordGizmoAction("live_cheats_apply", "completed", ClassifyLiveCheatResult(LiveCheatStatus),
                correlationId, executablePath, processId,
                new { requestedCheats = selection, stClaireMotionPercent = (int)StClaireMotionPercent,
                    result = LiveCheatStatus });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                                      Win32Exception or ArgumentException or System.Security.SecurityException)
        {
            LiveCheatStatus = $"Live cheat apply failed safely: {error.Message}";
            RecordGizmoAction("live_cheats_apply", "completed", "failed", correlationId,
                executablePath, processId, new { requestedCheats = selection, error = error.Message });
        }
        finally
        {
            IsApplyingLiveCheats = false;
            StartQueuedLiveCheatApply();
            StartQueuedLiveSpeedApply();
        }
    }

    private async Task ApplyLiveSpeedAsync()
    {
        if (_isApplyingLaunchCheats || IsApplyingLiveCheats || _isApplyingLiveSpeed)
        {
            _liveSpeedApplyQueued = true;
            return;
        }

        GameInstallLocation? location = LocateGameInstall();
        if (location?.IsPlausible != true)
        {
            LiveCheatStatus = "Speed choice saved for the next launch; the selected game install was not found.";
            return;
        }

        string executablePath = Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName);
        int processId;
        try
        {
            if (_launchedGameProcess is { HasExited: false } launched)
                processId = launched.Id;
            else if (FindRunningGameProcessId(executablePath) is int detectedProcessId)
                processId = detectedProcessId;
            else
            {
                LiveCheatStatus = "Speed choice saved for the next launch; Pitfall is not running.";
                return;
            }
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            LiveCheatStatus = $"Gizmo could not attach to the running Pitfall process: {error.Message}";
            return;
        }

        PcLaunchCheatSelection selection = CreateLaunchCheatSelection();
        int speedPercent = selection.SpeedPercent;
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("live_speed_apply", "started", "pending", correlationId,
            executablePath, processId, new { speedPercent });
        _isApplyingLiveSpeed = true;
        LiveCheatStatus = $"Applying game speed at {speedPercent}%…";
        try
        {
            LiveCheatStatus = await PcLaunchCheatService.ApplyLiveCheatsAsync(
                processId, executablePath, _shimSourcePath(), selection,
                (int)StClaireMotionPercent, speedOnly: true);
            RecordGizmoAction("live_speed_apply", "completed",
                LiveCheatStatus.StartsWith("Applied and verified game speed", StringComparison.OrdinalIgnoreCase)
                    ? "applied" : "failed",
                correlationId, executablePath, processId, new { speedPercent, result = LiveCheatStatus });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                                      Win32Exception or ArgumentException or System.Security.SecurityException)
        {
            LiveCheatStatus = $"Live speed change failed safely: {error.Message}";
            RecordGizmoAction("live_speed_apply", "completed", "failed", correlationId,
                executablePath, processId, new { speedPercent, error = error.Message });
        }
        finally
        {
            _isApplyingLiveSpeed = false;
            StartQueuedLiveCheatApply();
            StartQueuedLiveSpeedApply();
        }
    }

    private async void ReadLiveResourceAmounts() => await ReadLiveResourceAmountsAsync();

    private async Task ReadLiveResourceAmountsAsync()
    {
        if (!CanReadLiveResourceAmounts || _isApplyingLiveResourceAmounts) return;
        GameInstallLocation? location = LocateGameInstall();
        string? executablePath = location?.IsPlausible == true
            ? Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName)
            : null;
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
        {
            LiveResourceStatus = "No matching Pitfall process is available to read.";
            return;
        }

        _isReadingLiveResourceAmounts = true;
        OnPropertyChanged(nameof(CanReadLiveResourceAmounts));
        ((Relay)ReadLiveResourceAmountsCommand).Raise();
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("live_resource_amounts_read", "started", "pending", correlationId,
            executablePath, processId, null);
        try
        {
            PcLiveResourceAmountResult result = await PcLiveResourceAmountService.ReadAsync(processId.Value, executablePath);
            if (result.Success && result.Amounts is { } amounts)
            {
                SetLiveResourceAmountValues(amounts);
                _liveResourceAmountsLoaded = true;
                OnPropertyChanged(nameof(CanEditLiveResourceAmounts));
            }
            LiveResourceStatus = result.Message;
            RecordGizmoAction("live_resource_amounts_read", "completed", result.Success ? "read" : "failed",
                correlationId, executablePath, processId, new { result.Message, result.Amounts });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                                      Win32Exception or ArgumentException or System.Security.SecurityException)
        {
            LiveResourceStatus = $"Gizmo could not read the current game amounts: {error.Message}";
            RecordGizmoAction("live_resource_amounts_read", "completed", "failed", correlationId,
                executablePath, processId, new { error = error.Message });
        }
        finally
        {
            _isReadingLiveResourceAmounts = false;
            OnPropertyChanged(nameof(CanReadLiveResourceAmounts));
            ((Relay)ReadLiveResourceAmountsCommand).Raise();
        }
    }

    private void ReadLiveIdolCount() => _ = ReadLiveIdolCountAsync();

    private async Task ReadLiveIdolCountAsync()
    {
        if (!CanReadLiveIdolCount) return;
        string? executablePath = CurrentExecutablePath();
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
        {
            LiveIdolCountStatus = "No matching Pitfall process is available to read.";
            return;
        }

        _isReadingLiveIdolCount = true;
        _liveIdolCountLoaded = false;
        OnPropertyChanged(nameof(CanReadLiveIdolCount));
        OnPropertyChanged(nameof(CanEditLiveIdolCount));
        OnPropertyChanged(nameof(CanSetLiveIdolCount));
        OnPropertyChanged(nameof(CanEditLiveIdolCount));
        OnPropertyChanged(nameof(CanSetLiveIdolCount));
        ((Relay)ReadLiveIdolCountCommand).Raise();
        ((Relay)SetLiveIdolCountCommand).Raise();
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("live_idol_count_read", "started", "pending", correlationId,
            executablePath, processId, null);
        try
        {
            PcLiveIdolCountResult result = await PcLiveResourceAmountService.ReadIdolCountAsync(
                processId.Value, executablePath);
            if (result.Success && result.Count is byte count)
            {
                _liveIdolCount = count;
                _liveIdolCountLoaded = true;
                OnPropertyChanged(nameof(LiveIdolCount));
                OnPropertyChanged(nameof(CanEditLiveIdolCount));
                OnPropertyChanged(nameof(CanSetLiveIdolCount));
            }
            LiveIdolCountStatus = result.Message;
            RecordGizmoAction("live_idol_count_read", "completed", result.Success ? "read" : "failed",
                correlationId, executablePath, processId, new { result.Message, result.Count });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                                      Win32Exception or ArgumentException or System.Security.SecurityException)
        {
            LiveIdolCountStatus = $"Gizmo could not read the idol count safely: {error.Message}";
            RecordGizmoAction("live_idol_count_read", "completed", "failed", correlationId,
                executablePath, processId, new { error = error.Message });
        }
        finally
        {
            _isReadingLiveIdolCount = false;
            OnPropertyChanged(nameof(CanReadLiveIdolCount));
            OnPropertyChanged(nameof(CanEditLiveIdolCount));
            OnPropertyChanged(nameof(CanSetLiveIdolCount));
            ((Relay)ReadLiveIdolCountCommand).Raise();
            ((Relay)SetLiveIdolCountCommand).Raise();
        }
    }

    private async Task SetLiveIdolCountAsync()
    {
        if (!CanSetLiveIdolCount) return;
        string? executablePath = CurrentExecutablePath();
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
        {
            LiveIdolCountStatus = "Pitfall is no longer running. Read the count again after entering gameplay.";
            return;
        }

        byte requested = (byte)Math.Clamp(_liveIdolCount, 0, byte.MaxValue);
        _isSettingLiveIdolCount = true;
        OnPropertyChanged(nameof(CanReadLiveIdolCount));
        OnPropertyChanged(nameof(CanEditLiveIdolCount));
        OnPropertyChanged(nameof(CanSetLiveIdolCount));
        ((Relay)ReadLiveIdolCountCommand).Raise();
        ((Relay)SetLiveIdolCountCommand).Raise();
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("live_idol_count_set", "started", "pending", correlationId,
            executablePath, processId, new { requested });
        try
        {
            PcLiveIdolCountResult result = await PcLiveResourceAmountService.SetIdolCountAsync(
                processId.Value, executablePath, requested);
            if (result.Success && result.Count is byte actual)
            {
                _liveIdolCount = actual;
                OnPropertyChanged(nameof(LiveIdolCount));
            }
            else
            {
                _liveIdolCountLoaded = false;
                OnPropertyChanged(nameof(CanEditLiveIdolCount));
                OnPropertyChanged(nameof(CanSetLiveIdolCount));
            }
            LiveIdolCountStatus = result.Message;
            RecordGizmoAction("live_idol_count_set", "completed", result.Success ? "applied" : "failed",
                correlationId, executablePath, processId, new { requested, result.Count, result.Message });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                                      Win32Exception or ArgumentException or System.Security.SecurityException)
        {
            LiveIdolCountStatus = $"Live idol count change failed safely: {error.Message}";
            RecordGizmoAction("live_idol_count_set", "completed", "failed", correlationId,
                executablePath, processId, new { requested, error = error.Message });
        }
        finally
        {
            _isSettingLiveIdolCount = false;
            OnPropertyChanged(nameof(CanReadLiveIdolCount));
            OnPropertyChanged(nameof(CanEditLiveIdolCount));
            OnPropertyChanged(nameof(CanSetLiveIdolCount));
            ((Relay)ReadLiveIdolCountCommand).Raise();
            ((Relay)SetLiveIdolCountCommand).Raise();
        }
    }

    private void ReadLiveMoveUnlocks() => _ = ReadLiveMoveUnlocksAsync();

    private async Task ReadLiveMoveUnlocksAsync()
    {
        if (!CanReadLiveMoveUnlocks) return;
        string? executablePath = CurrentExecutablePath();
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
        {
            LiveMoveUnlockStatus = "No matching Pitfall process is available to read.";
            return;
        }

        _isReadingLiveMoveUnlocks = true;
        LiveMoveUnlockStatus = "Reading player ability flags from Pitfall; waiting for a stable gameplay player...";
        _liveMoveUnlocksLoaded = false;
        ResetLiveMoveUnlockRows();
        UpdateLiveMoveUnlockControls();
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("live_move_unlocks_read", "started", "pending", correlationId,
            executablePath, processId, null);
        try
        {
            PcLiveMoveUnlockResult result = await PcLiveResourceAmountService.ReadMoveUnlocksAsync(
                processId.Value, executablePath);
            if (result.UnlockedMoves is { } moves)
            {
                foreach (LiveMoveUnlockRow row in LiveMoveUnlocks)
                    if (moves.TryGetValue(row.Id, out bool? unlocked)) row.SetState(unlocked, canToggle: false);
                _liveMoveUnlocksLoaded = result.Success;
            }
            LiveMoveUnlockStatus = result.Message;
            RecordGizmoAction("live_move_unlocks_read", "completed", result.Success ? "read" : "failed",
                correlationId, executablePath, processId, new { result.Message, result.UnlockedMoves });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                                      Win32Exception or ArgumentException or System.Security.SecurityException)
        {
            LiveMoveUnlockStatus = $"Gizmo could not read the player ability fields safely: {error.Message}";
            RecordGizmoAction("live_move_unlocks_read", "completed", "failed", correlationId,
                executablePath, processId, new { error = error.Message });
        }
        finally
        {
            _isReadingLiveMoveUnlocks = false;
            UpdateLiveMoveUnlockControls();
        }
    }

    private async Task SetLiveMoveUnlockAsync(LiveMoveUnlockRow row, bool unlocked)
    {
        if (!CanChangeLiveMoveUnlocks) return;
        string? executablePath = CurrentExecutablePath();
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
        {
            _liveMoveUnlocksLoaded = false;
            ResetLiveMoveUnlockRows();
            LiveMoveUnlockStatus = "Pitfall is no longer running. Read the player ability flags again after entering gameplay.";
            UpdateLiveMoveUnlockControls();
            return;
        }

        _isChangingLiveMoveUnlock = true;
        UpdateLiveMoveUnlockControls();
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("live_move_unlock_set", "started", "pending", correlationId,
            executablePath, processId, new { row.Id, row.Name, requested = unlocked });
        try
        {
            PcLiveMoveUnlockResult result = await PcLiveResourceAmountService.SetMoveUnlockAsync(
                processId.Value, executablePath, row.Id, unlocked);
            if (result.Success && result.Unlocked is bool actual)
            {
                row.SetState(actual, canToggle: false);
            }
            else
            {
                _liveMoveUnlocksLoaded = false;
                ResetLiveMoveUnlockRows();
            }
            LiveMoveUnlockStatus = result.Message;
            RecordGizmoAction("live_move_unlock_set", "completed", result.Success ? "applied" : "failed",
                correlationId, executablePath, processId, new { row.Id, row.Name, requested = unlocked, result.Message, actual = result.Unlocked });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                                      Win32Exception or ArgumentException or System.Security.SecurityException)
        {
            _liveMoveUnlocksLoaded = false;
            ResetLiveMoveUnlockRows();
            LiveMoveUnlockStatus = $"Live move change failed safely: {error.Message}";
            RecordGizmoAction("live_move_unlock_set", "completed", "failed", correlationId,
                executablePath, processId, new { row.Id, row.Name, requested = unlocked, error = error.Message });
        }
        finally
        {
            _isChangingLiveMoveUnlock = false;
            UpdateLiveMoveUnlockControls();
        }
    }

    private void ResetLiveMoveUnlockRows()
    {
        foreach (LiveMoveUnlockRow row in LiveMoveUnlocks) row.SetState(null, canToggle: false);
    }

    private void UpdateLiveMoveUnlockControls()
    {
        OnPropertyChanged(nameof(CanReadLiveMoveUnlocks));
        OnPropertyChanged(nameof(CanChangeLiveMoveUnlocks));
        ((Relay)ReadLiveMoveUnlocksCommand).Raise();
        foreach (LiveMoveUnlockRow row in LiveMoveUnlocks)
            row.SetToggleEnabled(CanChangeLiveMoveUnlocks);
    }

    private void SetLiveResourceAmountValues(PcLiveResourceAmounts amounts)
    {
        _healthCurrent = amounts.HealthCurrent;
        _healthMaximum = amounts.HealthMaximum;
        _canteenCurrent = amounts.CanteenCurrent;
        _canteenMaximum = amounts.CanteenMaximum;
        OnPropertyChanged(nameof(HealthCurrent));
        OnPropertyChanged(nameof(HealthMaximum));
        OnPropertyChanged(nameof(CanteenCurrent));
        OnPropertyChanged(nameof(CanteenMaximum));
    }

    private void ReadLiveInventory() => _ = ReadLiveInventoryAsync();

    private async Task ReadLiveInventoryAsync()
    {
        if (!CanReadLiveInventory) return;
        string? executablePath = CurrentExecutablePath();
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
        {
            LiveInventoryStatus = "No matching Pitfall process is available to read.";
            return;
        }

        _isReadingLiveInventory = true;
        OnPropertyChanged(nameof(CanReadLiveInventory));
        OnPropertyChanged(nameof(CanChangeLiveInventory));
        ((Relay)ReadLiveInventoryCommand).Raise();
        RaiseLiveInventoryCommands();
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("live_inventory_read", "started", "pending", correlationId,
            executablePath, processId, null);
        try
        {
            PcLiveInventoryResult result = await PcLiveResourceAmountService.ReadInventoryAsync(
                processId.Value, executablePath);
            if (result.Success && result.OwnedItems is { } ownedItems)
            {
                foreach (LiveInventoryItemRow row in LiveInventoryItems)
                    if (ownedItems.TryGetValue(row.Id, out bool owned)) row.SetOwned(owned);
                _liveInventoryLoaded = true;
                OnPropertyChanged(nameof(CanChangeLiveInventory));
            }
            LiveInventoryStatus = result.Message;
            RecordGizmoAction("live_inventory_read", "completed", result.Success ? "read" : "failed",
                correlationId, executablePath, processId, new { result.Message, result.OwnedItems });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                                      Win32Exception or ArgumentException or System.Security.SecurityException)
        {
            LiveInventoryStatus = $"Gizmo could not read inventory ownership safely: {error.Message}";
            RecordGizmoAction("live_inventory_read", "completed", "failed", correlationId,
                executablePath, processId, new { error = error.Message });
        }
        finally
        {
            _isReadingLiveInventory = false;
            OnPropertyChanged(nameof(CanReadLiveInventory));
            OnPropertyChanged(nameof(CanChangeLiveInventory));
            ((Relay)ReadLiveInventoryCommand).Raise();
            RaiseLiveInventoryCommands();
        }
    }

    private async Task ChangeLiveInventoryItemAsync(LiveInventoryItemRow row, bool owned)
    {
        if (!CanChangeLiveInventory) return;
        string? executablePath = CurrentExecutablePath();
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
        {
            LiveInventoryStatus = "Pitfall is no longer running. Read the inventory again after launching the game.";
            return;
        }

        _isChangingLiveInventoryItem = true;
        OnPropertyChanged(nameof(CanReadLiveInventory));
        OnPropertyChanged(nameof(CanChangeLiveInventory));
        ((Relay)ReadLiveInventoryCommand).Raise();
        RaiseLiveInventoryCommands();
        string action = owned ? "live_inventory_item_add" : "live_inventory_item_remove";
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction(action, "started", "pending", correlationId,
            executablePath, processId, new { row.Id, row.Name });
        try
        {
            PcLiveInventoryGrantResult result = await PcLiveInventoryGrantService.ApplyAsync(
                processId.Value, executablePath, _shimSourcePath(), row.Id, owned);
            if (result.Success && result.State is { } actual) row.SetOwned(actual.Owned);
            LiveInventoryStatus = result.Message;
            RecordGizmoAction(action, "completed", result.Success ? "applied" : "failed",
                correlationId, executablePath, processId, new
                {
                    row.Id,
                    row.Name,
                    requestedOwned = owned,
                    result.Message,
                    actualOwned = result.State?.Owned,
                    quickSlotMask = result.State?.QuickSlotMask,
                    resultState = result.State?.Status
                });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                                      Win32Exception or ArgumentException or System.Security.SecurityException)
        {
            LiveInventoryStatus = $"Live item change failed safely: {error.Message}";
            RecordGizmoAction(action, "completed", "failed", correlationId,
                executablePath, processId, new { row.Id, row.Name, requested = owned, error = error.Message });
        }
        finally
        {
            _isChangingLiveInventoryItem = false;
            OnPropertyChanged(nameof(CanReadLiveInventory));
            OnPropertyChanged(nameof(CanChangeLiveInventory));
            ((Relay)ReadLiveInventoryCommand).Raise();
            RaiseLiveInventoryCommands();
        }
    }

    private void RaiseLiveInventoryCommands()
    {
        foreach (LiveInventoryItemRow row in LiveInventoryItems) row.RaiseCommands();
    }

    private void QueueLiveResourceAmountApply()
    {
        if (_isReadingLiveResourceAmounts || !_liveResourceAmountsLoaded || !_hasMatchingRunningGame) return;
        _liveResourceApplyQueued = true;
        if (_isApplyingLiveResourceAmounts) return;
        _liveResourceApplyDelay?.Cancel();
        var delay = new CancellationTokenSource();
        _liveResourceApplyDelay = delay;
        _ = ApplyLiveResourceAmountsAfterDelayAsync(delay);
    }

    private async Task ApplyLiveResourceAmountsAfterDelayAsync(CancellationTokenSource delay)
    {
        try
        {
            await Task.Delay(350, delay.Token);
            if (!ReferenceEquals(_liveResourceApplyDelay, delay)) return;
            _liveResourceApplyDelay = null;
            await ApplyLiveResourceAmountsAsync();
        }
        catch (OperationCanceledException) { }
        finally { delay.Dispose(); }
    }

    private async Task ApplyLiveResourceAmountsAsync()
    {
        if (_isApplyingLiveResourceAmounts)
        {
            _liveResourceApplyQueued = true;
            return;
        }
        _liveResourceApplyQueued = false;
        GameInstallLocation? location = LocateGameInstall();
        string? executablePath = location?.IsPlausible == true
            ? Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName)
            : null;
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
        {
            LiveResourceStatus = "Pitfall is no longer running. Read the values again after launching the game.";
            return;
        }

        var requested = new PcLiveResourceAmounts(_healthCurrent, _healthMaximum, _canteenCurrent, _canteenMaximum);
        if (!requested.IsValid)
        {
            LiveResourceStatus = "Current amounts must not exceed their maximums.";
            return;
        }

        _isApplyingLiveResourceAmounts = true;
        OnPropertyChanged(nameof(CanEditLiveResourceAmounts));
        LiveResourceStatus = "Applying the changed amounts and refreshing the in-game HUD…";
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("live_resource_amounts_apply", "started", "pending", correlationId,
            executablePath, processId, new { requested });
        try
        {
            PcLiveResourceAmountResult result = await PcLiveResourceAmountService.ApplyAsync(processId.Value,
                executablePath, _shimSourcePath(), requested);
            if (result.Amounts is { } actual) SetLiveResourceAmountValues(actual);
            LiveResourceStatus = result.Message;
            RecordGizmoAction("live_resource_amounts_apply", "completed", result.Success ? "applied" : "failed",
                correlationId, executablePath, processId,
                new { requested, result.Message, actual = result.Amounts });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                                      Win32Exception or ArgumentException or System.Security.SecurityException)
        {
            LiveResourceStatus = $"Live amount change failed safely: {error.Message}";
            RecordGizmoAction("live_resource_amounts_apply", "completed", "failed", correlationId,
                executablePath, processId, new { requested, error = error.Message });
        }
        finally
        {
            _isApplyingLiveResourceAmounts = false;
            OnPropertyChanged(nameof(CanEditLiveResourceAmounts));
            if (_liveResourceApplyQueued) QueueLiveResourceAmountApply();
        }
    }

    private PcLaunchCheatSelection CreateLaunchCheatSelection() => new(
        SelectedCharacterCheat, SelectedSpeedCheat, SpeedPercent, BottomlessCanteenCheat, HyperpunchCheat,
        StinkBombsCheat, Pitfall1Cheat, Pitfall2Cheat);

    private void RecordGizmoAction(string action, string stage, string outcome, string correlationId,
        string? targetPath, int? targetProcessId, object? details)
    {
        _recordGizmoAction?.Invoke(new MemoryWatchGizmoAction(action, stage, outcome, correlationId,
            DateTimeOffset.UtcNow, targetProcessId, targetPath, details));
    }

    private string? CurrentExecutablePath()
    {
        try
        {
            GameInstallLocation? location = LocateGameInstall();
            return location?.IsPlausible == true
                ? Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName)
                : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                      InvalidOperationException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static string ClassifyLiveCheatResult(string result)
    {
        if (!result.StartsWith("Live cheat flags applied and verified", StringComparison.OrdinalIgnoreCase))
            return "not_applied";
        if (result.Contains("active resource still reads", StringComparison.OrdinalIgnoreCase))
            return "partial";
        if (result.Contains("will apply when", StringComparison.OrdinalIgnoreCase) ||
            result.Contains("refresh is unavailable", StringComparison.OrdinalIgnoreCase))
            return "deferred";
        return "applied";
    }

    private void SetLaunchCheat(ref bool field, bool value, [CallerMemberName] string? propertyName = null)
    {
        bool previous = field;
        if (!Set(ref field, value, propertyName)) return;
        RecordGizmoAction("launch_cheat_selection", "changed", CheatSelectionOutcome(), Guid.NewGuid().ToString("N"),
            CurrentExecutablePath(), null, new { field = propertyName, previousValue = previous,
                selectedValue = value, selection = CreateLaunchCheatSelection() });
        SaveCheatPreferences();
        LaunchCheatSelectionChanged();
    }

    private void LaunchCheatSelectionChanged()
    {
        if (_batchingControlCheats) return;
        if (_speedSelectionPending)
        {
            _speedApplyTimer.Stop();
            _speedSelectionPending = false;
            SaveCheatPreferences();
        }
        ResetCharacterMismatch();
        OnPropertyChanged(nameof(SelectedLaunchCheatCount));
        OnPropertyChanged(nameof(LaunchHint));
        if (!IsPitfallRunning && !_hasMatchingRunningGame) return;

        LiveCheatStatus = "Selection changed. Applying it automatically to the running game…";
        if (_isApplyingLaunchCheats || IsApplyingLiveCheats)
        {
            _liveCheatApplyQueued = true;
            return;
        }

        _ = ApplyLiveCheatsAsync();
    }

    private string CheatSelectionOutcome() => IsPitfallRunning || _hasMatchingRunningGame
        ? "auto_apply_queued"
        : "saved_for_launch";

    private void StartQueuedLiveCheatApply()
    {
        if (!_liveCheatApplyQueued || _isApplyingLaunchCheats || IsApplyingLiveCheats) return;
        _liveCheatApplyQueued = false;
        if (!IsPitfallRunning && !_hasMatchingRunningGame) return;
        LiveCheatStatus = "Applying the latest selected cheats automatically to the running game…";
        _ = ApplyLiveCheatsAsync();
    }

    private void StartQueuedLiveSpeedApply()
    {
        if (!_liveSpeedApplyQueued || _isApplyingLaunchCheats || IsApplyingLiveCheats || _isApplyingLiveSpeed) return;
        _liveSpeedApplyQueued = false;
        if (!IsPitfallRunning && !_hasMatchingRunningGame) return;
        _ = ApplyLiveSpeedAsync();
    }

    private void QueueSettledSpeedApply(string previousChoice, int previousPercent)
    {
        if (!_speedSelectionPending)
        {
            _pendingSpeedPreviousChoice = previousChoice;
            _pendingSpeedPreviousPercent = previousPercent;
        }
        _speedSelectionPending = true;
        _speedApplyTimer.Stop();
        _speedApplyTimer.Start();
    }

    private void ApplySettledSpeedSelection()
    {
        if (!_speedSelectionPending) return;
        _speedSelectionPending = false;
        RecordGizmoAction("launch_cheat_selection", "changed", CheatSelectionOutcome(), Guid.NewGuid().ToString("N"),
            CurrentExecutablePath(), null, new
            {
                field = "speed",
                previousValue = _pendingSpeedPreviousChoice,
                previousPercent = _pendingSpeedPreviousPercent,
                selectedValue = _selectedSpeedCheat,
                selectedPercent = _speedPercent,
                selection = CreateLaunchCheatSelection()
            });
        _pendingSpeedPreviousChoice = null;
        _pendingSpeedPreviousPercent = null;
        SaveCheatPreferences();
        if (_batchingControlCheats || (!IsPitfallRunning && !_hasMatchingRunningGame)) return;
        _ = ApplyLiveSpeedAsync();
    }

    private static string ResolveCheatPreferencesPath()
    {
        string appDirectory = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        string packageDirectory = Path.GetFileName(appDirectory).Equals("Data", StringComparison.OrdinalIgnoreCase)
            ? Directory.GetParent(appDirectory)?.FullName ?? appDirectory
            : appDirectory;
        string portableDirectory = Path.Combine(packageDirectory, "Settings");
        try
        {
            Directory.CreateDirectory(portableDirectory);
            return Path.Combine(portableDirectory, "launch-cheats.json");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            string userDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86", "Settings");
            Directory.CreateDirectory(userDirectory);
            return Path.Combine(userDirectory, "launch-cheats.json");
        }
    }

    private void LoadCheatPreferences()
    {
        try
        {
            if (!File.Exists(_cheatPreferencesPath)) return;
            SavedCheatPreferences saved = JsonSerializer.Deserialize<SavedCheatPreferences>(File.ReadAllText(_cheatPreferencesPath)) ?? new();
            bool migratedNativeLabel = saved.Character == "Native Outfit";
            bool migratedCharacterLabel = CharacterChoiceLabelMigrations.TryGetValue(saved.Character, out string? migratedLabel);
            string savedCharacter = migratedNativeLabel ? "Native Athlete" : migratedCharacterLabel ? migratedLabel! : saved.Character;
            _selectedCharacterCheat = savedCharacter == "None" ? "Pitfall Harry" : CharacterCheatOptions.Contains(savedCharacter) ? savedCharacter : "Pitfall Harry";
            string savedSpeedChoice = NormalizeSpeedChoice(saved.Speed);
            _speedPercent = Math.Clamp(saved.SpeedPercent ?? PresetSpeedPercent(savedSpeedChoice) ?? 100,
                MinimumSpeedPercent, MaximumSpeedPercent);
            _selectedSpeedCheat = savedSpeedChoice == "Custom" && saved.SpeedPercent is null
                ? "Custom" : SpeedChoiceForPercent(_speedPercent);
            _stClaireMotionPercent = Math.Clamp(saved.StClaireMotionPercent, 0, 100);
            _bottomlessCanteenCheat = saved.BottomlessCanteen;
            _hyperpunchCheat = saved.Hyperpunch;
            _stinkBombsCheat = saved.StinkBombs;
            _pitfall1Cheat = saved.Pitfall1;
            _pitfall2Cheat = saved.Pitfall2;
            if (migratedNativeLabel || migratedCharacterLabel) SaveCheatPreferences();
            CheatPreferencesStatus = migratedNativeLabel
                ? "Saved Native Outfit selection migrated to Native Athlete."
                : migratedCharacterLabel
                    ? "Saved character selection updated to the rig-retarget test option."
                : "Saved cheat selections loaded.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or System.Security.SecurityException)
        {
            CheatPreferencesStatus = $"Saved cheat selections could not be loaded: {error.Message}";
        }
    }

    private void SaveCheatPreferences()
    {
        try
        {
            var saved = new SavedCheatPreferences
            {
                Character = _selectedCharacterCheat,
                Speed = _selectedSpeedCheat,
                SpeedPercent = _speedPercent,
                StClaireMotionPercent = (int)_stClaireMotionPercent,
                BottomlessCanteen = _bottomlessCanteenCheat,
                Hyperpunch = _hyperpunchCheat,
                StinkBombs = _stinkBombsCheat,
                Pitfall1 = _pitfall1Cheat,
                Pitfall2 = _pitfall2Cheat
            };
            File.WriteAllText(_cheatPreferencesPath, JsonSerializer.Serialize(saved, new JsonSerializerOptions { WriteIndented = true }));
            CheatPreferencesStatus = "Cheat selections saved beside Gizmo 86.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            CheatPreferencesStatus = $"Could not save cheat selections: {error.Message}";
        }
    }

    private void LoadSpeedrunTimerState()
    {
        try
        {
            if (!File.Exists(_speedrunTimerPath)) return;
            SavedSpeedrunTimerState saved = JsonSerializer.Deserialize<SavedSpeedrunTimerState>(
                File.ReadAllText(_speedrunTimerPath)) ?? new();
            _globalTimerEnabled = saved.GlobalEnabled;
            _levelSplitsEnabled = saved.LevelSplitsEnabled;
            _globalElapsedTicks = Math.Max(0, saved.GlobalElapsedTicks);
            _pendingResumeLevelCrc = saved.ActiveLevelCrc;
            _pendingResumeSplitVisit = saved.ActiveSplitVisitNumber;
            _pendingResumeGameProcessId = saved.GameProcessId;
            foreach (SavedLevelSplit split in saved.Splits ?? [])
            {
                if (split.LevelCrc == 0) continue;
                LevelSplits.Add(new SpeedrunLevelSplit(LevelSplits.Count + 1, split.LevelCrc,
                    string.IsNullOrWhiteSpace(split.LevelName) ? PcLevelNames.Resolve(split.LevelCrc) : split.LevelName,
                    Math.Max(0, split.ElapsedTicks)));
            }
            OnPropertyChanged(nameof(GlobalTimerEnabled));
            OnPropertyChanged(nameof(LevelSplitsEnabled));
            OnPropertyChanged(nameof(GlobalElapsedTicks));
            OnPropertyChanged(nameof(GlobalElapsedText));
            OnPropertyChanged(nameof(HasLevelSplits));
            OnPropertyChanged(nameof(NoLevelSplits));
            OnPropertyChanged(nameof(GlobalTimerStateText));
            OnPropertyChanged(nameof(LevelSplitsStateText));
            UpdateSpeedrunTimerStatus();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or System.Security.SecurityException)
        {
            _speedrunTimerSaveError = $"Saved timer data could not be loaded: {error.Message}";
            UpdateSpeedrunTimerStatus();
        }
    }

    private void SaveSpeedrunTimerState()
    {
        try
        {
            string temporaryPath = _speedrunTimerPath + ".tmp";
            SpeedrunLevelSplit? resumeSplit = _activeLevelSplit ?? _suspendedLevelSplit;
            var saved = new SavedSpeedrunTimerState
            {
                GlobalEnabled = _globalTimerEnabled,
                LevelSplitsEnabled = _levelSplitsEnabled,
                GlobalElapsedTicks = Math.Max(0, _globalElapsedTicks),
                ActiveLevelCrc = resumeSplit?.LevelCrc,
                ActiveSplitVisitNumber = resumeSplit?.VisitNumber,
                GameProcessId = _activeLevelSplit is not null ? _timerGameProcessId : _suspendedGameProcessId,
                Splits = LevelSplits.Select(split => new SavedLevelSplit
                {
                    LevelCrc = split.LevelCrc,
                    LevelName = split.LevelName,
                    ElapsedTicks = split.ElapsedTicks
                }).ToList()
            };
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(saved,
                new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporaryPath, _speedrunTimerPath, overwrite: true);
            _speedrunTimerSaveError = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            _speedrunTimerSaveError = $"Timer data could not be saved: {error.Message}";
        }
        UpdateSpeedrunTimerStatus();
    }

    private void RefreshSpeedrunTimers(bool accrue = true)
    {
        long now = Stopwatch.GetTimestamp();
        bool inGameplay = _hasMatchingRunningGame && _runtimeTelemetryLastReadSucceeded &&
            _currentLevelCrc is not null && CurrentLevelIsFresh;
        bool changed = false;

        if (!inGameplay)
        {
            if (_activeLevelSplit is not null)
            {
                _activeLevelSplit.IsActive = false;
                _suspendedLevelSplit = _activeLevelSplit;
                _suspendedLevelCrc = _timerLevelCrc;
                _suspendedGameProcessId = _timerGameProcessId;
                _suspendedAtTimestamp = now;
                _activeLevelSplit = null;
                changed = true;
            }
            if (_timerWasInGameplay || _lastSpeedrunTimestamp != 0) changed = true;
            _timerWasInGameplay = false;
            _timerLevelCrc = null;
            _timerGameProcessId = null;
            _lastSpeedrunTimestamp = 0;
            UpdateSpeedrunTimerStatus();
            OnPropertyChanged(nameof(GlobalTimerStateText));
            OnPropertyChanged(nameof(LevelSplitsStateText));
            if (changed) SaveSpeedrunTimerState();
            return;
        }

        uint levelCrc = _currentLevelCrc!.Value;
        bool enteredOrChangedLevel = !_timerWasInGameplay || _timerLevelCrc != levelCrc;
        if (enteredOrChangedLevel)
        {
            if (_activeLevelSplit is not null) _activeLevelSplit.IsActive = false;
            _activeLevelSplit = null;
            _timerWasInGameplay = true;
            _timerLevelCrc = levelCrc;
            _timerGameProcessId = _runtimeTelemetryProcessId;
            _lastSpeedrunTimestamp = now;
            if (_levelSplitsEnabled && !TryResumeSavedSplit(levelCrc) && !TryResumeSuspendedSplit(levelCrc))
                StartLevelSplit(levelCrc);
            else if (!_levelSplitsEnabled)
                ClearSuspendedSplit();
            _pendingResumeLevelCrc = null;
            _pendingResumeSplitVisit = null;
            _pendingResumeGameProcessId = null;
            changed = true;
        }
        else
        {
            if (accrue && _lastSpeedrunTimestamp != 0)
            {
                long delta = Math.Max(0, Stopwatch.GetElapsedTime(_lastSpeedrunTimestamp, now).Ticks);
                if (_globalTimerEnabled && delta > 0)
                {
                    _globalElapsedTicks = _globalElapsedTicks > long.MaxValue - delta
                        ? long.MaxValue : _globalElapsedTicks + delta;
                    changed = true;
                    OnPropertyChanged(nameof(GlobalElapsedTicks));
                    OnPropertyChanged(nameof(GlobalElapsedText));
                }
                if (_levelSplitsEnabled && _activeLevelSplit is not null && delta > 0)
                {
                    _activeLevelSplit.AddElapsed(delta);
                    changed = true;
                }
            }

            if (_levelSplitsEnabled && _activeLevelSplit is null)
            {
                StartLevelSplit(levelCrc);
                changed = true;
            }
            else if (!_levelSplitsEnabled && _activeLevelSplit is not null)
            {
                _activeLevelSplit.IsActive = false;
                _activeLevelSplit = null;
                ClearSuspendedSplit();
                changed = true;
            }
            _lastSpeedrunTimestamp = now;
        }

        UpdateSpeedrunTimerStatus();
        OnPropertyChanged(nameof(GlobalTimerStateText));
        OnPropertyChanged(nameof(LevelSplitsStateText));
        if (changed) SaveSpeedrunTimerState();
    }

    private void StartLevelSplit(uint levelCrc)
    {
        _activeLevelSplit = new SpeedrunLevelSplit(LevelSplits.Count + 1, levelCrc,
            PcLevelNames.Resolve(levelCrc)) { IsActive = true };
        LevelSplits.Add(_activeLevelSplit);
        OnPropertyChanged(nameof(HasLevelSplits));
        OnPropertyChanged(nameof(NoLevelSplits));
    }

    private bool TryResumeSavedSplit(uint levelCrc)
    {
        if (_pendingResumeLevelCrc != levelCrc || _pendingResumeGameProcessId != _runtimeTelemetryProcessId ||
            _pendingResumeSplitVisit is not int visit)
            return false;
        SpeedrunLevelSplit? split = LevelSplits.FirstOrDefault(item => item.VisitNumber == visit && item.LevelCrc == levelCrc);
        if (split is null) return false;
        split.IsActive = true;
        _activeLevelSplit = split;
        return true;
    }

    private bool TryResumeSuspendedSplit(uint levelCrc)
    {
        if (_suspendedLevelSplit is null || _suspendedLevelCrc != levelCrc ||
            _suspendedGameProcessId != _runtimeTelemetryProcessId || _suspendedAtTimestamp == 0 ||
            Stopwatch.GetElapsedTime(_suspendedAtTimestamp) >= TimeSpan.FromSeconds(3))
        {
            ClearSuspendedSplit();
            return false;
        }
        _activeLevelSplit = _suspendedLevelSplit;
        _activeLevelSplit.IsActive = true;
        ClearSuspendedSplit();
        return true;
    }

    private void ClearSuspendedSplit()
    {
        _suspendedLevelSplit = null;
        _suspendedLevelCrc = null;
        _suspendedGameProcessId = null;
        _suspendedAtTimestamp = 0;
    }

    private void ClearGlobalTimer()
    {
        RefreshSpeedrunTimers();
        _globalElapsedTicks = 0;
        OnPropertyChanged(nameof(GlobalElapsedTicks));
        OnPropertyChanged(nameof(GlobalElapsedText));
        SaveSpeedrunTimerState();
    }

    private void ClearLevelSplits()
    {
        RefreshSpeedrunTimers();
        _activeLevelSplit = null;
        ClearSuspendedSplit();
        LevelSplits.Clear();
        OnPropertyChanged(nameof(HasLevelSplits));
        OnPropertyChanged(nameof(NoLevelSplits));
        if (_levelSplitsEnabled && _timerWasInGameplay && _timerLevelCrc is uint crc)
        {
            StartLevelSplit(crc);
            _lastSpeedrunTimestamp = Stopwatch.GetTimestamp();
        }
        SaveSpeedrunTimerState();
    }

    private void UpdateSpeedrunTimerStatus()
    {
        string status = _speedrunTimerSaveError ??
            (!_globalTimerEnabled && !_levelSplitsEnabled
                ? "Timers are off. Existing totals and splits remain saved until you clear them."
                : !_timerWasInGameplay
                    ? "Enabled timers are saved. They pause during loading and wait for a loaded level."
                    : _globalTimerEnabled && _levelSplitsEnabled
                        ? "Global timer and current level split are running."
                        : _globalTimerEnabled
                            ? "Global timer is running; per-level splits are off."
                            : "Per-level split is running; global timer is off.");
        SpeedrunTimerStatus = status;
    }

    private object CreateSpeedrunTimerStatus() => new
    {
        globalEnabled = _globalTimerEnabled,
        globalElapsed = GlobalElapsedText,
        globalElapsedTicks = _globalElapsedTicks,
        splitsEnabled = _levelSplitsEnabled,
        currentLevel = CurrentLevelName,
        currentLevelCrc = CurrentLevelCrc,
        currentLevelFresh = CurrentLevelIsFresh,
        splits = LevelSplits.Select(split => new
        {
            visit = split.VisitNumber,
            level = split.LevelName,
            levelCrc = split.CrcLabel,
            elapsed = split.ElapsedText,
            active = split.IsActive
        }).ToArray()
    };

    private GizmoControlResponse HandleSpeedrunTimerRequest(string? target, string? operation)
    {
        string normalizedTarget = target?.Trim().ToLowerInvariant() ?? "all";
        string normalizedOperation = operation?.Trim().ToLowerInvariant() ?? "status";
        if (normalizedOperation is "read") normalizedOperation = "status";
        if (normalizedTarget is not ("global" or "splits" or "all"))
            return new(false, "Timer target must be global, splits, or all.");

        switch (normalizedOperation)
        {
            case "status":
                break;
            case "enable":
            case "on":
                if (normalizedTarget is "global" or "all") GlobalTimerEnabled = true;
                if (normalizedTarget is "splits" or "all") LevelSplitsEnabled = true;
                break;
            case "disable":
            case "off":
                if (normalizedTarget is "global" or "all") GlobalTimerEnabled = false;
                if (normalizedTarget is "splits" or "all") LevelSplitsEnabled = false;
                break;
            case "clear":
                if (normalizedTarget is "global" or "all") ClearGlobalTimer();
                if (normalizedTarget is "splits" or "all") ClearLevelSplits();
                break;
            default:
                return new(false, "Timer operation must be status, enable, disable, or clear.");
        }

        return new(true, normalizedOperation == "status"
            ? "Speedrun timer status."
            : "Speedrun timer settings updated.", CreateSpeedrunTimerStatus());
    }

    private sealed class SavedCheatPreferences
    {
        public string Character { get; init; } = "Pitfall Harry";
        public string Speed { get; init; } = "Normal (100%)";
        public int? SpeedPercent { get; init; }
        public int StClaireMotionPercent { get; init; } = 100;
        public bool BottomlessCanteen { get; init; }
        public bool Hyperpunch { get; init; }
        public bool StinkBombs { get; init; }
        public bool Pitfall1 { get; init; }
        public bool Pitfall2 { get; init; }
    }
    private sealed class SavedSpeedrunTimerState
    {
        public bool GlobalEnabled { get; init; }
        public bool LevelSplitsEnabled { get; init; }
        public long GlobalElapsedTicks { get; init; }
        public uint? ActiveLevelCrc { get; init; }
        public int? ActiveSplitVisitNumber { get; init; }
        public int? GameProcessId { get; init; }
        public List<SavedLevelSplit> Splits { get; init; } = [];
    }
    private sealed class SavedLevelSplit
    {
        public uint LevelCrc { get; init; }
        public string LevelName { get; init; } = "";
        public long ElapsedTicks { get; init; }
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

    private static int? FindRunningGameProcessId(string executablePath)
    {
        string processName = Path.GetFileNameWithoutExtension(executablePath);
        foreach (Process running in Process.GetProcessesByName(processName))
        {
            using (running)
            {
                try
                {
                    if (string.Equals(Path.GetFullPath(running.MainModule?.FileName ?? ""),
                            Path.GetFullPath(executablePath), StringComparison.OrdinalIgnoreCase))
                        return running.Id;
                }
                catch (Win32Exception)
                {
                    // An inaccessible process is not an attachable target; the writer performs
                    // its own exact-path and executable-fingerprint checks before any write.
                }
                catch (InvalidOperationException) { }
            }
        }
        return null;
    }

    private void QueueRuntimeTelemetryRead(int? processId, string? executablePath)
    {
        bool targetChanged = processId != _runtimeTelemetryProcessId ||
            !string.Equals(executablePath, _runtimeTelemetryExecutablePath, StringComparison.OrdinalIgnoreCase);
        if (targetChanged)
        {
            _runtimeTelemetryProcessId = processId;
            _runtimeTelemetryExecutablePath = executablePath;
            _runtimeTelemetryGeneration++;
            _runtimeTelemetryLastReadSucceeded = false;
            _currentLevelCrc = null;
            _lastRuntimeTelemetry = null;
            _lastRuntimeTelemetryAt = null;
            OnPropertyChanged(nameof(CurrentLevel));
            OnPropertyChanged(nameof(CurrentLevelName));
            OnPropertyChanged(nameof(CurrentLevelCrc));
            OnPropertyChanged(nameof(CurrentLevelIsFresh));
            OnPropertyChanged(nameof(HarryX));
            OnPropertyChanged(nameof(HarryY));
            OnPropertyChanged(nameof(HarryZ));
        }

        if (processId is not int targetProcessId || string.IsNullOrWhiteSpace(executablePath) ||
            _runtimeTelemetryReadPending)
            return;

        _runtimeTelemetryReadPending = true;
        _ = ReadRuntimeTelemetryForMonitorAsync(targetProcessId, executablePath, _runtimeTelemetryGeneration);
    }

    private async Task ReadRuntimeTelemetryForMonitorAsync(int processId, string executablePath, int generation)
    {
        try
        {
            PcRuntimeTelemetryResult result = await PcLaunchCheatService.ReadRuntimeTelemetryAsync(processId, executablePath);
            if (generation != _runtimeTelemetryGeneration)
                return;
            if (!result.Success || result.Telemetry is not { } telemetry)
            {
                _runtimeTelemetryLastReadSucceeded = false;
                OnPropertyChanged(nameof(CurrentLevelIsFresh));
                return;
            }

            string? previous = CurrentLevel;
            _runtimeTelemetryLastReadSucceeded = true;
            _lastRuntimeTelemetry = telemetry;
            _lastRuntimeTelemetryAt = DateTimeOffset.UtcNow;
            if (_currentLevelCrc != telemetry.CurrentLevelCrc)
            {
                _currentLevelCrc = telemetry.CurrentLevelCrc;
                OnPropertyChanged(nameof(CurrentLevel));
                OnPropertyChanged(nameof(CurrentLevelName));
                OnPropertyChanged(nameof(CurrentLevelCrc));
                CurrentLevelChanged?.Invoke(previous, CurrentLevel!);
                RecordGizmoAction("current_level_changed", "completed", "changed",
                    Guid.NewGuid().ToString("N"), executablePath, processId,
                    new { previous, current = CurrentLevel, currentLevelCrc = telemetry.CurrentLevelCrc });
            }
            OnPropertyChanged(nameof(CurrentLevelIsFresh));
            OnPropertyChanged(nameof(HarryX));
            OnPropertyChanged(nameof(HarryY));
            OnPropertyChanged(nameof(HarryZ));
        }
        finally
        {
            _runtimeTelemetryReadPending = false;
            OnPropertyChanged(nameof(CurrentLevelIsFresh));
        }
    }

    private void RefreshLiveCheatAvailability()
    {
        GameInstallLocation? location = LocateGameInstall();
        string? executablePath = location?.IsPlausible == true
            ? Path.Combine(location.GameDirectory, GameInstallLocation.ExecutableName)
            : null;
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        bool found = processId is not null;
        QueueRuntimeTelemetryRead(processId, executablePath);
        if (processId is int runningProcessId && executablePath is not null)
        {
            _characterMonitorProcessId = runningProcessId;
            _characterMonitorExecutablePath = executablePath;
        }
        else
        {
            _characterMonitorProcessId = null;
            _characterMonitorExecutablePath = null;
            ResetCharacterMismatch();
        }
        if (!Set(ref _hasMatchingRunningGame, found)) return;
        OnPropertyChanged(nameof(CanChangeGameInstall));
        OnPropertyChanged(nameof(CanRunLaunchAction));
        OnPropertyChanged(nameof(LaunchButtonText));
        OnPropertyChanged(nameof(LaunchHint));
        ((Relay)LaunchGameCommand).Raise();
        OnPropertyChanged(nameof(CanApplyCharacterModel));
        ((Relay)ApplyCharacterModelCommand).Raise();
        OnPropertyChanged(nameof(CanReadLiveResourceAmounts));
        OnPropertyChanged(nameof(CanEditLiveResourceAmounts));
        ((Relay)ReadLiveResourceAmountsCommand).Raise();
        OnPropertyChanged(nameof(CanReadLiveIdolCount));
        OnPropertyChanged(nameof(CanEditLiveIdolCount));
        OnPropertyChanged(nameof(CanSetLiveIdolCount));
        ((Relay)ReadLiveIdolCountCommand).Raise();
        ((Relay)SetLiveIdolCountCommand).Raise();
        OnPropertyChanged(nameof(CanReadLiveMoveUnlocks));
        OnPropertyChanged(nameof(CanChangeLiveMoveUnlocks));
        ((Relay)ReadLiveMoveUnlocksCommand).Raise();
        OnPropertyChanged(nameof(CanReadLiveInventory));
        OnPropertyChanged(nameof(CanChangeLiveInventory));
        ((Relay)ReadLiveInventoryCommand).Raise();
        if (!found)
        {
            _liveResourceAmountsLoaded = false;
            _liveResourceApplyDelay?.Cancel();
            OnPropertyChanged(nameof(CanEditLiveResourceAmounts));
            LiveResourceStatus = "Pitfall is closed. Start it and read the current amounts before editing.";
            _liveIdolCountLoaded = false;
            OnPropertyChanged(nameof(CanEditLiveIdolCount));
            OnPropertyChanged(nameof(CanSetLiveIdolCount));
            LiveIdolCountStatus = "Pitfall is closed. Start it and read the idol count before editing.";
            _liveMoveUnlocksLoaded = false;
            ResetLiveMoveUnlockRows();
            LiveMoveUnlockStatus = "Pitfall is closed. Start it and read the player ability flags before changing them.";
            _liveInventoryLoaded = false;
            foreach (LiveInventoryItemRow row in LiveInventoryItems) row.Reset();
            LiveInventoryStatus = "Pitfall is closed. Start it to read and change inventory.";
        }
        else
        {
            LiveResourceStatus = "Pitfall is running. Read the current amounts to enable live editing.";
            LiveIdolCountStatus = "Pitfall is running. Enter stable gameplay, then read the idol count.";
            LiveMoveUnlockStatus = "Pitfall is running. Enter gameplay and read the player ability flags.";
            LiveInventoryStatus = "Pitfall is running. Enter stable gameplay and read inventory first.";
        }
        UpdateLiveMoveUnlockControls();
        OnPropertyChanged(nameof(CanChangeLiveInventory));
        RaiseLiveInventoryCommands();
        if (!IsPitfallRunning && !_isApplyingLiveCheats)
            LiveCheatStatus = found
                ? "Pitfall is running. Cheat selection changes apply automatically."
                : "No matching Pitfall process is running. Saved cheat selections will be applied at the next Gizmo launch.";
    }

    private async Task MonitorSelectedCharacterAsync(int processId, string executablePath)
    {
        string target = _selectedCharacterCheat;
        if (target is "Pitfall Harry" or "None" || _isCheckingSelectedCharacter ||
            _isApplyingLaunchCheats || IsApplyingLiveCheats)
        {
            if (target is "Pitfall Harry" or "None") ResetCharacterMismatch();
            return;
        }

        _isCheckingSelectedCharacter = true;
        try
        {
            PcActiveCharacterSnapshot? active = await PcLaunchCheatService.ReadActiveCharacterAsync(
                processId, executablePath);
            if (_selectedCharacterCheat != target || _isApplyingLaunchCheats || IsApplyingLiveCheats ||
                FindRunningGameProcessId(executablePath) != processId)
            {
                ResetCharacterMismatch();
                return;
            }

            if (active is null || active.Name == target)
            {
                ResetCharacterMismatch();
                return;
            }

            bool sameMismatch = _characterMismatchProcessId == processId &&
                _characterMismatchTarget == target &&
                _characterMismatchActorAddress == active.ActorAddress &&
                _characterMismatchResourceAddress == active.ResourceAddress &&
                _characterMismatchResourceKey == active.ResourceKey;
            if (sameMismatch)
            {
                _characterMismatchSamples++;
            }
            else
            {
                _characterMismatchProcessId = processId;
                _characterMismatchTarget = target;
                _characterMismatchActorAddress = active.ActorAddress;
                _characterMismatchResourceAddress = active.ResourceAddress;
                _characterMismatchResourceKey = active.ResourceKey;
                _characterMismatchSamples = 1;
            }

            bool sameRestoreAttempt = _lastCharacterRestoreProcessId == processId &&
                _lastCharacterRestoreTarget == target &&
                _lastCharacterRestoreActorAddress == active.ActorAddress &&
                _lastCharacterRestoreResourceAddress == active.ResourceAddress &&
                _lastCharacterRestoreResourceKey == active.ResourceKey;
            if (_characterMismatchSamples < 2 ||
                (sameRestoreAttempt && DateTime.UtcNow < _nextCharacterRestoreUtc))
                return;

            _characterMismatchSamples = 0;
            _lastCharacterRestoreProcessId = processId;
            _lastCharacterRestoreTarget = target;
            _lastCharacterRestoreActorAddress = active.ActorAddress;
            _lastCharacterRestoreResourceAddress = active.ResourceAddress;
            _lastCharacterRestoreResourceKey = active.ResourceKey;
            _nextCharacterRestoreUtc = DateTime.UtcNow.AddSeconds(10);
            string correlationId = Guid.NewGuid().ToString("N");
            object details = new
            {
                requestedCharacter = target,
                observedCharacter = active.Name,
                active.ResourceKey,
                active.ActorAddress,
                active.ResourceAddress
            };
            RecordGizmoAction("character_area_transition_restore", "started", "pending", correlationId,
                executablePath, processId, details);
            LiveCheatStatus = $"Pitfall reset the player to {active.Name}; restoring {target}…";
            await ApplyLiveCheatsAsync();
            RecordGizmoAction("character_area_transition_restore", "completed",
                ClassifyLiveCheatResult(LiveCheatStatus), correlationId, executablePath, processId,
                new { requestedCharacter = target, observedCharacter = active.Name, result = LiveCheatStatus });
        }
        finally
        {
            _isCheckingSelectedCharacter = false;
        }
    }

    private void ResetCharacterMismatch()
    {
        _characterMismatchSamples = 0;
        _characterMismatchProcessId = 0;
        _characterMismatchTarget = null;
        _characterMismatchActorAddress = 0;
        _characterMismatchResourceAddress = 0;
        _characterMismatchResourceKey = 0;
        _lastCharacterRestoreProcessId = 0;
        _lastCharacterRestoreTarget = null;
        _lastCharacterRestoreActorAddress = 0;
        _lastCharacterRestoreResourceAddress = 0;
        _lastCharacterRestoreResourceKey = 0;
        _nextCharacterRestoreUtc = DateTime.MinValue;
    }

    public void Dispose()
    {
        RefreshSpeedrunTimers();
        SaveSpeedrunTimerState();
        CharacterPreview.Dispose();
        _liveGameMonitor.Stop();
        _characterMonitor.Stop();
        _speedApplyTimer.Stop();
        if (_speedSelectionPending) ApplySettledSpeedSelection();
        _liveResourceApplyDelay?.Cancel();
    }
    public void ToggleLargeAddressAware()
    {
        GameInstallLocation? location = LocateGameInstall();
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
        GameInstallLocation? location = LocateGameInstall();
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
    public sealed class LiveMoveUnlockRow(string id, string name,
        Action<LiveMoveUnlockRow, bool> requestChange) : INotifyPropertyChanged
    {
        private bool? _unlocked;
        private bool _canToggle;
        public string Id { get; } = id;
        public string Name { get; } = name;
        public bool? Unlocked
        {
            get => _unlocked;
            set
            {
                if (_unlocked == value) return;
                if (value is not bool requested || !_canToggle)
                {
                    PropertyChanged?.Invoke(this, new(nameof(Unlocked)));
                    return;
                }
                _unlocked = requested;
                PropertyChanged?.Invoke(this, new(nameof(Unlocked)));
                PropertyChanged?.Invoke(this, new(nameof(StateText)));
                requestChange(this, requested);
            }
        }
        public bool CanToggle => _canToggle;
        public string StateText => _unlocked switch
        {
            true => "Unlocked",
            false => "Locked",
            null => "Unknown",
        };
        public event PropertyChangedEventHandler? PropertyChanged;

        internal void SetState(bool? unlocked, bool canToggle)
        {
            bool valueChanged = _unlocked != unlocked;
            bool enabledChanged = _canToggle != canToggle;
            _unlocked = unlocked;
            _canToggle = canToggle;
            if (valueChanged)
            {
                PropertyChanged?.Invoke(this, new(nameof(Unlocked)));
                PropertyChanged?.Invoke(this, new(nameof(StateText)));
            }
            if (enabledChanged) PropertyChanged?.Invoke(this, new(nameof(CanToggle)));
        }

        internal void SetToggleEnabled(bool enabled)
        {
            enabled &= _unlocked.HasValue;
            if (_canToggle == enabled) return;
            _canToggle = enabled;
            PropertyChanged?.Invoke(this, new(nameof(CanToggle)));
        }
    }
    public sealed class LiveInventoryItemRow(string id, string name) : INotifyPropertyChanged
    {
        private bool? _owned;
        public string Id { get; } = id;
        public string Name { get; } = name;
        public bool? Owned => _owned;
        public string StateText => _owned switch { true => "Owned", false => "Not owned", null => "Not read" };
        public System.Windows.Input.ICommand AddCommand { get; internal set; } = null!;
        public System.Windows.Input.ICommand RemoveCommand { get; internal set; } = null!;
        public event PropertyChangedEventHandler? PropertyChanged;

        internal void SetOwned(bool owned)
        {
            if (_owned == owned) return;
            _owned = owned;
            PropertyChanged?.Invoke(this, new(nameof(Owned)));
            PropertyChanged?.Invoke(this, new(nameof(StateText)));
            RaiseCommands();
        }

        internal void Reset()
        {
            if (_owned is null) return;
            _owned = null;
            PropertyChanged?.Invoke(this, new(nameof(Owned)));
            PropertyChanged?.Invoke(this, new(nameof(StateText)));
            RaiseCommands();
        }

        internal void RaiseCommands()
        {
            if (AddCommand is Relay add) add.Raise();
            if (RemoveCommand is Relay remove) remove.Raise();
        }
    }
    private sealed class Relay(Action action, Func<bool> canExecute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute();
        public void Execute(object? parameter) { if (canExecute()) action(); }
        public void Raise() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}

internal sealed record WindowsDesktopRecoveryRect(int Left, int Top, int Right, int Bottom);
internal sealed record WindowsDesktopRecoveryWindowHit(string ClassName, int? ProcessId);
internal sealed record WindowsDesktopRecoverySnapshot(
    bool? ClipCursorReset,
    int? ClipCursorError,
    WindowsDesktopRecoveryRect? CursorClip,
    WindowsDesktopRecoveryRect? VirtualDesktop,
    bool? ClipCoversVirtualDesktop,
    bool? CaptureReleaseSucceeded,
    bool? CaptureRemainsOnGizmoThread,
    bool TaskbarFound,
    bool? TaskbarResponded,
    bool? TaskbarEnabled,
    bool? TaskbarVisible,
    WindowsDesktopRecoveryRect? TaskbarRectangle,
    IReadOnlyList<WindowsDesktopRecoveryWindowHit> WindowsHitAtTaskbarPoints);
internal sealed record WindowsLiveDesktopProbe(
    string Sample,
    int GameProcessId,
    bool GameProcessRunning,
    long? GameWindowHandle,
    string? GameWindowClass,
    WindowsDesktopRecoveryRect? GameWindowRectangle,
    bool? GameWindowTopmost,
    long? ForegroundWindowHandle,
    string? ForegroundWindowClass,
    int? ForegroundProcessId,
    WindowsDesktopRecoverySnapshot Desktop);

internal static class WindowsDesktopRecovery
{
    private const uint WmCancelMode = 0x001F;
    private const uint WmNull = 0x0000;
    private const uint SmtoBlock = 0x0001;
    private const uint SmtoAbortIfHung = 0x0002;
    private const uint SmtoErrorOnExit = 0x0020;
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;
    private const int GwlExStyle = -20;
    private const long WsExTopmost = 0x00000008;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool ClipCursor(IntPtr rect);

    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, UIntPtr wParam,
        IntPtr lParam, uint flags, uint timeoutMilliseconds, out UIntPtr result);

    [DllImport("user32.dll", EntryPoint = "GetClipCursor", ExactSpelling = true, SetLastError = true)]
    private static extern bool GetClipCursor(out NativeRect rect);

    [DllImport("user32.dll", EntryPoint = "GetSystemMetrics", ExactSpelling = true)]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll", EntryPoint = "FindWindowW", ExactSpelling = true, SetLastError = true,
        CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string? windowName);

    [DllImport("user32.dll", EntryPoint = "GetWindowRect", ExactSpelling = true, SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

    [DllImport("user32.dll", EntryPoint = "IsWindowEnabled", ExactSpelling = true)]
    private static extern bool IsWindowEnabled(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "IsWindowVisible", ExactSpelling = true)]
    private static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "WindowFromPoint", ExactSpelling = true)]
    private static extern IntPtr WindowFromPoint(NativePoint point);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, System.Text.StringBuilder className, int maximumCount);

    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId", ExactSpelling = true, SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", EntryPoint = "GetCapture", ExactSpelling = true)]
    private static extern IntPtr GetCapture();

    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow", ExactSpelling = true)]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);

    public static WindowsDesktopRecoverySnapshot? ReleaseGamePointer(Process? process = null)
    {
        if (!OperatingSystem.IsWindows()) return null;

        bool clipCursorReset = ClipCursor(IntPtr.Zero);
        int clipCursorError = clipCursorReset ? 0 : Marshal.GetLastWin32Error();
        if (process is not null)
        {
            try
            {
                process.Refresh();
                IntPtr window = process.MainWindowHandle;
                if (window != IntPtr.Zero)
                    _ = SendMessageTimeout(window, WmCancelMode, UIntPtr.Zero, IntPtr.Zero,
                        SmtoBlock | SmtoAbortIfHung, 100, out _);
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or NotSupportedException)
            {
                // The process may have exited between the pointer reset and window lookup.
            }
        }

        bool captureReleaseSucceeded = ReleaseCapture();
        bool captureRemains = GetCapture() != IntPtr.Zero;
        return CaptureDesktopState(clipCursorReset, clipCursorError, captureReleaseSucceeded, captureRemains);
    }

    public static WindowsLiveDesktopProbe? CaptureLiveProbe(Process process, string sample)
    {
        if (!OperatingSystem.IsWindows()) return null;

        process.Refresh();
        bool gameRunning = !process.HasExited;
        int processId = process.Id;
        IntPtr gameWindow = gameRunning ? process.MainWindowHandle : IntPtr.Zero;
        var gameWindowInfo = ReadWindowIdentity(gameWindow);
        WindowsDesktopRecoveryRect? gameRectangle = gameWindow != IntPtr.Zero &&
            GetWindowRect(gameWindow, out NativeRect rect) ? ToRecord(rect) : null;
        bool? gameTopmost = gameWindow != IntPtr.Zero
            ? (GetWindowLongPtr(gameWindow, GwlExStyle).ToInt64() & WsExTopmost) != 0
            : null;

        IntPtr foregroundWindow = GetForegroundWindow();
        var foregroundInfo = ReadWindowIdentity(foregroundWindow);
        return new WindowsLiveDesktopProbe(sample, processId, gameRunning,
            gameWindow == IntPtr.Zero ? null : gameWindow.ToInt64(), gameWindowInfo.ClassName,
            gameRectangle, gameTopmost,
            foregroundWindow == IntPtr.Zero ? null : foregroundWindow.ToInt64(),
            foregroundInfo.ClassName, foregroundInfo.ProcessId,
            CaptureDesktopState(null, null, null, null));
    }

    private static WindowsDesktopRecoverySnapshot CaptureDesktopState(
        bool? clipCursorReset, int? clipCursorError, bool? captureReleaseSucceeded, bool? captureRemains)
    {
        bool clipRead = GetClipCursor(out NativeRect clipRect);
        var clip = clipRead ? ToRecord(clipRect) : null;
        int left = GetSystemMetrics(SmXVirtualScreen);
        int top = GetSystemMetrics(SmYVirtualScreen);
        int width = GetSystemMetrics(SmCxVirtualScreen);
        int height = GetSystemMetrics(SmCyVirtualScreen);
        var virtualDesktop = width > 0 && height > 0
            ? new WindowsDesktopRecoveryRect(left, top, left + width, top + height)
            : null;
        bool? clipCoversDesktop = clip is not null && virtualDesktop is not null
            ? clip == virtualDesktop
            : null;

        IntPtr taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero)
            return new WindowsDesktopRecoverySnapshot(clipCursorReset, clipCursorError, clip, virtualDesktop,
                clipCoversDesktop, captureReleaseSucceeded, captureRemains, false, null, null, null, null, []);

        bool taskbarResponded = SendMessageTimeout(taskbar, WmNull, UIntPtr.Zero, IntPtr.Zero,
            SmtoAbortIfHung | SmtoErrorOnExit, 150, out _) != IntPtr.Zero;
        bool taskbarRectRead = GetWindowRect(taskbar, out NativeRect taskbarRect);
        var taskbarBounds = taskbarRectRead ? ToRecord(taskbarRect) : null;
        var hitTests = new List<WindowsDesktopRecoveryWindowHit>();
        if (taskbarRectRead)
        {
            int taskbarWidth = taskbarRect.Right - taskbarRect.Left;
            int taskbarHeight = taskbarRect.Bottom - taskbarRect.Top;
            foreach (int fraction in new[] { 1, 2, 3 })
            {
                var point = new NativePoint
                {
                    X = taskbarRect.Left + (int)((long)taskbarWidth * fraction / 4),
                    Y = taskbarRect.Top + taskbarHeight / 2
                };
                IntPtr hit = WindowFromPoint(point);
                if (hit == IntPtr.Zero)
                {
                    hitTests.Add(new WindowsDesktopRecoveryWindowHit("<none>", null));
                    continue;
                }

                var className = new System.Text.StringBuilder(128);
                _ = GetClassName(hit, className, className.Capacity);
                _ = GetWindowThreadProcessId(hit, out uint processId);
                hitTests.Add(new WindowsDesktopRecoveryWindowHit(className.ToString(),
                    processId == 0 ? null : checked((int)processId)));
            }
        }

        return new WindowsDesktopRecoverySnapshot(clipCursorReset, clipCursorError, clip, virtualDesktop,
            clipCoversDesktop, captureReleaseSucceeded, captureRemains, true, taskbarResponded,
            IsWindowEnabled(taskbar), IsWindowVisible(taskbar), taskbarBounds, hitTests);
    }

    private static WindowsDesktopRecoveryRect ToRecord(NativeRect rect) =>
        new(rect.Left, rect.Top, rect.Right, rect.Bottom);

    private static WindowsDesktopRecoveryWindowHit ReadWindowIdentity(IntPtr window)
    {
        if (window == IntPtr.Zero) return new WindowsDesktopRecoveryWindowHit("<none>", null);
        var className = new System.Text.StringBuilder(128);
        _ = GetClassName(window, className, className.Capacity);
        _ = GetWindowThreadProcessId(window, out uint processId);
        return new WindowsDesktopRecoveryWindowHit(className.ToString(),
            processId == 0 ? null : checked((int)processId));
    }
}

public sealed class UnavailableGameSettingsStore : IGameSettingsStore
{
    public GameSettingsRead Read() => GameSettingsRead.Unsupported("This build cannot read the game's settings on this platform.");
}
