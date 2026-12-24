using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Threading;
using Gizmo86.Core.Control;
using Gizmo86.Core.Gameplay;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Memory;

namespace Gizmo86.Desktop.ViewModels;

public sealed record DisplayModeOption(DisplayModeChoice Mode, string Text, string Note);
public sealed record GameResolutionOption(int Index, string Text);
public sealed record DistanceClipRow(int Value, int Minimum, int Maximum, bool RequiresClipping);
public sealed record GamepadDeviceOption(string Value, string Name, Guid InstanceGuid = default, bool IsDetected = false)
{
    public override string ToString() => Name;
}
public sealed record KeyboardBindingOption(int Value, string Name)
{
    public override string ToString() => Name;
}

public sealed class GamepadLayoutInputRow(string key, string kind, string name, int? inputCode = null,
    string friendlyName = "") : INotifyPropertyChanged
{
    private string _reading = "Waiting";
    private string _friendlyName = friendlyName;
    public int? InputCode { get; } = inputCode;
    public string FriendlyName
    {
        get => _friendlyName;
        set
        {
            if (_friendlyName == value) return;
            _friendlyName = value;
            PropertyChanged?.Invoke(this, new(nameof(FriendlyName)));
        }
    }
    public string Key { get; } = key;
    public string Kind { get; } = kind;
    public string Name { get; } = name;
    public string Reading
    {
        get => _reading;
        set
        {
            if (string.Equals(_reading, value, StringComparison.Ordinal)) return;
            _reading = value;
            PropertyChanged?.Invoke(this, new(nameof(Reading)));
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class KeyboardBindingRow(
    int slot, string label, string registryName, IReadOnlyList<KeyboardBindingOption> options,
    int value, bool isEditable) : INotifyPropertyChanged
{
    private int _value = value;
    private KeyboardBindingOption? _selectedKey = options.FirstOrDefault(option => option.Value == value);
    private bool _hasConflict;
    public System.Windows.Input.ICommand? CaptureCommand { get; set; }
    public System.Windows.Input.ICommand? ClearCommand { get; set; }
    public string CaptureText => SelectedKey?.Name ?? "Click to assign";
    public string BindingColor => _hasConflict ? "#FF7777" : "#E7EDF5";
    public void SetConflict(bool value)
    {
        if (_hasConflict == value) return;
        _hasConflict = value;
        PropertyChanged?.Invoke(this, new(nameof(BindingColor)));
    }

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
            PropertyChanged?.Invoke(this, new(nameof(CaptureText)));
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
    private KeyboardBindingOption? _selectedInput = options.FirstOrDefault(option => option.Value == value);
    private bool _hasConflict;
    private string? _capturedDirectionLabel;
    public System.Windows.Input.ICommand? CaptureCommand { get; set; }
    public string CaptureText => SelectedInput is null ? "Click to assign"
        : _capturedDirectionLabel is null ? SelectedInput.Name
        : $"{SelectedInput.Name} · {_capturedDirectionLabel}";
    public string BindingColor => _hasConflict ? "#FF7777" : "#E7EDF5";
    public void SetConflict(bool value)
    {
        if (_hasConflict == value) return;
        _hasConflict = value;
        PropertyChanged?.Invoke(this, new(nameof(BindingColor)));
    }

    public int Slot { get; } = slot;
    public string Label { get; } = label;
    public string RegistryName { get; } = registryName;
    public string SlotText { get; } = registryName;
    public IReadOnlyList<KeyboardBindingOption> Options { get; private set; } = options;
    public void RefreshNames(IReadOnlyList<KeyboardBindingOption> options)
    {
        Options = options;
        _selectedInput = options.FirstOrDefault(option => option.Value == _value);
        _capturedDirectionLabel = null;
        PropertyChanged?.Invoke(this, new(nameof(Options)));
        PropertyChanged?.Invoke(this, new(nameof(SelectedInput)));
        PropertyChanged?.Invoke(this, new(nameof(CaptureText)));
    }
    public void SetCapturedDirectionLabel(string? value)
    {
        if (string.Equals(_capturedDirectionLabel, value, StringComparison.Ordinal)) return;
        _capturedDirectionLabel = value;
        PropertyChanged?.Invoke(this, new(nameof(CaptureText)));
    }
    public bool IsEditable { get; } = isEditable;
    public int Value => _value;
    public KeyboardBindingOption? SelectedInput
    {
        get => _selectedInput;
        set
        {
            if (ReferenceEquals(_selectedInput, value)) return;
            _selectedInput = value;
            _capturedDirectionLabel = null;
            if (value is not null) _value = value.Value;
            PropertyChanged?.Invoke(this, new(nameof(SelectedInput)));
            PropertyChanged?.Invoke(this, new(nameof(CaptureText)));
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
    private readonly Func<IReadOnlyList<DirectInputGamepadDevice>> _enumerateGamepadDevices;
    private readonly Func<IntPtr> _gamepadWindowHandle;
    private readonly Func<MemoryWatchGizmoAction, bool>? _recordGizmoAction;
    private readonly string _cheatPreferencesPath;
    private readonly string _speedrunTimerPath;
    private readonly DispatcherTimer _liveGameMonitor = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _positionMonitor = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly DispatcherTimer _speedrunFrameMonitor = new() { Interval = TimeSpan.FromMilliseconds(4) };
    private readonly DispatcherTimer _characterMonitor = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _speedApplyTimer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private int? _characterMonitorProcessId;
    private string? _characterMonitorExecutablePath;
    private int? _runtimeTelemetryProcessId;
    private string? _runtimeTelemetryExecutablePath;
    private int? _resourceUsageProcessId;
    private TimeSpan? _previousProcessCpuTime;
    private long _previousResourceSampleTimestamp;
    private string _gameCpuUsageText = "—";
    private string _gameGpuUsageText = "—";
    private string _gameMemoryUsageText = "—";
    private string _gameFrameWatchdogText = "Waiting for a Pitfall session.";
    private readonly WindowsGpuEngineUsageMonitor _gpuUsageMonitor = new();
    private int _runtimeTelemetryGeneration;
    private bool _runtimeTelemetryReadPending, _runtimeTelemetryLastReadSucceeded;
    private uint? _currentLevelCrc;
    private DateTimeOffset? _lastRuntimeTelemetryAt;
    private PcRuntimeTelemetrySnapshot? _lastRuntimeTelemetry;
    private readonly IdolBalanceChangeTracker _idolBalanceChangeTracker = new();
    private readonly HealthChangeTracker _healthChangeTracker = new();
    private readonly HealthZeroTransitionTracker _healthZeroTransitionTracker = new();
    private GameplayEventLedger _gameplayEventLedger = new();
    private int? _shamanRewardLogProcessId;
    private string? _shamanRewardLogPath;
    private long _shamanRewardLogOffset;
    private long _shamanRewardLineStartOffset;
    private int _shamanRewardLogGeneration;
    private readonly List<byte> _shamanRewardLineBytes = [];
    private bool _shamanRewardLineOverflow;
    private int? _nativeGameplayEventProcessId;
    private long _nativeEnemyDeathSequence;
    private long _nativeProjectileLaunchSequence;
    private long _nativeGameplayEventsOverwritten;
    private bool _nativeEnemyDeathChannelReady, _nativeProjectileLaunchChannelReady;
    private long _lastNativeGameplayEventsOverwritten;
    private bool _lastNativeEnemyDeathChannelReady, _lastNativeProjectileLaunchChannelReady;
    private GameplayEventLedger? _lastGameplayEventLedger;
 
    private Guid? _lastGameplayEventRunId;
    private sealed record PendingGameplayEventRun(Guid RunId, DateTimeOffset StartedAtUtc,
        GameplayEventLedger Ledger);
    private readonly List<PendingGameplayEventRun> _pendingGameplayEventRuns = [];
    private Guid _gameplayEventRunId = Guid.NewGuid();
    private DateTimeOffset _gameplayEventRunStartedAtUtc = DateTimeOffset.UtcNow;
    private int _gameplayEventRunStartedTickCount = Environment.TickCount;
    private uint? _gameplayEventLevelCrc;
    private int _gameplayEventLevelVisit;
    private string? _gameplayEventRunSaveError;
    private bool _gameplayEventRunNeedsSave;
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
    private bool _skipIntro, _showFpsCounter = GameSettingsDefaults.ShowFpsCounter, _wireframeMode, _effectorDebugDraw,
        _freeCameraExperiment, _instanceBoundsDebug;
    private bool _frameLimitEnabled;
    private int _frameLimitFps = 60;
    private bool _vSync = true;
    private bool _modernHudCorners = GameSettingsDefaults.ModernHudCorners, _hudPositionMigrationPending;
    private int _customWidth = 1280, _customHeight = 720, _distanceValue = 50;
    private bool _distanceClippingEnabled;
    private string _notice = "", _settingsStatus = "", _shimStatus = "", _memoryStatus = "";
    private string _bindingsText = "—", _undecodedText = "", _resolutionText = "—";
    private string _gamepadDevice = "", _gamepadDeviceStatus = "No gamepad device selected.";
    private GamepadDeviceOption? _selectedGamepadDevice;
    private CancellationTokenSource? _gamepadAutoDetectCancellation;
    private bool _isGamepadAutoDetecting;
    private double _gamepadDetectionDeadzone = 20;
    public double GamepadDetectionDeadzone
    {
        get => _gamepadDetectionDeadzone;
        set => Set(ref _gamepadDetectionDeadzone, Math.Clamp(value, 0, 80));
    }
    private string _gamepadAutoDetectStatus = "Map stick axes, D-pad directions, or buttons to game actions, or test the full layout.";
    private string _selectedCharacterCheat = "Pitfall Harry", _selectedSpeedCheat = "Normal (100%)";
    private string _selectedObjectGravity = "Normal";
    private int _speedPercent = 100;
    private double _stClaireMotionPercent = 100;
    private bool _bottomlessCanteenCheat, _hyperpunchCheat, _pitfall1Cheat, _pitfall2Cheat, _isApplyingLiveCheats;
    private bool _isApplyingLaunchCheats, _liveCheatApplyQueued, _batchingControlCheats;
    private bool _isApplyingLiveSpeed, _liveSpeedApplyQueued, _speedSelectionPending;
    private bool _isApplyingLiveGravity, _liveGravityApplyQueued;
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
    private bool _liveInventoryLoaded, _isReadingLiveInventory, _isChangingLiveInventoryItem, _isSettingLiveItemSelector;
    private string _liveInventoryStatus = "Start Pitfall and read current inventory before using add or remove.";
    private string _liveItemSelectorStatus = "The selector unlock is session-only; automatic progression requires five ordinary items.";
    private int _liveIdolCount;
    private byte? _observedIdolCount;
    private bool _liveIdolCountDraftDirty;
    private bool _liveIdolCountLoaded, _isReadingLiveIdolCount, _isSettingLiveIdolCount;
    private string _liveIdolCountStatus = "Start Pitfall and read the idol count before editing.";
    private bool _liveMoveUnlocksLoaded, _isReadingLiveMoveUnlocks, _isChangingLiveMoveUnlock;
    private string _liveMoveUnlockStatus = "Start Pitfall and read the player ability flags before changing them.";
    private bool _globalTimerEnabled, _levelSplitsEnabled, _timerWasInGameplay;
    private bool _autoPauseTimersOnFocusLoss, _timersPausedForFocusLoss;
    private long _globalElapsedTicks, _lastSpeedrunTimestamp;
    private long? _globalFramesInSecond, _lastPresentedFrameCount;
    private int? _lastFrameCounterProcessId;
    private bool _frameCounterAvailable;
    private readonly PitfallFrameCounterReader _pitfallFrameCounterReader = new();
    private uint? _timerLevelCrc;
    private int? _timerGameProcessId;
    private uint? _pendingResumeLevelCrc;
    private int? _pendingResumeSplitVisit, _pendingResumeGameProcessId;
    private SpeedrunLevelSplit? _activeLevelSplit;
    private readonly Dictionary<uint, SavedLevelRecord> _levelVisitRecords = [];
    private IReadOnlyList<SpeedrunReferenceSplit> _speedrunReferenceSplits = [];
    private string _speedrunReferenceStatus = "No comparison loaded.";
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
        Func<MemoryWatchGizmoAction, bool>? recordGizmoAction = null,
        Func<IReadOnlyList<DirectInputGamepadDevice>>? enumerateGamepadDevices = null,
        Func<IntPtr>? gamepadWindowHandle = null)
    {
        _store = store; _detectedLocate = locate; _selectedInstallRoot = GameInstallPreferenceStore.Load();
        _shimSourcePath = shimSourcePath; _writer = writer;
        _recordGizmoAction = recordGizmoAction;
        _enumerateGamepadDevices = enumerateGamepadDevices ?? DirectInputGamepadDiscovery.EnumerateDevices;
        _gamepadWindowHandle = gamepadWindowHandle ?? (() => IntPtr.Zero);
        _backupDirectory = backupDirectory ?? (() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86", "backup"));
        _cheatPreferencesPath = ResolveCheatPreferencesPath();
        _speedrunTimerPath = Path.Combine(Path.GetDirectoryName(_cheatPreferencesPath)!, "speedrun-timers.json");
        CharacterPreview = new CharacterModelPreviewViewModel();
        LoadCheatPreferences();
        LoadSpeedrunTimerState();
        ApplySettingsCommand = new Relay(ApplySettings, () => CanApplySettings);
        RefreshGamepadDevicesCommand = new Relay(RefreshGamepadDevices, () => !IsGamepadAutoDetecting);
        AutoDetectGamepadBindingsCommand = new Relay(() => _ = AutoDetectGamepadBindingsAsync(),
            () => CanAutoDetectGamepadBindings);
        TestGamepadLayoutCommand = new Relay(() => _ = TestGamepadLayoutAsync(), () => CanTestGamepadLayout);
        CancelGamepadAutoDetectCommand = new Relay(CancelGamepadAutoDetect, () => IsGamepadAutoDetecting);
        SaveGamepadNamesCommand = new Relay(SaveGamepadNames, () => true);
        RestoreDefaultsCommand = new Relay(RestoreSettings, () => CanRestoreDefaults);
        ApplyGraphicsCommand = ApplyDistanceCommand = ApplyGameResolutionCommand = ApplySettingsCommand;
        RestoreSettingsCommand = RestoreDefaultsCommand;
        ToggleMemoryCommand = new Relay(ToggleLargeAddressAware, () => CanPatchMemory);
        LaunchGameCommand = new Relay(LaunchGame, () => CanRunLaunchAction);
        ReadLiveResourceAmountsCommand = new Relay(ReadLiveResourceAmounts, () => CanReadLiveResourceAmounts);
        ReadLiveInventoryCommand = new Relay(ReadLiveInventory, () => CanReadLiveInventory);
        UnlockLiveItemSelectorCommand = new Relay(() => _ = SetLiveItemSelectorAsync(true, "ui"),
            () => CanSetLiveItemSelector);
        RestoreLiveItemSelectorProgressionCommand = new Relay(() => _ = SetLiveItemSelectorAsync(false, "ui"),
            () => CanSetLiveItemSelector);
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
        _speedrunFrameMonitor.Tick += (_, _) =>
        {
            if (!_hasMatchingRunningGame || (!_globalTimerEnabled && !_levelSplitsEnabled))
            {
                _speedrunFrameMonitor.Stop();
                return;
            }
            RefreshSpeedrunTimers(persist: false);
        };
        _positionMonitor.Tick += (_, _) =>
            QueueRuntimeTelemetryRead(_runtimeTelemetryProcessId, _runtimeTelemetryExecutablePath);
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
        _positionMonitor.Start();
        _characterMonitor.Start();
    }

    public static GameSettingsViewModel CreateDefault(Func<MemoryWatchGizmoAction, bool>? recordGizmoAction = null,
        Func<IntPtr>? gamepadWindowHandle = null)
    {
        IGameSettingsStore store = OperatingSystem.IsWindows() ? new AspyrGameSettingsStore() : new UnavailableGameSettingsStore();
        var registry = store as AspyrGameSettingsStore;
        Func<GameInstallLocation?> locate = () => OperatingSystem.IsWindows() && registry is not null ? registry.ReadInstallLocation() : null;
        IGameSettingsWriter? writer = OperatingSystem.IsWindows() && registry is not null ? new AspyrGameSettingsWriter(registry) : null;
        return new(store, locate, () => Path.Combine(AppContext.BaseDirectory, DisplayShim.PackagedShimFileName),
            writer, recordGizmoAction: recordGizmoAction, gamepadWindowHandle: gamepadWindowHandle);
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
    public bool WireframeMode
    {
        get => _wireframeMode;
        set { if (Set(ref _wireframeMode, value)) DraftChanged(); }
    }
    public bool EffectorDebugDraw
    {
        get => _effectorDebugDraw;
        set { if (Set(ref _effectorDebugDraw, value)) DraftChanged(); }
    }
    public bool InstanceBoundsDebug
    {
        get => _instanceBoundsDebug;
        set { if (Set(ref _instanceBoundsDebug, value)) DraftChanged(); }
    }
    public bool FreeCameraExperiment
    {
        get => _freeCameraExperiment;
        set { if (Set(ref _freeCameraExperiment, value)) DraftChanged(); }
    }
    private static readonly string[] DebugNames = ["Wireframe", "Trigger volumes", "Instance bounds", "Free camera", "Built-in UFO camera", "First-person camera", "Mouse look"];
    private readonly bool[] _debugRequested = new bool[PcLiveDebug.Count];
    private static readonly string[] DebugProperties =
        [nameof(LiveWireframe), nameof(LiveEffectorDebug), nameof(LiveInstanceBounds), nameof(LiveFreeCamera), nameof(LiveUfoCamera), nameof(LiveFirstPersonCamera), nameof(LiveMouseLook)];
    private bool _liveDebugAvailable;
    private string _liveDebugStatus = "Launch Pitfall with the current Gizmo helper to use live debug views.";
    public bool LiveDebugAvailable { get => _liveDebugAvailable; private set => Set(ref _liveDebugAvailable, value); }
    public string LiveDebugStatus { get => _liveDebugStatus; private set => Set(ref _liveDebugStatus, value); }
    public bool LiveWireframe { get => _debugRequested[0]; set => RequestLiveDebug(0, value); }
    public bool LiveEffectorDebug { get => _debugRequested[1]; set => RequestLiveDebug(1, value); }
    public bool LiveInstanceBounds { get => _debugRequested[2]; set => RequestLiveDebug(2, value); }
    public bool LiveFreeCamera { get => _debugRequested[3]; set => RequestLiveDebug(3, value); }
    public bool LiveUfoCamera { get => _debugRequested[4]; set => RequestLiveDebug(4, value); }
    public bool LiveFirstPersonCamera { get => _debugRequested[5]; set => RequestLiveDebug(5, value); }
    public bool LiveMouseLook { get => _debugRequested[6]; set => RequestLiveDebug(6, value); }

    private void RequestLiveDebug(int feature, bool enabled)
    {
        if (_debugRequested[feature] == enabled || !OperatingSystem.IsWindows()) return;
        string? executable = CurrentExecutablePath();
        int? pid = executable is null ? null : FindRunningGameProcessId(executable);
        if (pid is not int processId || !LiveDebugAvailable)
        {
            OnPropertyChanged(DebugProperties[feature]);
            return;
        }
        try
        {
            if (PcLiveDebug.Request(processId, feature, enabled))
            {
                _debugRequested[feature] = enabled;
                LiveDebugStatus = $"{DebugNames[feature]}: waiting for Pitfall to apply the change.";
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            LiveDebugStatus = $"Could not change {DebugNames[feature]}: {error.Message}";
        }
        OnPropertyChanged(DebugProperties[feature]);
    }

    private void RefreshLiveDebug(int? processId)
    {
        if (OperatingSystem.IsWindows() && processId is int pid)
        {
            try
            {
                if (PcLiveDebug.TryRead(pid, out var requested, out var applied))
                {
                    LiveDebugAvailable = true;
                    for (int index = 0; index < _debugRequested.Length; index++)
                        SetLiveDebugSelection(index, requested[index] == 1);
                    var pending = DebugNames.Where((_, index) => requested[index] != applied[index]).ToArray();
                    var refused = DebugNames.Where((_, index) => applied[index] == -1).ToArray();
                    LiveDebugStatus = refused.Length > 0 ? $"Unavailable: {string.Join(", ", refused)}."
                        : pending.Length > 0 ? $"Waiting for Pitfall: {string.Join(", ", pending)}."
                        : "Debug switches apply while Pitfall is running.";
                    return;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // The game may have closed or may be using an older helper.
            }
        }
        LiveDebugAvailable = false;
        for (int index = 0; index < _debugRequested.Length; index++)
            SetLiveDebugSelection(index, false);
        LiveDebugStatus = processId is null
            ? "Launch Pitfall with the current Gizmo helper to use live debug views."
            : "The running game has not opened the live debug channel. Apply settings with the current build and relaunch if needed.";
    }

    private void SetLiveDebugSelection(int feature, bool enabled)
    {
        if (_debugRequested[feature] == enabled) return;
        _debugRequested[feature] = enabled;
        OnPropertyChanged(DebugProperties[feature]);
    }

    public bool VSync
    {
        get => _vSync;
        set { if (Set(ref _vSync, value)) DraftChanged(); }
    }
    public bool FrameLimitEnabled
    {
        get => _frameLimitEnabled;
        set { if (Set(ref _frameLimitEnabled, value)) DraftChanged(); }
    }
    public int FrameLimitFps
    {
        get => _frameLimitFps;
        set
        {
            int clamped = Math.Clamp(value, 1, 240);
            if (Set(ref _frameLimitFps, clamped)) DraftChanged();
        }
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
    private bool HasOnlyControlChanges
    {
        get
        {
            GameSettingsDraft? draft = GetDraft();
            return draft is not null && _baselineDraft is not null && !DraftsEqual(draft, _baselineDraft) &&
                DraftsEqual(draft with { KeyboardBindings = _baselineDraft.KeyboardBindings,
                    GamepadBindings = _baselineDraft.GamepadBindings, GamepadDevice = _baselineDraft.GamepadDevice }, _baselineDraft);
        }
    }
    public bool CanApplySettings => SettingsEditable && !IsGamepadAutoDetecting &&
        (HasOnlyControlChanges || (CanChangeShim && (HasPendingChanges || HelperPreparationRequired) && DraftIsValid));
    public string SettingsApplyHint => IsGamepadAutoDetecting ? "Stop capture or the controller test before applying."
        : !SettingsEditable ? "Settings could not be read; check the selected game installation."
        : HasOnlyControlChanges ? "Duplicate keys are warnings only. Apply controls now, or launch to save them; restart Pitfall to use them."
        : !CanChangeShim ? "Display helper preparation is unavailable. Controls can be saved separately."
        : !DraftIsValid ? "Choose a valid resolution and display settings before applying."
        : !HasPendingChanges && !HelperPreparationRequired ? "No settings have changed."
        : "Apply settings to save your changes.";
    public bool CanRestoreDefaults => SettingsEditable && !_loading && !IsGamepadAutoDetecting;
    public bool CanLaunchGame
    {
        get
        {
            GameInstallLocation? location = LocateGameInstall();
            bool canSaveControlChangesOnLaunch = HasOnlyControlChanges && CanApplySettings;
            if (!OperatingSystem.IsWindows() || IsGamepadAutoDetecting ||
                (HasUnappliedDraftChanges && !canSaveControlChangesOnLaunch) || location?.IsPlausible != true ||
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
            OnPropertyChanged(nameof(IsMatchingGameRunning));
            if (value && IsGamepadAutoDetecting) CancelGamepadAutoDetect();
            OnPropertyChanged(nameof(CanChangeGameInstall));
            OnPropertyChanged(nameof(CanAutoDetectGamepadBindings));
            OnPropertyChanged(nameof(CanTestGamepadLayout));
            OnPropertyChanged(nameof(CanRunLaunchAction));
            OnPropertyChanged(nameof(LaunchButtonText));
            OnPropertyChanged(nameof(LaunchHint));
            ((Relay)LaunchGameCommand).Raise();
            ((Relay)ApplyCharacterModelCommand).Raise();
            ((Relay)AutoDetectGamepadBindingsCommand).Raise();
            ((Relay)TestGamepadLayoutCommand).Raise();
        }
    }
    // Keep Launch/Exit clickable; LaunchGame reports any unmet setup requirement in the UI.
    public bool CanRunLaunchAction => true;
    public bool CanApplyCharacterModel => IsPitfallRunning || _hasMatchingRunningGame;
    public string LaunchButtonText => IsPitfallRunning || _hasMatchingRunningGame ? "Exit Pitfall" : "Launch Pitfall";
    public string LaunchHint => IsPitfallRunning || _hasMatchingRunningGame
        ? "Pitfall is running. Save in-game first; Exit Pitfall stops only the verified game process to bypass the failing shutdown path."
        : IsGamepadAutoDetecting
        ? "Stop controller testing or finish control capture before launching."
        : LocateGameInstall()?.IsPlausible != true
        ? "Choose a supported PC game installation."
        : !string.Equals(LocateGameInstall()?.GameDirectory, _baselineDirectory, StringComparison.OrdinalIgnoreCase)
        ? "Reload settings for the selected installation before launching."
        : HasOnlyControlChanges && CanApplySettings
        ? "Control changes will be saved when launching; red duplicate warnings are allowed."
        : HasUnappliedDraftChanges && !CanApplySettings
        ? SettingsApplyHint
        : HasUnappliedDraftChanges
        ? "Apply settings before launching."
        : HelperPreparationRequired && !CanApplySettings && !CanChangeShim
        ? "Gizmo cannot prepare the display helper for this installation. Check the game install and helper status."
        : HelperPreparationRequired && !CanApplySettings
        ? SettingsApplyHint
        : HelperPreparationRequired
        ? "Launch will prepare Gizmo's windowed helper using the current settings."
        : SelectedLaunchCheatCount > 0
        ? "Launch Pitfall with the saved cheat selection."
        : _helperTrusted
        ? "Launch with the applied settings."
        : "Review the game installation and display helper status before launching.";
    public string ModeNote => SelectedMode?.Note ?? "";
    public bool SettingsEditable
    {
        get => _settingsEditable;
        private set
        {
            if (!Set(ref _settingsEditable, value)) return;
            OnPropertyChanged(nameof(CanAutoDetectGamepadBindings));
            OnPropertyChanged(nameof(CanTestGamepadLayout));
            ((Relay)AutoDetectGamepadBindingsCommand).Raise();
            ((Relay)TestGamepadLayoutCommand).Raise();
        }
    }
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
    public bool IsMatchingGameRunning => IsPitfallRunning || _hasMatchingRunningGame;
    public int? RuntimeTelemetryProcessId => _runtimeTelemetryProcessId;
    public long? RuntimePresentedFrameCount => _lastPresentedFrameCount;
    public string GameCpuUsageText { get => _gameCpuUsageText; private set => Set(ref _gameCpuUsageText, value); }
    public string GameMemoryUsageText { get => _gameMemoryUsageText; private set => Set(ref _gameMemoryUsageText, value); }
    public string GameGpuUsageText { get => _gameGpuUsageText; private set => Set(ref _gameGpuUsageText, value); }
    public string GameFrameWatchdogText { get => _gameFrameWatchdogText; private set => Set(ref _gameFrameWatchdogText, value); }
    public string GameResourceUsageNote => "Pitfall process usage: CPU normalized across logical processors, RAM working set, and highest active 3D GPU engine.";
    public DateTimeOffset? RuntimeTelemetryLastReadAt => _lastRuntimeTelemetryAt;
    public string? RuntimeCurrentLevelRaw => _lastRuntimeTelemetry?.CurrentLevel;
    public string? RuntimeActiveCharacter => _lastRuntimeTelemetry?.ActiveCharacter;
    public float? RuntimePositionW => _lastRuntimeTelemetry?.PositionW;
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
            UpdateSpeedrunFrameMonitor();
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
            UpdateSpeedrunFrameMonitor();
            OnPropertyChanged(nameof(LevelSplitsStateText));
        }
    }
    public bool AutoPauseTimersOnFocusLoss
    {
        get => _autoPauseTimersOnFocusLoss;
        set
        {
            if (_autoPauseTimersOnFocusLoss == value) return;
            RefreshSpeedrunTimers();
            if (!Set(ref _autoPauseTimersOnFocusLoss, value)) return;
            RefreshSpeedrunTimers(accrue: false);
            SaveSpeedrunTimerState();
        }
    }
    public long GlobalElapsedTicks => _globalElapsedTicks;
    public string GlobalElapsedText => SpeedrunLevelSplit.Format(_globalElapsedTicks);
    public string GlobalElapsedWithFramesText => $"{GlobalElapsedText} {GlobalFramesInSecondText}";
    public long? GlobalFramesInSecond => _globalFramesInSecond;
    public string GlobalFramesInSecondText => SpeedrunLevelSplit.FormatFrames(_globalFramesInSecond);
    public string GlobalTimerStateText => !_globalTimerEnabled ? "Off" : _timersPausedForFocusLoss ? "Paused — Pitfall is out of focus" : _timerWasInGameplay ? "Running" : "Waiting for gameplay";
    public string LevelSplitsStateText => !_levelSplitsEnabled ? "Off" : _timersPausedForFocusLoss ? "Paused — Pitfall is out of focus" : _activeLevelSplit is not null ? "Current visit running" : "Waiting for gameplay";
    public string SpeedrunTimerStatus { get => _speedrunTimerStatus; private set => Set(ref _speedrunTimerStatus, value); }
    public ObservableCollection<SpeedrunLevelSplit> LevelSplits { get; } = [];
    public IReadOnlyList<SpeedrunLevelSummary> LevelVisitSummaries => _levelVisitRecords.Values
        .OrderBy(record => record.LevelName, StringComparer.OrdinalIgnoreCase)
        .Select(record => new SpeedrunLevelSummary(record.LevelCrc, record.LevelName,
            record.PersonalBestTicks,
            _activeLevelSplit?.LevelCrc == record.LevelCrc ? _activeLevelSplit.ElapsedTicks : record.LatestTicks,
            _activeLevelSplit?.LevelCrc == record.LevelCrc ? "Current" : "Latest",
            record.PersonalBestFramesInSecond,
            _activeLevelSplit?.LevelCrc == record.LevelCrc ? _activeLevelSplit.FramesInSecond : record.LatestFramesInSecond)).ToArray();
    public IReadOnlyList<SpeedrunComparisonRow> SpeedrunComparisonRows
    {
        get
        {
            IReadOnlyList<SpeedrunLevelSummary> local = LevelVisitSummaries;
            var usedReferences = new HashSet<SpeedrunReferenceSplit>();
            var rows = new List<SpeedrunComparisonRow>(local.Count + _speedrunReferenceSplits.Count);
            foreach (SpeedrunLevelSummary summary in local)
            {
                SpeedrunReferenceSplit? reference = _speedrunReferenceSplits.FirstOrDefault(item =>
                    item.LevelCrc is uint crc && crc == summary.LevelCrc);
                reference ??= _speedrunReferenceSplits.FirstOrDefault(item =>
                    NormalizeSpeedrunLevelName(item.LevelName) == NormalizeSpeedrunLevelName(summary.LevelName));
                if (reference is not null) usedReferences.Add(reference);
                rows.Add(new(summary.LevelName, summary.PersonalBestTicks, summary.LatestTicks,
                    reference?.ElapsedTicks, reference?.TotalFrames));
            }
            foreach (SpeedrunReferenceSplit reference in _speedrunReferenceSplits)
            {
                if (usedReferences.Contains(reference)) continue;
                rows.Add(new(reference.LevelName, null, null, reference.ElapsedTicks, reference.TotalFrames));
            }
            return rows.OrderBy(row => row.LevelName, StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }
    public string SpeedrunReferenceStatus
    {
        get => _speedrunReferenceStatus;
        private set => Set(ref _speedrunReferenceStatus, value);
    }
    public bool HasSpeedrunReference => _speedrunReferenceSplits.Count > 0;
    public bool HasLevelSplits => LevelSplits.Count > 0;
    public bool NoLevelSplits => LevelSplits.Count == 0;
    public System.Windows.Input.ICommand ClearGlobalTimerCommand { get; }
    public System.Windows.Input.ICommand ClearLevelSplitsCommand { get; }
    public string CreateSpeedrunCsv()
    {
        RefreshSpeedrunTimers();
        UpdateLevelVisitRecords();
        return SpeedrunCsvExporter.Build(_globalElapsedTicks, LevelSplits, LevelVisitSummaries, _globalFramesInSecond);
    }

    public void SetSpeedrunExportStatus(string message) => SpeedrunTimerStatus = message;

    public void LoadSpeedrunComparisonCsv(string csv, string fileName)
    {
        IReadOnlyList<SpeedrunReferenceSplit> parsed = SpeedrunComparisonCsvImporter.Parse(csv);
        _speedrunReferenceSplits = parsed;
        SpeedrunReferenceStatus = $"Loaded {parsed.Count:N0} reference level times from {fileName}.";
        OnPropertyChanged(nameof(HasSpeedrunReference));
        OnPropertyChanged(nameof(SpeedrunComparisonRows));
    }

    public void ClearSpeedrunComparison()
    {
        if (_speedrunReferenceSplits.Count == 0) return;
        _speedrunReferenceSplits = [];
        SpeedrunReferenceStatus = "Imported comparison cleared.";
        OnPropertyChanged(nameof(HasSpeedrunReference));
        OnPropertyChanged(nameof(SpeedrunComparisonRows));
    }

    public void SetSpeedrunComparisonStatus(string message) => SpeedrunReferenceStatus = message;

    private static string NormalizeSpeedrunLevelName(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    public int? RuntimePlayerStateIndex => _lastRuntimeTelemetry?.PlayerStateIndex;
    public string? RuntimePlayerStateName => _lastRuntimeTelemetry?.PlayerStateName;
    public float? HarryX => _lastRuntimeTelemetry?.HarryX;
    public float? HarryY => _lastRuntimeTelemetry?.HarryY;
    public float? HarryZ => _lastRuntimeTelemetry?.HarryZ;
    public event Action<string?, string>? CurrentLevelChanged;
    internal event Action<PcRuntimeTelemetrySnapshot, DateTimeOffset>? RuntimeTelemetrySampled;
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
            if (Set(ref _liveIdolCount, (int)Math.Clamp(decimal.Truncate(amount), 0, byte.MaxValue)))
                _liveIdolCountDraftDirty = true;
            OnPropertyChanged(nameof(CanSetLiveIdolCount));
            ((Relay)SetLiveIdolCountCommand).Raise();
        }
    }
    public string LiveIdolCountStatus { get => _liveIdolCountStatus; private set => Set(ref _liveIdolCountStatus, value); }
    public byte? ObservedIdolCount => _observedIdolCount;
    private GameplayEventLedger DisplayedGameplayEventLedger =>
        _runtimeTelemetryProcessId is null ? _lastGameplayEventLedger ?? _gameplayEventLedger : _gameplayEventLedger;
    private Guid DisplayedGameplayEventRunId =>
        _runtimeTelemetryProcessId is null ? _lastGameplayEventRunId ?? _gameplayEventRunId : _gameplayEventRunId;
    public int GameplayEventObservationCount => DisplayedGameplayEventLedger.SnapshotObservations().Count;
    public string GameplayEventStatus
    {
        get
        {
            string summary = _runtimeTelemetryProcessId is not null
                ? $"{GameplayEventObservationCount} event records in the current run."
                : _lastGameplayEventLedger is not null
                    ? $"{GameplayEventObservationCount} event records in the last run."
                    : "Launch Pitfall to start observing gameplay events.";
            return _gameplayEventRunSaveError is null
                ? summary
                : $"{summary} Some event data is still in memory: {_gameplayEventRunSaveError}.";
        }
    }
    public string GameplayIdolBalanceChangeSummaryText
    {
        get
        {
            IEnumerable<GameplayEventObservation> observations = DisplayedGameplayEventLedger.SnapshotObservations();
            long increases = observations.Where(item => item.Kind == GameplayEventKind.IdolBalanceChanged &&
                string.Equals(item.SubjectId, "increase", StringComparison.OrdinalIgnoreCase)).Sum(item => item.Quantity ?? 0);
            long decreases = observations.Where(item => item.Kind == GameplayEventKind.IdolBalanceChanged &&
                string.Equals(item.SubjectId, "decrease", StringComparison.OrdinalIgnoreCase)).Sum(item => item.Quantity ?? 0);
            if (!observations.Any(item => item.Kind == GameplayEventKind.IdolBalanceChanged))
                return "Idol balance: no samples yet; changes are unknown.";
            return $"Observed idol-balance deltas: +{increases} / −{decreases}. Not confirmed pickups or purchases.";
        }
    }
    public string GameplayHealthChangeSummaryText
    {
        get
        {
            IEnumerable<GameplayEventObservation> observations = DisplayedGameplayEventLedger.SnapshotObservations();
            long lost = observations.Where(item => item.Kind == GameplayEventKind.HealthLost).Sum(item => item.Quantity ?? 0);
            long restored = observations.Where(item => item.Kind == GameplayEventKind.HealthRestored).Sum(item => item.Quantity ?? 0);
            if (!observations.Any(item => item.Kind is GameplayEventKind.HealthLost or GameplayEventKind.HealthRestored))
                return "Health changes: no samples yet; losses and restorations are unknown.";
            return $"Sampled health points: {lost} lost · {restored} restored. Causes are unknown.";
        }
    }
    public string GameplayShamanRewardSummaryText
    {
        get
        {
            IGrouping<string, GameplayEventObservation>[] rewards = DisplayedGameplayEventLedger
                .SnapshotObservations()
                .Where(item => item.Kind == GameplayEventKind.ShamanRewardObserved && item.SubjectId is not null)
                .GroupBy(item => item.SubjectId!, StringComparer.OrdinalIgnoreCase)
                .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (rewards.Length == 0)
                return "Shaman rewards: no native reward-and-idol-debit pairs observed yet.";

            return "Observed Shaman reward/debit pairs: " + string.Join(" · ", rewards.Select(group =>
                $"{group.Key.Replace('-', ' ')} {group.LongCount()}"));
        }
    }
    public string GameplayHealthZeroSummaryText
    {
        get
        {
            IEnumerable<GameplayEventObservation> observations = DisplayedGameplayEventLedger.SnapshotObservations();
            long transitions = observations.LongCount(item => item.Kind == GameplayEventKind.HealthReachedZero);
            return transitions == 0
                ? "Observed health-zero transitions: none yet."
                : $"Observed health-zero transitions: {transitions}. This sampled signal is not a confirmed death count.";
        }
    }
    public string GameplayCombatSummaryText
    {
        get
        {
            GameplayEventObservation[] observations = DisplayedGameplayEventLedger.SnapshotObservations().ToArray();
            long defeats = observations.LongCount(item => item.Kind == GameplayEventKind.EnemyDefeated);
            long killAllDefeats = observations.LongCount(item => item.Kind == GameplayEventKind.KillAllEnemyDefeated);
            long unclassifiedDeaths = observations.LongCount(item => item.Kind == GameplayEventKind.UnmappedBeastDeathObserved);
            long playerKills = observations.LongCount(item => item.Kind == GameplayEventKind.EnemyKilledByPlayer);
            long projectiles = observations.LongCount(item => item.Kind == GameplayEventKind.ProjectileLaunched);
            if (defeats + killAllDefeats + playerKills + unclassifiedDeaths + projectiles == 0)
            {
                bool active = _runtimeTelemetryProcessId is not null;
                bool channelReady = active
                    ? _nativeEnemyDeathChannelReady || _nativeProjectileLaunchChannelReady
                    : _lastNativeEnemyDeathChannelReady || _lastNativeProjectileLaunchChannelReady;
                return channelReady
                    ? "No tracked enemy defeats or player projectiles observed in this session."
                    : active
                        ? "Waiting for the helper's native combat event channels."
                        : "No native combat event channel was available in the last session.";
            }

            bool hasActiveSession = _runtimeTelemetryProcessId is not null;
            long overwritten = hasActiveSession
                ? _nativeGameplayEventsOverwritten
                : _lastNativeGameplayEventsOverwritten;
            string summary = $"Known enemy defeats (all causes) {defeats} · Kill All {killAllDefeats} (included above; not player kills) · player-attributed kills {playerKills} · unclassified beast deaths (not included) {unclassifiedDeaths} · player projectile launches {projectiles} (type unclassified).";
            return overwritten > 0
                ? $"{summary} {overwritten} older native events were overwritten before Gizmo could read them."
                : summary;
        }
    }

    public string GameplayVisitSummaryText
    {
        get
        {
            IGrouping<(string LevelArchiveId, int LevelVisit), GameplayEventObservation>[] visits =
                DisplayedGameplayEventLedger.SnapshotObservations()
                    .Where(item => item.LevelVisit is > 0)
                    .GroupBy(item => (item.LevelArchiveId ?? string.Empty, item.LevelVisit!.Value))
                    .OrderBy(group => group.Min(item => item.ObservedAtUtc))
                    .ToArray();
            if (visits.Length == 0)
                return "No level visit observations for this run.";

            return string.Join(Environment.NewLine, visits.Select(group =>
            {
                string level = ResolveGameplayEventLevelName(group.Key.LevelArchiveId);
                var details = new List<string>();
                GameplayEventObservation[] idolChanges = group
                    .Where(item => item.Kind == GameplayEventKind.IdolBalanceChanged).ToArray();
                if (idolChanges.Length > 0)
                {
                    long gainedBalance = idolChanges
                        .Where(item => string.Equals(item.SubjectId, "increase", StringComparison.OrdinalIgnoreCase))
                        .Sum(item => item.Quantity ?? 0);
                    long spentBalance = idolChanges
                        .Where(item => string.Equals(item.SubjectId, "decrease", StringComparison.OrdinalIgnoreCase))
                        .Sum(item => item.Quantity ?? 0);
                    details.Add($"idol balance +{gainedBalance} / -{spentBalance}");
                }

                long healthLost = group.Where(item => item.Kind == GameplayEventKind.HealthLost)
                    .Sum(item => item.Quantity ?? 0);
                long healthRestored = group.Where(item => item.Kind == GameplayEventKind.HealthRestored)
                    .Sum(item => item.Quantity ?? 0);
                if (healthLost + healthRestored > 0)
                    details.Add($"sampled health {healthLost} lost / {healthRestored} restored");

                long zeroHealthSamples = group.LongCount(item => item.Kind == GameplayEventKind.HealthReachedZero);
                if (zeroHealthSamples > 0)
                    details.Add($"possible zero-health clues {zeroHealthSamples}");

                long enemyDefeats = group.LongCount(item => item.Kind == GameplayEventKind.EnemyDefeated);
                if (enemyDefeats > 0)
                    details.Add($"enemy defeats {enemyDefeats}");
                long unclassifiedDeaths = group.LongCount(item => item.Kind == GameplayEventKind.UnmappedBeastDeathObserved);
                if (unclassifiedDeaths > 0)
                    details.Add($"unclassified beast death records {unclassifiedDeaths}");
                long playerKills = group.LongCount(item => item.Kind == GameplayEventKind.EnemyKilledByPlayer);
                if (playerKills > 0)
                    details.Add($"player-attributed kills {playerKills}");
                long projectiles = group.LongCount(item => item.Kind == GameplayEventKind.ProjectileLaunched);
                if (projectiles > 0)
                    details.Add($"player projectiles {projectiles} (unclassified)");
                return $"{level} · visit {group.Key.LevelVisit}: {string.Join("; ", details)}";
            }));
        }
    }

    private static string ResolveGameplayEventLevelName(string levelArchiveId)
    {
        if (levelArchiveId.Length == 10 && levelArchiveId.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(levelArchiveId.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint crc))
            return PcLevelNames.Resolve(crc);
        return string.IsNullOrWhiteSpace(levelArchiveId) ? "Unknown level" : levelArchiveId;
    }
    public string GameplayEventCaptureScopeText =>
        "Statistics combines sampled health and idol data with native enemy-death, player-projectile, and Shaman reward/debit events. Player-attributed kills use the native death record's most recent player-source hit in this Gizmo session. Kill All defeats remain separate.";
    public string GameplayEventExportStatus { get => _gameplayEventExportStatus; private set => Set(ref _gameplayEventExportStatus, value); }
    private string _gameplayEventExportStatus = "Event history is stored separately from speedrun times.";
    public void SetGameplayEventExportStatus(string message) => GameplayEventExportStatus = message;

    public string CreateGameplayEventCsv()
    {
        RetryGameplayEventRunWrites();
        var runs = new Dictionary<Guid, GameplayEventRun>();
        string directory = Path.Combine(Path.GetDirectoryName(_speedrunTimerPath) ?? AppContext.BaseDirectory,
            "GameplayEvents");

        if (Directory.Exists(directory))
        {
            foreach (string path in Directory.EnumerateFiles(directory, "run-*.json", SearchOption.TopDirectoryOnly)
                         .OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
            {
                GameplayEventRun run = GameplayEventRunStore.Load(path);
                runs[run.RunId] = run;
            }
        }

        DateTimeOffset snapshotTime = DateTimeOffset.UtcNow;
        foreach (PendingGameplayEventRun pending in _pendingGameplayEventRuns)
        {
            runs[pending.RunId] = new GameplayEventRun(pending.RunId, pending.StartedAtUtc,
                snapshotTime, pending.Ledger);
        }
        if (_gameplayEventLedger.SnapshotObservations().Count > 0)
        {
            runs[_gameplayEventRunId] = new GameplayEventRun(_gameplayEventRunId,
                _gameplayEventRunStartedAtUtc, snapshotTime, _gameplayEventLedger);
        }

        return GameplayEventCsvExporter.Build(runs.Values);
    }
    public bool CanReadLiveIdolCount => _hasMatchingRunningGame && !_isReadingLiveIdolCount && !_isSettingLiveIdolCount;
    public bool CanEditLiveIdolCount => _hasMatchingRunningGame && _liveIdolCountLoaded && !_isReadingLiveIdolCount && !_isSettingLiveIdolCount;
    public bool CanSetLiveIdolCount => CanEditLiveIdolCount;
    public ObservableCollection<LiveInventoryItemRow> LiveInventoryItems { get; } = [];
    public string LiveInventoryStatus { get => _liveInventoryStatus; private set => Set(ref _liveInventoryStatus, value); }
    public bool CanReadLiveInventory => _hasMatchingRunningGame && !_isReadingLiveInventory && !_isChangingLiveInventoryItem;
    public bool CanChangeLiveInventory => _hasMatchingRunningGame && _liveInventoryLoaded &&
        !_isReadingLiveInventory && !_isChangingLiveInventoryItem;
    public string LiveItemSelectorStatus { get => _liveItemSelectorStatus; private set => Set(ref _liveItemSelectorStatus, value); }
    public bool CanSetLiveItemSelector => _hasMatchingRunningGame && !_isReadingLiveInventory &&
        !_isChangingLiveInventoryItem && !_isSettingLiveItemSelector;
    public ObservableCollection<LiveMoveUnlockRow> LiveMoveUnlocks { get; } = [];
    public string LiveMoveUnlockStatus { get => _liveMoveUnlockStatus; private set => Set(ref _liveMoveUnlockStatus, value); }
    public bool CanReadLiveMoveUnlocks => _hasMatchingRunningGame &&
        !_isReadingLiveMoveUnlocks && !_isChangingLiveMoveUnlock;
    public bool CanChangeLiveMoveUnlocks => _hasMatchingRunningGame && _liveMoveUnlocksLoaded &&
        !_isReadingLiveMoveUnlocks && !_isChangingLiveMoveUnlock;
    public string BindingsText { get => _bindingsText; private set => Set(ref _bindingsText, value); }
    public ObservableCollection<KeyboardBindingRow> KeyboardBindingRows { get; } = [];
    public ObservableCollection<GamepadBindingRow> GamepadBindingRows { get; } = [];
    private static readonly int[] BindingDisplayOrder = [0, 8, 1, 9, 2, 10, 3, 11, 4, 12, 5, 13, 6, 14, 7, 15, 18, 16];
    private static readonly int[] KeyboardBindingDisplayOrder = BindingDisplayOrder.Append(17).ToArray();
    public IEnumerable<KeyboardBindingRow> KeyboardDisplayRows => KeyboardBindingDisplayOrder
        .Select(slot => KeyboardBindingRows.FirstOrDefault(row => row.Slot == slot)).OfType<KeyboardBindingRow>();
    public IEnumerable<GamepadBindingRow> GamepadDisplayRows => BindingDisplayOrder
        .Select(slot => GamepadBindingRows.FirstOrDefault(row => row.Slot == slot)).OfType<GamepadBindingRow>();
    public ObservableCollection<GamepadLayoutInputRow> GamepadLayoutInputs { get; } = [];
    public ObservableCollection<GamepadDeviceOption> GamepadDeviceOptions { get; } = [];
    public GamepadDeviceOption? SelectedGamepadDevice
    {
        get => _selectedGamepadDevice;
        set
        {
            if (ReferenceEquals(_selectedGamepadDevice, value)) return;
            if (IsGamepadAutoDetecting) CancelGamepadAutoDetect();
            GamepadLayoutInputs.Clear();
            _selectedGamepadDevice = value;
            _gamepadDevice = value?.Value ?? string.Empty;
            LoadGamepadNames();
            OnPropertyChanged();
            OnPropertyChanged(nameof(GamepadDevice));
            OnPropertyChanged(nameof(CanAutoDetectGamepadBindings));
            ((Relay)AutoDetectGamepadBindingsCommand).Raise();
            OnPropertyChanged(nameof(CanTestGamepadLayout));
            ((Relay)TestGamepadLayoutCommand).Raise();
            DraftChanged();
        }
    }
    public string GamepadDevice => _gamepadDevice;
    public string GamepadDeviceStatus { get => _gamepadDeviceStatus; private set => Set(ref _gamepadDeviceStatus, value); }
    public bool IsGamepadAutoDetecting
    {
        get => _isGamepadAutoDetecting;
        private set
        {
            if (!Set(ref _isGamepadAutoDetecting, value)) return;
            OnPropertyChanged(nameof(CanAutoDetectGamepadBindings));
            OnPropertyChanged(nameof(CanTestGamepadLayout));
            OnPropertyChanged(nameof(CanApplySettings));
            OnPropertyChanged(nameof(CanRestoreDefaults));
            OnPropertyChanged(nameof(SettingsApplyHint));
            OnPropertyChanged(nameof(CanLaunchGame));
            OnPropertyChanged(nameof(CanRunLaunchAction));
            OnPropertyChanged(nameof(LaunchHint));
            ((Relay)AutoDetectGamepadBindingsCommand).Raise();
            ((Relay)TestGamepadLayoutCommand).Raise();
            ((Relay)CancelGamepadAutoDetectCommand).Raise();
            ((Relay)ApplySettingsCommand).Raise();
            ((Relay)RestoreDefaultsCommand).Raise();
            ((Relay)LaunchGameCommand).Raise();
        }
    }
    public bool CanAutoDetectGamepadBindings => SettingsEditable && !IsPitfallRunning && !_hasMatchingRunningGame &&
        !IsGamepadAutoDetecting &&
        ((SelectedGamepadDevice is { IsDetected: true } selected && selected.InstanceGuid != Guid.Empty) ||
         GamepadDeviceOptions.Count(option => option.IsDetected && option.InstanceGuid != Guid.Empty) == 1) &&
        GamepadBindingRows.Any(row => row.IsEditable);
    public bool CanTestGamepadLayout => SettingsEditable && !IsPitfallRunning && !_hasMatchingRunningGame &&
        !IsGamepadAutoDetecting &&
        ((SelectedGamepadDevice is { IsDetected: true } selected && selected.InstanceGuid != Guid.Empty) ||
         GamepadDeviceOptions.Count(option => option.IsDetected && option.InstanceGuid != Guid.Empty) == 1);
    public string GamepadAutoDetectStatus
    {
        get => _gamepadAutoDetectStatus;
        private set => Set(ref _gamepadAutoDetectStatus, value);
    }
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
    public IReadOnlyList<string> ObjectGravityOptions { get; } =
        ["Normal", "Low Gravity Objects", "No Gravity Objects"];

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
    private static bool IsKnownObjectGravityChoice(string? choice) =>
        choice is "Normal" or "Low Gravity Objects" or "No Gravity Objects";

    private static string NormalizeObjectGravityChoice(string? value) => value?.Trim() switch
    {
        "Low Gravity Objects" => "Low Gravity Objects",
        "No Gravity Objects" => "No Gravity Objects",
        _ => "Normal"
    };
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
    public string SelectedObjectGravity
    {
        get => _selectedObjectGravity;
        set
        {
            string choice = NormalizeObjectGravityChoice(value);
            string previous = _selectedObjectGravity;
            if (!Set(ref _selectedObjectGravity, choice)) return;
            RecordGizmoAction("launch_cheat_selection", "changed", CheatSelectionOutcome(), Guid.NewGuid().ToString("N"),
                CurrentExecutablePath(), null, new { field = "objectGravity", previousValue = previous,
                    selectedValue = choice, selection = CreateLaunchCheatSelection() });
            SaveCheatPreferences();
            OnPropertyChanged(nameof(SelectedLaunchCheatCount));
            OnPropertyChanged(nameof(LaunchHint));
            if (_batchingControlCheats) return;
            _ = ApplyLiveGravityAsync();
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

    public bool Pitfall1Cheat { get => _pitfall1Cheat; set => SetLaunchCheat(ref _pitfall1Cheat, value); }
    public bool Pitfall2Cheat { get => _pitfall2Cheat; set => SetLaunchCheat(ref _pitfall2Cheat, value); }
    public int SelectedLaunchCheatCount => CreateLaunchCheatSelection().SelectedCount;
    public System.Windows.Input.ICommand ReadLiveResourceAmountsCommand { get; }
    public System.Windows.Input.ICommand ReadLiveInventoryCommand { get; }
    public System.Windows.Input.ICommand UnlockLiveItemSelectorCommand { get; }
    public System.Windows.Input.ICommand RestoreLiveItemSelectorProgressionCommand { get; }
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
        var lines = new List<string> { "Gamepad actions accept Pitfall axis, D-pad, and button codes. Button labels are controller-neutral and may differ by driver." };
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

    private Dictionary<string, string> _gamepadNames = new();
    private string GamepadNamesPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86", "Settings",
        $"controller-names-{SelectedGamepadDevice?.InstanceGuid ?? Guid.Empty:N}.json");

    private void LoadGamepadNames()
    {
        try
        {
            _gamepadNames = File.Exists(GamepadNamesPath)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(GamepadNamesPath)) ?? new()
                : new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            _gamepadNames = new();
        }
        foreach (GamepadBindingRow row in GamepadBindingRows) row.RefreshNames(GamepadOptionsFor(row.Value));
    }

    private string NamedGamepadInput(int code)
    {
        string raw = GameInputBindings.GamepadInputName(code);
        if (_gamepadNames.TryGetValue(code.ToString(), out string? name) && !string.IsNullOrWhiteSpace(name))
            return $"{name} · {raw}";
        return code switch
        {
            4 => "D-pad horizontal · Axis PVX",
            5 => "D-pad vertical · Axis PVY",
            _ => raw,
        };
    }

    private void SaveGamepadNames()
    {
        if (SelectedGamepadDevice is not { IsDetected: true })
        {
            GamepadAutoDetectStatus = "Select a detected controller and use Test full layout before naming inputs.";
            return;
        }
        var names = new Dictionary<string, string>(_gamepadNames);
        foreach (GamepadLayoutInputRow row in GamepadLayoutInputs)
        {
            string key = row.InputCode?.ToString() ?? row.Key;
            if (string.IsNullOrWhiteSpace(row.FriendlyName)) names.Remove(key);
            else names[key] = row.FriendlyName.Trim();
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(GamepadNamesPath)!);
            File.WriteAllText(GamepadNamesPath, JsonSerializer.Serialize(names));
            _gamepadNames = names;
            foreach (GamepadBindingRow row in GamepadBindingRows) row.RefreshNames(GamepadOptionsFor(row.Value));
            GamepadAutoDetectStatus = "Controller names saved. The binding lists now use your names.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            GamepadAutoDetectStatus = $"Could not save controller names: {error.Message}";
        }
    }

    private IReadOnlyList<KeyboardBindingOption> GamepadOptionsFor(int currentValue)
    {
        var options = new List<KeyboardBindingOption>
        {
            new(GameInputBindings.Unbound, "Unbound"),
            new(GameInputBindings.GamepadNone, "(none)"),
        };
        options.AddRange(Enumerable.Range(GameInputBindings.GamepadAxisCodeFirst,
                GameInputBindings.GamepadAxisCodeLast - GameInputBindings.GamepadAxisCodeFirst + 1)
            .Select(value => new KeyboardBindingOption(value,
                $"{NamedGamepadInput(value)} ({value})")));
        options.AddRange(Enumerable.Range(GameInputBindings.GamepadButtonCodeFirst,
                GameInputBindings.GamepadButtonCodeLast - GameInputBindings.GamepadButtonCodeFirst + 1)
            .Select(value => new KeyboardBindingOption(value,
                $"{NamedGamepadInput(value)} ({value})")));
        if (options.All(option => option.Value != currentValue))
            options.Add(new(currentValue, $"{GameInputBindings.GamepadInputName(currentValue)} ({currentValue}; preserved)"));
        return options;
    }

    private void BindingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is KeyboardBindingRow && e.PropertyName == nameof(KeyboardBindingRow.Value))
            UpdateKeyboardConflicts();
        if (sender is GamepadBindingRow && e.PropertyName == nameof(GamepadBindingRow.Value))
            UpdateGamepadConflicts();
        DraftChanged();
    }

    private void UpdateGamepadConflicts()
    {
        foreach (GamepadBindingRow row in GamepadBindingRows)
        {
            bool conflict = row.IsEditable && row.Value > 0 && GamepadBindingRows.Any(other =>
                other != row && other.IsEditable && other.Value == row.Value &&
                !(row.Value is >= 1 and <= 10 &&
                  (Math.Min(row.Slot, other.Slot), Math.Max(row.Slot, other.Slot)) is
                      (0, 1) or (2, 3) or (4, 5) or (6, 7) or (14, 15)));
            row.SetConflict(conflict);
        }
    }

    private void UpdateKeyboardConflicts()
    {
        foreach (KeyboardBindingRow row in KeyboardBindingRows)
            row.SetConflict(row.IsEditable && row.Value > 0 && KeyboardBindingRows.Any(other =>
                other != row && other.IsEditable && other.Value == row.Value &&
                !((row.Slot == 16 && other.Slot == 17) || (row.Slot == 17 && other.Slot == 16))));
    }

    private string _keyboardCaptureStatus = "Click an action, then press a key. Red duplicates are warnings; Pause and Menu Back may share a key.";
    public string KeyboardCaptureStatus
    {
        get => _keyboardCaptureStatus;
        private set => Set(ref _keyboardCaptureStatus, value);
    }

    private async Task CaptureKeyboardBindingAsync(KeyboardBindingRow row)
    {
        if (!OperatingSystem.IsWindows() || !SettingsEditable || IsGamepadAutoDetecting) return;
        IntPtr window = _gamepadWindowHandle();
        if (window == IntPtr.Zero) return;
        _gamepadAutoDetectCancellation?.Dispose();
        _gamepadAutoDetectCancellation = new CancellationTokenSource();
        CancellationToken token = _gamepadAutoDetectCancellation.Token;
        IsGamepadAutoDetecting = true;
        KeyboardCaptureStatus = $"Press a key for {row.Label}. Use Stop to cancel; Escape can be assigned.";
        try
        {
            int scan = await Task.Run(() => KeyboardKeyCapture.Capture(window, token), CancellationToken.None);
            row.SelectedKey = row.Options.First(option => option.Value == scan);
            KeyboardCaptureStatus = KeyboardBindingRows.Any(other => other != row && other.IsEditable && other.Value == scan)
                ? $"{row.CaptureText} is already assigned to another action. Choose a different key before applying."
                : $"{row.Label}: {row.CaptureText}. Choose Apply settings to save.";
        }
        catch (OperationCanceledException)
        {
            KeyboardCaptureStatus = "Key capture canceled.";
        }
        finally
        {
            IsGamepadAutoDetecting = false;
            _gamepadAutoDetectCancellation?.Dispose();
            _gamepadAutoDetectCancellation = null;
        }
    }

    public void RefreshGamepadDevices()
    {
        string savedSelection = _gamepadDevice;
        string? discoveryError = null;
        GamepadDeviceOptions.Clear();
        GamepadDeviceOptions.Add(new(string.Empty, "No gamepad selected"));
        IReadOnlyList<DirectInputGamepadDevice> devices;
        try
        {
            devices = _enumerateGamepadDevices();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or
            COMException or MarshalDirectiveException or InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            devices = Array.Empty<DirectInputGamepadDevice>();
            discoveryError = ex.Message;
        }
        catch (Exception ex)
        {
            devices = Array.Empty<DirectInputGamepadDevice>();
            discoveryError = ex.Message;
        }

        foreach (DirectInputGamepadDevice device in devices)
        {
            string displayName = devices.Count(other => string.Equals(other.Name, device.Name,
                StringComparison.OrdinalIgnoreCase)) > 1
                ? $"{device.Name} ({device.InstanceGuid.ToString("N")[..8]})"
                : device.Name;
            GamepadDeviceOptions.Add(new(device.InstanceGuid.ToString("D").ToUpperInvariant(), displayName,
                device.InstanceGuid, IsDetected: true));
        }

        GamepadDeviceOption? selected = GamepadDeviceOptions.FirstOrDefault(option =>
            string.Equals(option.Value, savedSelection, StringComparison.OrdinalIgnoreCase));
        if (selected is null)
        {
            DirectInputGamepadDevice[] legacyMatches = devices.Where(device =>
                string.Equals(device.Name, savedSelection, StringComparison.Ordinal)).ToArray();
            if (legacyMatches.Length == 1)
                selected = GamepadDeviceOptions.First(option => option.InstanceGuid == legacyMatches[0].InstanceGuid);
        }
        if (selected is null && !string.IsNullOrEmpty(savedSelection))
        {
            selected = new(savedSelection, $"{savedSelection} (saved; not detected)");
            GamepadDeviceOptions.Add(selected);
        }
        SelectedGamepadDevice = selected ?? GamepadDeviceOptions[0];

        GamepadDeviceStatus = discoveryError is not null
            ? $"Could not enumerate DirectInput controllers: {discoveryError}"
            : devices.Count > 0
                ? $"{devices.Count} DirectInput controller(s) detected. Choose the controller Pitfall should use."
                : "No DirectInput controllers detected. Connect a controller and refresh.";
    }

    private async Task AutoDetectGamepadBindingsAsync(GamepadBindingRow? onlyRow = null)
    {
        if (!CanAutoDetectGamepadBindings)
        {
            GameInstallLocation? location = LocateGameInstall();
            bool gameRunning = IsPitfallRunning || _hasMatchingRunningGame ||
                (location?.IsPlausible == true && GameIsRunning(location.GameDirectory));
            GamepadAutoDetectStatus = gameRunning
                ? "Close Pitfall before starting gamepad capture."
                : "Select a detected DirectInput controller first.";
            return;
        }

        GamepadDeviceOption? selected = SelectedGamepadDevice is { IsDetected: true } current
            ? current
            : GamepadDeviceOptions.SingleOrDefault(option => option.IsDetected && option.InstanceGuid != Guid.Empty);
        if (selected is null)
        {
            GamepadAutoDetectStatus = "Choose the controller Pitfall should use, then start auto-detect.";
            return;
        }
        if (!ReferenceEquals(SelectedGamepadDevice, selected))
            SelectedGamepadDevice = selected;

        GameControlBinding[] actions = GameSettingsVocabulary.ControlBindings(gamepad: true)
            .Where(binding => binding.IsLabelled && (onlyRow is null || binding.Slot == onlyRow.Slot))
            .OrderBy(binding => binding.Slot)
            .ToArray();
        if (actions.Length == 0)
        {
            GamepadAutoDetectStatus = "No labeled gamepad actions are available to capture.";
            return;
        }

        IntPtr windowHandle = _gamepadWindowHandle();
        if (windowHandle == IntPtr.Zero)
        {
            GamepadAutoDetectStatus = "The Gizmo window is not ready for controller capture.";
            return;
        }

        _gamepadAutoDetectCancellation?.Dispose();
        _gamepadAutoDetectCancellation = new CancellationTokenSource();
        CancellationToken token = _gamepadAutoDetectCancellation.Token;
        IsGamepadAutoDetecting = true;
        GamepadAutoDetectStatus = $"Starting full-input capture for {selected.Name}…";
        try
        {
            CapturedGamepadInput[] values = await Task.Run(() => DirectInputGamepadCapture.CaptureGamepadInputs(
                selected.InstanceGuid, windowHandle, actions.Length,
                step => Dispatcher.UIThread.Post(() =>
                {
                    if (!IsGamepadAutoDetecting || step < 1 || step > actions.Length) return;
                    string action = actions[step - 1].Label!;
                    GamepadAutoDetectStatus = $"Move or press the control for {action} ({step} of {actions.Length}); center/release it before the next action.";
                }),
                (step, input) => Dispatcher.UIThread.Post(() =>
                {
                    if (!IsGamepadAutoDetecting || step < 1 || step > actions.Length) return;
                    string action = actions[step - 1].Label!;
                    string namedInput = NamedGamepadInput(input.GamepadInputCode);
                    if (input.DirectionLabel is not null) namedInput += $" · {input.DirectionLabel}";
                    GamepadAutoDetectStatus = $"Detected {namedInput} for {action}. Center/release it for the next action.";
                }),
                message => Dispatcher.UIThread.Post(() =>
                {
                    if (!IsGamepadAutoDetecting) return;
                    GamepadAutoDetectStatus = $"Could not assign that movement: {message}. For the D-pad, press one cardinal direction at a time.";
                }), token, GamepadDetectionDeadzone / 100), CancellationToken.None);

            int unsupported = values.Select(value => value.GamepadInputCode)
                .FirstOrDefault(value => !GameInputBindings.IsSupportedGamepadValue(value), -1);
            if (unsupported >= 0)
                throw new InvalidOperationException(
                    $"The controller reported {GameInputBindings.GamepadInputName(unsupported)}, which is outside the game's supported binding codes. No bindings were changed.");

            for (int index = 0; index < actions.Length; index++)
            {
                GamepadBindingRow row = GamepadBindingRows.First(item => item.Slot == actions[index].Slot);
                row.SelectedInput = row.Options.FirstOrDefault(option => option.Value == values[index].GamepadInputCode);
                row.SetCapturedDirectionLabel(values[index].DirectionLabel);
            }
            GamepadAutoDetectStatus = $"Captured and staged {actions.Length} gamepad inputs for {selected.Name}. Review them, then choose Apply settings.";
        }
        catch (OperationCanceledException)
        {
            GamepadAutoDetectStatus = "Gamepad capture canceled. No bindings were changed.";
        }
        catch (Exception error) when (error is COMException or MarshalDirectiveException or DllNotFoundException or EntryPointNotFoundException or
                                      InvalidOperationException or UnauthorizedAccessException or ArgumentException or
                                      PlatformNotSupportedException or System.Security.SecurityException)
        {
            GamepadAutoDetectStatus = $"Gamepad capture stopped safely. No bindings were changed. {error.Message}";
        }
        catch (Exception error)
        {
            GamepadAutoDetectStatus = $"Gamepad capture stopped safely. No bindings were changed. Unexpected error: {error.Message}";
        }
        finally
        {
            IsGamepadAutoDetecting = false;
            _gamepadAutoDetectCancellation?.Dispose();
            _gamepadAutoDetectCancellation = null;
        }
    }

    private void CancelGamepadAutoDetect()
    {
        if (!IsGamepadAutoDetecting) return;
        GamepadAutoDetectStatus = "Canceling gamepad capture…";
        _gamepadAutoDetectCancellation?.Cancel();
    }

    private async Task TestGamepadLayoutAsync()
    {
        if (!CanTestGamepadLayout)
        {
            GamepadAutoDetectStatus = IsPitfallRunning || _hasMatchingRunningGame
                ? "Close Pitfall before starting the full controller test."
                : "Select a detected controller first.";
            return;
        }

        GamepadDeviceOption? selected = SelectedGamepadDevice is { IsDetected: true } current
            ? current
            : GamepadDeviceOptions.SingleOrDefault(option => option.IsDetected && option.InstanceGuid != Guid.Empty);
        if (selected is null) return;
        if (!ReferenceEquals(SelectedGamepadDevice, selected)) SelectedGamepadDevice = selected;

        IntPtr windowHandle = _gamepadWindowHandle();
        if (windowHandle == IntPtr.Zero)
        {
            GamepadAutoDetectStatus = "The Gizmo window is not ready for controller testing.";
            return;
        }

        _gamepadAutoDetectCancellation?.Dispose();
        _gamepadAutoDetectCancellation = new CancellationTokenSource();
        CancellationToken token = _gamepadAutoDetectCancellation.Token;
        IsGamepadAutoDetecting = true;
        GamepadLayoutInputs.Clear();
        GamepadAutoDetectStatus = $"Reading all controls on {selected.Name}…";
        try
        {
            await Task.Run(() => DirectInputGamepadCapture.MonitorInputs(
                selected.InstanceGuid, windowHandle,
                layout => Dispatcher.UIThread.Post(() =>
                {
                    GamepadLayoutInputs.Clear();
                    foreach (DirectInputGamepadInput input in layout)
                    {
                        _gamepadNames.TryGetValue(input.GamepadInputCode?.ToString() ?? input.Key, out string? name);
                        GamepadLayoutInputs.Add(new(input.Key, input.Kind, input.Name, input.GamepadInputCode, name ?? ""));
                    }
                    GamepadAutoDetectStatus = $"Found {layout.Count(input => input.Kind == "Button")} buttons, " +
                        $"{layout.Count(input => input.Kind == "Axis")} axes, and " +
                        $"{layout.Count(input => input.Kind == "D-pad")} D-pad hats. Move or press a control to see it update.";
                }),
                readings => Dispatcher.UIThread.Post(() =>
                {
                    foreach (DirectInputGamepadInputReading reading in readings)
                    {
                        GamepadLayoutInputRow? row = GamepadLayoutInputs.FirstOrDefault(input => input.Key == reading.Key);
                        if (row is not null) row.Reading = reading.Value;
                    }
                }), token), CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            GamepadAutoDetectStatus = "Full controller test stopped.";
        }
        catch (Exception error) when (error is COMException or MarshalDirectiveException or DllNotFoundException or EntryPointNotFoundException or
                                      InvalidOperationException or UnauthorizedAccessException or ArgumentException or
                                      PlatformNotSupportedException or System.Security.SecurityException)
        {
            GamepadAutoDetectStatus = $"Controller test stopped safely. {error.Message}";
        }
        catch (Exception error)
        {
            GamepadAutoDetectStatus = $"Controller test stopped safely. Unexpected error: {error.Message}";
        }
        finally
        {
            IsGamepadAutoDetecting = false;
            _gamepadAutoDetectCancellation?.Dispose();
            _gamepadAutoDetectCancellation = null;
        }
    }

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
                foreach (DisplayModeChoice mode in DisplayModes.SelectionOrder)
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
            _gamepadDevice = snapshot?.GamepadDevice ?? string.Empty;
            RefreshGamepadDevices();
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
                    row.CaptureCommand = new Relay(() => _ = CaptureKeyboardBindingAsync(row), () => row.IsEditable);
                    row.ClearCommand = new Relay(
                        () => row.SelectedKey = row.Options.First(option => option.Value == GameInputBindings.Unbound),
                        () => row.IsEditable);
                    row.PropertyChanged += BindingChanged;
                    KeyboardBindingRows.Add(row);
                }
                UpdateKeyboardConflicts();
                IReadOnlyList<GameControlBinding> gamepadSlots = GameSettingsVocabulary.ControlBindings(gamepad: true);
                for (int i = 0; i < gamepadSlots.Count && i < snapshot.GamepadBindings.Count; i++)
                {
                    GameControlBinding binding = gamepadSlots[i];
                    string label = binding.Label ?? "Unlabelled slot";
                    var row = new GamepadBindingRow(binding.Slot, label, binding.RegistryName,
                        GamepadOptionsFor(snapshot.GamepadBindings[i]), snapshot.GamepadBindings[i],
                        binding.IsLabelled && SettingsEditable);
                    row.CaptureCommand = new Relay(() => _ = AutoDetectGamepadBindingsAsync(row), () => row.IsEditable);
                    row.PropertyChanged += BindingChanged;
                    GamepadBindingRows.Add(row);
                }
                UpdateGamepadConflicts();
                UndecodedText = snapshot.HasUndecodedOptionBits ? $"Unidentified graphics bits: 0x{snapshot.UndecodedOptionBits:X}" : "";
            }
            DisplayModeChoice? actual = status.IsInstalled && location is not null ? DisplayShim.ReadMode(location.GameDirectory) : null;
            OnPropertyChanged(nameof(KeyboardDisplayRows));
            OnPropertyChanged(nameof(GamepadDisplayRows));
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
            _wireframeMode = status.IsInstalled && location is not null &&
                DisplayShim.ReadWireframeMode(location.GameDirectory);
            _effectorDebugDraw = status.IsInstalled && location is not null &&
                DisplayShim.ReadEffectorDebugDraw(location.GameDirectory);
            _freeCameraExperiment = status.IsInstalled && location is not null &&
                DisplayShim.ReadFreeCameraExperiment(location.GameDirectory);
            _instanceBoundsDebug = status.IsInstalled && location is not null &&
                DisplayShim.ReadInstanceBoundsDebug(location.GameDirectory);
            int installedFrameLimit = status.IsInstalled && location is not null
                ? DisplayShim.ReadFrameLimitFps(location.GameDirectory) : 0;
            _frameLimitEnabled = installedFrameLimit > 0;
            if (installedFrameLimit > 0) _frameLimitFps = installedFrameLimit;
            _vSync = status.IsInstalled && location is not null ? DisplayShim.ReadVSync(location.GameDirectory) : true;
            _modernHudCorners = status.IsInstalled && location is not null && DisplayShim.ReadModernHudCorners(location.GameDirectory);
            _hudPositionMigrationPending = status.IsInstalled && location is not null &&
                DisplayShim.NeedsHudPositionMigration(location.GameDirectory);
            _appliedDraft = _helperTrusted && snapshot is not null ? GetDraft() : null;
            _verifiedHelperDirectory = _helperTrusted ? location?.GameDirectory : null;
            _baselineDraft = GetDraft();
            if (_baselineDraft is not null && snapshot is not null)
                _baselineDraft = _baselineDraft with { GamepadDevice = snapshot.GamepadDevice };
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
            GamepadBindingRows.Select(row => row.Value).ToArray(), _gamepadDevice,
            FrameLimitEnabled ? FrameLimitFps : 0, VSync, WireframeMode, EffectorDebugDraw,
            FreeCameraExperiment, InstanceBoundsDebug);
    }

    private static bool DraftsEqual(GameSettingsDraft? left, GameSettingsDraft? right)
    {
        if (left is null || right is null) return left is null && right is null;
        return left.Graphics == right.Graphics && left.Distance == right.Distance &&
            left.Resolution == right.Resolution && left.VideoScaling == right.VideoScaling &&
            left.Presentation == right.Presentation && left.FovScale.Equals(right.FovScale) &&
            left.SkipIntro == right.SkipIntro && left.ModernHudCorners == right.ModernHudCorners &&
            left.ShowFpsCounter == right.ShowFpsCounter && left.FrameLimitFps == right.FrameLimitFps && left.VSync == right.VSync &&
            left.WireframeMode == right.WireframeMode &&
            left.EffectorDebugDraw == right.EffectorDebugDraw &&
            left.FreeCameraExperiment == right.FreeCameraExperiment &&
            left.InstanceBoundsDebug == right.InstanceBoundsDebug &&
            (left.KeyboardBindings ?? Array.Empty<int>()).SequenceEqual(right.KeyboardBindings ?? Array.Empty<int>()) &&
            (left.GamepadBindings ?? Array.Empty<int>()).SequenceEqual(right.GamepadBindings ?? Array.Empty<int>()) &&
            string.Equals(left.GamepadDevice, right.GamepadDevice, StringComparison.Ordinal);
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
        OnPropertyChanged(nameof(SettingsApplyHint));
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
        if (HasOnlyControlChanges && CanApplySettings && draft is not null && _writer is not null)
        {
            GameSettingsWriteResult controlsResult = GameSettingsApplication.ApplyControls(_writer, draft);
            Notice = controlsResult.Message;
            RecordGizmoAction("game_settings_apply", "completed", controlsResult.Success ? "applied" : "failed",
                correlationId, executablePath, null, new { message = Notice, controlsOnly = true });
            if (controlsResult.Success)
            {
                _baselineDraft = draft;
                if (_appliedDraft is not null) _appliedDraft = draft;
            }
            DraftChanged();
            return;
        }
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
        WireframeMode = false;
        EffectorDebugDraw = false;
        FreeCameraExperiment = false;
        InstanceBoundsDebug = false;
        FrameLimitEnabled = false;
        FrameLimitFps = 60;
        VSync = true;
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
                    objectGravity = SelectedObjectGravity,
                    launchCheatCount = SelectedLaunchCheatCount,
                    liveCheatStatus = LiveCheatStatus,
                    currentLevel = CurrentLevel,
                    currentLevelName = CurrentLevelName,
                    currentLevelCrc = CurrentLevelCrc,
                    currentLevelFresh = CurrentLevelIsFresh,
                    idolCount = _lastRuntimeTelemetry?.IdolCount,
                    speedrunTimers = CreateSpeedrunTimerStatus(),
                    playerState = new { index = _lastRuntimeTelemetry?.PlayerStateIndex, name = _lastRuntimeTelemetry?.PlayerStateName },
                    harryX = _lastRuntimeTelemetry?.HarryX,
                    harryY = _lastRuntimeTelemetry?.HarryY,
                    harryZ = _lastRuntimeTelemetry?.HarryZ,
                    keyboardBindings = GameInputBindings.LabelledSlotValues(
                        KeyboardBindingRows.Select(row => row.Value).ToArray(), gamepad: false),
                    gamepadBindings = GameInputBindings.LabelledSlotValues(
                        GamepadBindingRows.Select(row => row.Value).ToArray(), gamepad: true)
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
        if (operation is "selector-unlock" or "selector-auto")
            return await SetLiveItemSelectorAsync(operation == "selector-unlock", "cli");
        if (operation is not ("read" or "add" or "remove"))
            return new(false, "Inventory operation must be read, add, remove, selector-unlock, or selector-auto.");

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
            return new(false, "Use one of the supported item IDs: canteen, sling, torch, shield, gas-mask, raft, pickaxes, tnt, stink-bomb.");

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

    public async Task<GizmoControlResponse> HandleLiveHealthControlRequestAsync(GizmoControlRequest request)
    {
        string operation = request.ResourceOperation?.Trim().ToLowerInvariant() ?? "";
        if (operation is not ("read" or "set" or "watch"))
            return new(false, "Health operation must be read, set, or watch.");

        int watchSeconds = request.DurationSeconds ?? 2;
        if (operation == "watch" && watchSeconds is < 1 or > 10)
            return new(false, "Health watch duration must be from 1 to 10 seconds.");

        string? executablePath = CurrentExecutablePath();
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
            return new(false, "No matching Pitfall process is running.");

        string correlationId = Guid.NewGuid().ToString("N");
        PcLiveResourceAmountResult before = await PcLiveResourceAmountService.ReadAsync(processId.Value, executablePath);
        if (!before.Success || before.Amounts is not { } current)
            return new(false, before.Message);

        if (operation == "watch")
        {
            var timer = Stopwatch.StartNew();
            var samples = new List<(long ElapsedMilliseconds, PcLiveResourceAmounts Amounts)> { (0, current) };
            while (timer.Elapsed < TimeSpan.FromSeconds(watchSeconds))
            {
                await Task.Delay(100);
                PcLiveResourceAmountResult sample = await PcLiveResourceAmountService.ReadAsync(processId.Value, executablePath);
                if (!sample.Success || sample.Amounts is not { } observed)
                {
                    var partial = samples.Select(item => new
                    {
                        elapsedMilliseconds = item.ElapsedMilliseconds,
                        healthCurrent = item.Amounts.HealthCurrent,
                        healthMaximum = item.Amounts.HealthMaximum
                    }).ToArray();
                    return new(false, $"Health watch stopped after {samples.Count} reads: {sample.Message}",
                        new { processId, durationMilliseconds = timer.ElapsedMilliseconds, samples = partial });
                }
                samples.Add((timer.ElapsedMilliseconds, observed));
            }

            PcLiveResourceAmounts final = samples[^1].Amounts;
            bool maximumStayedStable = samples.All(item => item.Amounts.HealthMaximum == samples[0].Amounts.HealthMaximum);
            var history = samples.Select(item => new
            {
                elapsedMilliseconds = item.ElapsedMilliseconds,
                healthCurrent = item.Amounts.HealthCurrent,
                healthMaximum = item.Amounts.HealthMaximum
            }).ToArray();
            string summary = maximumStayedStable
                ? $"Health maximum stayed at {final.HealthMaximum} for {timer.ElapsedMilliseconds} ms across {samples.Count} reads."
                : $"Health maximum changed from {samples[0].Amounts.HealthMaximum} to {final.HealthMaximum} during {timer.ElapsedMilliseconds} ms.";
            SetLiveResourceAmountValues(final);
            _liveResourceAmountsLoaded = true;
            OnPropertyChanged(nameof(CanEditLiveResourceAmounts));
            LiveResourceStatus = summary;
            RecordGizmoAction("live_resource_health_watch", "completed", maximumStayedStable ? "stable" : "changed",
                correlationId, executablePath, processId,
                new { source = "cli", durationMilliseconds = timer.ElapsedMilliseconds, maximumStayedStable, samples = history });
            return new(true, summary, new { processId, executablePath, durationMilliseconds = timer.ElapsedMilliseconds,
                maximumStayedStable, samples = history });
        }
        if (operation == "read")
        {
            SetLiveResourceAmountValues(current);
            _liveResourceAmountsLoaded = true;
            OnPropertyChanged(nameof(CanEditLiveResourceAmounts));
            RecordGizmoAction("live_resource_amounts_read", "completed", "read", correlationId,
                executablePath, processId, new { source = "cli", before.Message, amounts = current });
            return new(true, before.Message, new { processId, executablePath, amounts = current });
        }

        if (request.HealthCurrent is not int healthCurrent || request.HealthMaximum is not int healthMaximum)
            return new(false, "Set both health current and health maximum, for example: control health set 1 1.");

        var requested = new PcLiveResourceAmounts(healthCurrent, healthMaximum,
            current.CanteenCurrent, current.CanteenMaximum);
        if (!requested.IsValid)
            return new(false, "Health maximum must be 1–10, and current health must be from 0 through that maximum.");

        RecordGizmoAction("live_resource_amounts_apply", "started", "pending", correlationId,
            executablePath, processId, new { source = "cli", requested });
        PcLiveResourceAmountResult result = await PcLiveResourceAmountService.ApplyAsync(
            processId.Value, executablePath, _shimSourcePath(), requested);
        if (result.Amounts is { } actual)
        {
            SetLiveResourceAmountValues(actual);
            _liveResourceAmountsLoaded = true;
            OnPropertyChanged(nameof(CanEditLiveResourceAmounts));
        }
        LiveResourceStatus = result.Message;
        RecordGizmoAction("live_resource_amounts_apply", "completed", result.Success ? "applied" : "failed",
            correlationId, executablePath, processId,
            new { source = "cli", requested, result.Message, actual = result.Amounts });
        return new(result.Success, result.Message, new { processId, executablePath, amounts = result.Amounts });
    }

    public async Task<GizmoControlResponse> HandleLevelEntitiesControlRequestAsync(string source = "cli")
    {
        string? executablePath = CurrentExecutablePath();
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null) return new(false, "No matching Pitfall process is running.");
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("level_entities_read", "started", "pending", correlationId,
            executablePath, processId, new { source });
        GizmoControlResponse response = await PcLaunchCheatService.ReadLevelEntitiesAsync(processId.Value, executablePath);
        RecordGizmoAction("level_entities_read", "completed", response.Success ? "read" : "failed", correlationId,
            executablePath, processId, new { source, response.Message });
        return response;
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
                idolCount = telemetry?.IdolCount,
                harryX = telemetry?.HarryX, harryY = telemetry?.HarryY, harryZ = telemetry?.HarryZ,
                positionW = telemetry?.PositionW, activeCharacter = telemetry?.ActiveCharacter });
        return new(result.Success, result.Message, telemetry is null ? null : new
        {
            processId,
            currentLevel = telemetry.CurrentLevel,
            currentLevelName = PcLevelNames.Resolve(telemetry.CurrentLevelCrc),
            currentLevelCrc = telemetry.CurrentLevelCrc,
            idolCount = telemetry.IdolCount,
            levelSource = "guarded ERLevel resource CRC",
            harryPosition = new { x = telemetry.HarryX, y = telemetry.HarryY, z = telemetry.HarryZ,
                rawW = telemetry.PositionW },
            positionSource = "EIPlayer::m_positionPlayer at actor +0x320",
            positionRuntimeValidated = false,
            playerState = new { index = telemetry.PlayerStateIndex, name = telemetry.PlayerStateName },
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

        string responseMessage = configuration.Cheats?.StinkBombs is null
            ? "Gizmo configuration applied."
            : "Gizmo configuration applied. The legacy stinkBombs cheat field was ignored; use live inventory Add/Remove instead.";
        return new(true, responseMessage, new
        {
            gameExecutable = GameInstallExecutablePath,
            gameRunning = IsPitfallRunning || _hasMatchingRunningGame,
            settingsPending = HasPendingChanges,
            character = SelectedCharacterCheat,
            speed = SelectedSpeedCheat,
            speedPercent = SpeedPercent,
            objectGravity = SelectedObjectGravity,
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
            if (settings.FrameLimitFps is int fps && fps is < 0 or > 240)
                return "FPS limit must be 0 (off) or between 1 and 240.";
        }

        if (configuration.Cheats is { } cheats)
        {
            if (cheats.Character is { } character && !CharacterCheatOptions.Contains(character, StringComparer.Ordinal))
                return $"Unknown character '{character}'. Use an exact character choice from Gizmo.";
            if (cheats.Speed is { } speed && !IsKnownSpeedChoice(speed))
                return "Speed must be Normal, Super Slow Motion, Slow Motion, Fast Motion, or Custom.";
            if (cheats.SpeedPercent is int speedPercent && speedPercent is < MinimumSpeedPercent or > MaximumSpeedPercent)
                return $"Speed must be between {MinimumSpeedPercent}% and {MaximumSpeedPercent}%.";
            if (cheats.ObjectGravity is { } objectGravity && !IsKnownObjectGravityChoice(objectGravity))
                return "Object gravity must be Normal, Low Gravity Objects, or No Gravity Objects.";
        }
        return null;
    }
    private string? StageControlSettings(GizmoControlGameSettings settings)
    {
        if (settings.GamepadDevice is { } gamepadDevice)
        {
            GamepadDeviceOption? selected = GamepadDeviceOptions.FirstOrDefault(option =>
                string.Equals(option.Value, gamepadDevice, StringComparison.Ordinal));
            if (selected is null)
                return "That gamepad device is not currently detected. Refresh the controller list and choose a listed device.";
            SelectedGamepadDevice = selected;
        }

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
        if (settings.VSync is bool vSync) VSync = vSync;
        if (settings.FrameLimitFps is int fpsLimit)
        {
            FrameLimitEnabled = fpsLimit > 0;
            if (fpsLimit > 0) FrameLimitFps = fpsLimit;
        }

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
                row.SelectedInput = row.Options.FirstOrDefault(option => option.Value == mergedGamepadBindings[slot]);
            }

        return null;
    }

    private string? StageControlCheats(GizmoControlCheats cheats)
    {
        bool objectGravityOnly = cheats.ObjectGravity is not null && cheats.Character is null && cheats.Speed is null &&
            cheats.BottomlessCanteen is null && cheats.Hyperpunch is null && cheats.StinkBombs is null &&
            cheats.Pitfall1 is null && cheats.Pitfall2 is null && cheats.SpeedPercent is null;
        if (cheats.Character is { } character && !CharacterCheatOptions.Contains(character, StringComparer.Ordinal))
            return $"Unknown character '{character}'. Use an exact character choice from Gizmo.";
        if (cheats.Speed is { } speed && !IsKnownSpeedChoice(speed))
            return "Speed must be Normal, Super Slow Motion, Slow Motion, Fast Motion, or Custom.";
        if (cheats.SpeedPercent is int requestedSpeedPercent && requestedSpeedPercent is < MinimumSpeedPercent or > MaximumSpeedPercent)
            return $"Speed must be between {MinimumSpeedPercent}% and {MaximumSpeedPercent}%.";
        if (cheats.ObjectGravity is { } gravity && !IsKnownObjectGravityChoice(gravity))
            return "Object gravity must be Normal, Low Gravity Objects, or No Gravity Objects.";

        _batchingControlCheats = true;
        try
        {
            if (cheats.Character is not null) SelectedCharacterCheat = cheats.Character;
            if (cheats.Speed is not null) SelectedSpeedCheat = cheats.Speed;
            if (cheats.SpeedPercent is int speedPercent) SpeedPercent = speedPercent;
            if (cheats.ObjectGravity is not null) SelectedObjectGravity = cheats.ObjectGravity;
            if (cheats.BottomlessCanteen is bool canteen) BottomlessCanteenCheat = canteen;
            if (cheats.Hyperpunch is bool hyperpunch) HyperpunchCheat = hyperpunch;

            if (cheats.Pitfall1 is bool pitfall1) Pitfall1Cheat = pitfall1;
            if (cheats.Pitfall2 is bool pitfall2) Pitfall2Cheat = pitfall2;
        }
        finally
        {
            _batchingControlCheats = false;
        }

        if (objectGravityOnly) _ = ApplyLiveGravityAsync();
        else LaunchCheatSelectionChanged();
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
        if (HasOnlyControlChanges && CanApplySettings)
        {
            ApplySettings();
            if (HasUnappliedDraftChanges) return;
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
        if (cheatSelection.Character is not ("None" or "Pitfall Harry"))
        {
            string? characterError = PcLaunchCheatService.ValidateCharacterChoice(cheatSelection.Character, executablePath);
            if (characterError is not null)
            {
                Notice = characterError;
                RecordGizmoAction("game_launch", "completed", "rejected", launchCorrelationId,
                    executablePath, null, new { message = Notice, requestedCharacter = cheatSelection.Character });
                return;
            }
        }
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
            Process? tracked = _launchedGameProcess;
            int? exactProcessId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
            if (exactProcessId is null)
            {
                TryReleaseGamePointer(null);
                IsPitfallRunning = false;
                Notice = "Pitfall is no longer running under the selected game path.";
                TryRecordGameExitAction("completed", "not_found", correlationId, executablePath,
                    null, new { message = Notice, trackedProcessIgnored = tracked is not null });
                return;
            }

            TryRecordGameExitAction("started", "pending", correlationId, executablePath,
                exactProcessId, new { processIds = new[] { exactProcessId.Value }, method = "verified_process_stop" });
            TryReleaseGamePointer(tracked);
            string exitMode = TerminatePitfallProcess(exactProcessId.Value, executablePath!);
            bool stillRunning = FindRunningGameProcessId(executablePath!) is not null;
            if (!stillRunning)
            {
                if (tracked is not null)
                {
                    _launchedGameProcess = null;
                    tracked?.Dispose();
                }
                IsPitfallRunning = false;
                WindowsDesktopRecoverySnapshot? desktopRecovery = TryReleaseGamePointer(null);
                Notice = "Pitfall stopped. Save in-game before using Exit Pitfall; this bypasses Pitfall's failing shutdown path.";
                RefreshLiveCheatAvailability();
                TryRecordGameExitAction("completed", exitMode, correlationId, executablePath,
                    exactProcessId, new { message = Notice, desktopRecovery, method = "verified_process_stop" });
            }
            else
            {
                IsPitfallRunning = true;
                Notice = "Pitfall is still running. Gizmo kept its state so you can try Exit again.";
                TryRecordGameExitAction("completed", "still_running", correlationId, executablePath,
                    exactProcessId, new { message = Notice });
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

    private static string TerminatePitfallProcess(int processId, string expectedExecutablePath)
    {
        using Process process = Process.GetProcessById(processId);
        process.Refresh();
        if (process.HasExited) return "already_exited";
        string? imagePath = process.MainModule?.FileName;
        if (imagePath is null || !string.Equals(Path.GetFullPath(imagePath),
                Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The process identity changed before Exit Pitfall could stop it.");

        // The normal WM_CLOSE/CRT teardown path is where the reported R6025 dialog appears.
        // Stop only this verified game process; never kill a launcher or its process tree.
        process.Kill(entireProcessTree: false);
        if (!process.WaitForExit(5000))
            throw new TimeoutException($"Pitfall process {processId} did not exit within five seconds.");
        TryReleaseGamePointer(process);
        return "verified_process_stopped";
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
                StartQueuedLiveGravityApply();
            });
        }
    }

    private async Task ApplyLiveCheatsAsync()
    {
        if (_isApplyingLaunchCheats || IsApplyingLiveCheats || _isApplyingLiveSpeed || _isApplyingLiveGravity)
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
            StartQueuedLiveGravityApply();
        }
    }

    private async Task ApplyLiveSpeedAsync()
    {
        if (_isApplyingLaunchCheats || IsApplyingLiveCheats || _isApplyingLiveSpeed || _isApplyingLiveGravity)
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
            StartQueuedLiveGravityApply();
        }
    }

    private async Task ApplyLiveGravityAsync()
    {
        if (_isApplyingLaunchCheats || IsApplyingLiveCheats || _isApplyingLiveSpeed || _isApplyingLiveGravity)
        {
            _liveGravityApplyQueued = true;
            return;
        }

        GameInstallLocation? location = LocateGameInstall();
        if (location?.IsPlausible != true)
        {
            LiveCheatStatus = "Object gravity choice saved for the next launch; the selected game install was not found.";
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
                LiveCheatStatus = "Object gravity choice saved for the next launch; Pitfall is not running.";
                return;
            }
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            LiveCheatStatus = $"Gizmo could not attach to the running Pitfall process: {error.Message}";
            return;
        }

        PcLaunchCheatSelection selection = CreateLaunchCheatSelection();
        string objectGravity = selection.ObjectGravity;
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction("live_object_gravity_apply", "started", "pending", correlationId,
            executablePath, processId, new { objectGravity });
        _isApplyingLiveGravity = true;
        LiveCheatStatus = $"Applying object gravity: {objectGravity}…";
        try
        {
            LiveCheatStatus = await PcLaunchCheatService.ApplyLiveCheatsAsync(
                processId, executablePath, _shimSourcePath(), selection,
                (int)StClaireMotionPercent, gravityOnly: true);
            RecordGizmoAction("live_object_gravity_apply", "completed",
                LiveCheatStatus.StartsWith("Applied and verified object gravity", StringComparison.OrdinalIgnoreCase)
                    ? "applied" : "failed",
                correlationId, executablePath, processId, new { objectGravity, result = LiveCheatStatus });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or
                                      Win32Exception or ArgumentException or System.Security.SecurityException)
        {
            LiveCheatStatus = $"Live object-gravity change failed safely: {error.Message}";
            RecordGizmoAction("live_object_gravity_apply", "completed", "failed", correlationId,
                executablePath, processId, new { objectGravity, error = error.Message });
        }
        finally
        {
            _isApplyingLiveGravity = false;
            StartQueuedLiveCheatApply();
            StartQueuedLiveSpeedApply();
            StartQueuedLiveGravityApply();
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
                _liveIdolCountDraftDirty = false;
                _observedIdolCount = count;
                _idolBalanceChangeTracker.ResetBaseline();
                OnPropertyChanged(nameof(ObservedIdolCount));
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
                _liveIdolCountDraftDirty = false;
                _observedIdolCount = actual;
                OnPropertyChanged(nameof(ObservedIdolCount));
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
            _idolBalanceChangeTracker.ResetBaseline();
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
        OnPropertyChanged(nameof(CanSetLiveItemSelector));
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
            OnPropertyChanged(nameof(CanSetLiveItemSelector));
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
        OnPropertyChanged(nameof(CanSetLiveItemSelector));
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
            OnPropertyChanged(nameof(CanSetLiveItemSelector));
            ((Relay)ReadLiveInventoryCommand).Raise();
            RaiseLiveInventoryCommands();
        }
    }

    private void RaiseLiveInventoryCommands()
    {
        foreach (LiveInventoryItemRow row in LiveInventoryItems) row.RaiseCommands();
        ((Relay)UnlockLiveItemSelectorCommand).Raise();
        ((Relay)RestoreLiveItemSelectorProgressionCommand).Raise();
    }

    private async Task<GizmoControlResponse> SetLiveItemSelectorAsync(bool unlockImmediately, string source)
    {
        if (!CanSetLiveItemSelector) return new(false, "Pitfall must be running in stable gameplay before changing the item selector.");
        string? executablePath = CurrentExecutablePath();
        int? processId = executablePath is null ? null : FindRunningGameProcessId(executablePath);
        if (processId is null || executablePath is null)
            return new(false, "No matching Pitfall process is available to change the item selector.");

        _isSettingLiveItemSelector = true;
        OnPropertyChanged(nameof(CanSetLiveItemSelector));
        RaiseLiveInventoryCommands();
        string operation = unlockImmediately ? "live_item_selector_unlock" : "live_item_selector_auto";
        string correlationId = Guid.NewGuid().ToString("N");
        RecordGizmoAction(operation, "started", "pending", correlationId, executablePath, processId,
            new { source, unlockImmediately });
        try
        {
            PcLiveInventoryGrantResult result = await PcLiveInventoryGrantService.SetItemSelectorAsync(
                processId.Value, executablePath, _shimSourcePath(), unlockImmediately);
            LiveItemSelectorStatus = result.Message;
            LiveInventoryStatus = result.Message;
            RecordGizmoAction(operation, "completed", result.Success ? "applied" : "failed",
                correlationId, executablePath, processId, new
                {
                    source,
                    result.Message,
                    actualUnlocked = result.State?.ItemSelectorUnlocked,
                    resultState = result.State?.Status
                });
            return new(result.Success, result.Message, new
            {
                processId,
                itemSelectorUnlocked = result.State?.ItemSelectorUnlocked,
                resultState = result.State?.Status
            });
        }
        finally
        {
            _isSettingLiveItemSelector = false;
            OnPropertyChanged(nameof(CanSetLiveItemSelector));
            RaiseLiveInventoryCommands();
        }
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

        _healthChangeTracker.ResetBaseline();
        _healthZeroTransitionTracker.ResetBaseline();
        _isApplyingLiveResourceAmounts = true;
        OnPropertyChanged(nameof(CanEditLiveResourceAmounts));
        LiveResourceStatus = "Applying the amounts and collecting a HUD snapshot…";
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
        SelectedCharacterCheat, SelectedSpeedCheat, SpeedPercent, SelectedObjectGravity, BottomlessCanteenCheat, HyperpunchCheat,
        Pitfall1Cheat, Pitfall2Cheat);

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
        if (_isApplyingLaunchCheats || IsApplyingLiveCheats || _isApplyingLiveGravity)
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
        if (!_liveCheatApplyQueued || _isApplyingLaunchCheats || IsApplyingLiveCheats || _isApplyingLiveGravity) return;
        _liveCheatApplyQueued = false;
        if (!IsPitfallRunning && !_hasMatchingRunningGame) return;
        LiveCheatStatus = "Applying the latest selected cheats automatically to the running game…";
        _ = ApplyLiveCheatsAsync();
    }

    private void StartQueuedLiveSpeedApply()
    {
        if (!_liveSpeedApplyQueued || _isApplyingLaunchCheats || IsApplyingLiveCheats ||
            _isApplyingLiveSpeed || _isApplyingLiveGravity) return;
        _liveSpeedApplyQueued = false;
        if (!IsPitfallRunning && !_hasMatchingRunningGame) return;
        _ = ApplyLiveSpeedAsync();
    }

    private void StartQueuedLiveGravityApply()
    {
        if (!_liveGravityApplyQueued || _isApplyingLaunchCheats || IsApplyingLiveCheats ||
            _isApplyingLiveSpeed || _isApplyingLiveGravity) return;
        _liveGravityApplyQueued = false;
        _ = ApplyLiveGravityAsync();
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
            bool migratedStinkBombToggle = saved.StinkBombs;
            string savedCharacter = migratedNativeLabel ? "Native Athlete" : migratedCharacterLabel ? migratedLabel! : saved.Character;
            _selectedCharacterCheat = savedCharacter == "None" ? "Pitfall Harry" : CharacterCheatOptions.Contains(savedCharacter) ? savedCharacter : "Pitfall Harry";
            string savedSpeedChoice = NormalizeSpeedChoice(saved.Speed);
            string savedObjectGravity = NormalizeObjectGravityChoice(saved.ObjectGravity);
            bool migratedObjectGravity = !IsKnownObjectGravityChoice(saved.ObjectGravity);
            _speedPercent = Math.Clamp(saved.SpeedPercent ?? PresetSpeedPercent(savedSpeedChoice) ?? 100,
                MinimumSpeedPercent, MaximumSpeedPercent);
            _selectedSpeedCheat = savedSpeedChoice == "Custom" && saved.SpeedPercent is null
                ? "Custom" : SpeedChoiceForPercent(_speedPercent);
            _selectedObjectGravity = savedObjectGravity;
            _stClaireMotionPercent = Math.Clamp(saved.StClaireMotionPercent, 0, 100);
            _bottomlessCanteenCheat = saved.BottomlessCanteen;
            _hyperpunchCheat = saved.Hyperpunch;

            _pitfall1Cheat = saved.Pitfall1;
            _pitfall2Cheat = saved.Pitfall2;
            if (migratedNativeLabel || migratedCharacterLabel || migratedStinkBombToggle || migratedObjectGravity)
                SaveCheatPreferences();
            CheatPreferencesStatus = migratedStinkBombToggle
                ? "Stink Bomb is now managed by the live inventory Add/Remove controls."
                : migratedNativeLabel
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
                ObjectGravity = _selectedObjectGravity,
                StClaireMotionPercent = (int)_stClaireMotionPercent,
                BottomlessCanteen = _bottomlessCanteenCheat,
                Hyperpunch = _hyperpunchCheat,
                // The legacy Stink Bomb cheat field is read for migration, but never persisted.
                Pitfall1 = _pitfall1Cheat,
                Pitfall2 = _pitfall2Cheat
            };
            File.WriteAllText(_cheatPreferencesPath, JsonSerializer.Serialize(saved, new JsonSerializerOptions { WriteIndented = true }));
            CheatPreferencesStatus = "Cheat selections saved beside Gizmo86.";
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
            _autoPauseTimersOnFocusLoss = saved.AutoPauseOnFocusLoss;
            _globalElapsedTicks = Math.Max(0, saved.GlobalElapsedTicks);
            _globalFramesInSecond = saved.GlobalFramesInSecond is long globalFrames ? Math.Max(0, globalFrames) : null;
            _pendingResumeLevelCrc = saved.ActiveLevelCrc;
            _pendingResumeSplitVisit = saved.ActiveSplitVisitNumber;
            _pendingResumeGameProcessId = saved.GameProcessId;
            foreach (SavedLevelRecord record in saved.LevelRecords ?? [])
                if (record.LevelCrc != 0 && record.LatestTicks >= 0 &&
                    (record.PersonalBestTicks is null || record.PersonalBestTicks > 0) &&
                    (record.LatestFramesInSecond is null or >= 0) &&
                    (record.PersonalBestFramesInSecond is null or >= 0))
                    _levelVisitRecords[record.LevelCrc] = record;
            foreach (SavedLevelSplit split in saved.Splits ?? [])
            {
                if (split.LevelCrc == 0) continue;
                LevelSplits.Add(new SpeedrunLevelSplit(LevelSplits.Count + 1, split.LevelCrc,
                    string.IsNullOrWhiteSpace(split.LevelName) ? PcLevelNames.Resolve(split.LevelCrc) : split.LevelName,
                    Math.Max(0, split.ElapsedTicks),
                    split.FramesInSecond is long frames ? Math.Max(0, frames) : null));
            }
            OnPropertyChanged(nameof(GlobalTimerEnabled));
            UpdateLevelVisitRecords();
            OnPropertyChanged(nameof(LevelSplitsEnabled));
            OnPropertyChanged(nameof(AutoPauseTimersOnFocusLoss));
            OnPropertyChanged(nameof(GlobalElapsedTicks));
            OnPropertyChanged(nameof(GlobalElapsedText));
            OnPropertyChanged(nameof(GlobalFramesInSecond));
            OnPropertyChanged(nameof(GlobalFramesInSecondText));
            OnPropertyChanged(nameof(GlobalElapsedWithFramesText));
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
                AutoPauseOnFocusLoss = _autoPauseTimersOnFocusLoss,
                GlobalElapsedTicks = Math.Max(0, _globalElapsedTicks),
                GlobalFramesInSecond = _globalFramesInSecond,
                ActiveLevelCrc = resumeSplit?.LevelCrc,
                ActiveSplitVisitNumber = resumeSplit?.VisitNumber,
                GameProcessId = _activeLevelSplit is not null ? _timerGameProcessId : _suspendedGameProcessId,
                LevelRecords = UpdateLevelVisitRecords(),
                Splits = LevelSplits.Select(split => new SavedLevelSplit
                {
                    LevelCrc = split.LevelCrc,
                    LevelName = split.LevelName,
                    ElapsedTicks = split.ElapsedTicks,
                    FramesInSecond = split.FramesInSecond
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

    private void UpdateSpeedrunFrameMonitor()
    {
        bool shouldRun = _hasMatchingRunningGame && (_globalTimerEnabled || _levelSplitsEnabled);
        if (shouldRun == _speedrunFrameMonitor.IsEnabled) return;
        if (shouldRun) _speedrunFrameMonitor.Start();
        else _speedrunFrameMonitor.Stop();
    }

    private void RefreshSpeedrunTimers(bool accrue = true, bool persist = true)
    {
        long now = Stopwatch.GetTimestamp();
        bool inGameplay = _hasMatchingRunningGame && _runtimeTelemetryLastReadSucceeded &&
            _currentLevelCrc is not null && CurrentLevelIsFresh;
        bool gameOutOfFocus = _autoPauseTimersOnFocusLoss && _hasMatchingRunningGame &&
            _runtimeTelemetryProcessId is int focusProcessId && !WindowsDesktopRecovery.IsProcessForeground(focusProcessId);
        bool pauseForFocusLoss = gameOutOfFocus && (_timerWasInGameplay || inGameplay);
        long? presentCount = _runtimeTelemetryProcessId is int framePid &&
            _pitfallFrameCounterReader.TryRead(framePid, out long observedFrames) ? observedFrames : null;
        long frameDelta = 0;
        bool frameAvailabilityChanged = false;
        if (presentCount is long currentFrames)
        {
            if (_lastFrameCounterProcessId == _runtimeTelemetryProcessId &&
                _lastPresentedFrameCount is long previousFrames && currentFrames >= previousFrames)
                frameDelta = currentFrames - previousFrames;
            _lastFrameCounterProcessId = _runtimeTelemetryProcessId;
            _lastPresentedFrameCount = currentFrames;
            _frameCounterAvailable = true;
            if (_globalFramesInSecond is null)
            {
                _globalFramesInSecond = 0;
                OnPropertyChanged(nameof(GlobalFramesInSecond));
                OnPropertyChanged(nameof(GlobalFramesInSecondText));
                OnPropertyChanged(nameof(GlobalElapsedWithFramesText));
            }
            _activeLevelSplit?.MarkFramesAvailable();
            _suspendedLevelSplit?.MarkFramesAvailable();
        }
        else
        {
            _lastFrameCounterProcessId = null;
            _lastPresentedFrameCount = null;
            _frameCounterAvailable = false;
            if (_globalFramesInSecond is not null)
            {
                _globalFramesInSecond = null;
                OnPropertyChanged(nameof(GlobalFramesInSecond));
                OnPropertyChanged(nameof(GlobalFramesInSecondText));
                OnPropertyChanged(nameof(GlobalElapsedWithFramesText));
                frameAvailabilityChanged = true;
            }
            frameAvailabilityChanged |= _activeLevelSplit?.MarkFramesUnavailable() ?? false;
            frameAvailabilityChanged |= _suspendedLevelSplit?.MarkFramesUnavailable() ?? false;
        }
        bool changed = frameAvailabilityChanged;

        if (!inGameplay)
        {
            bool hasRecentSample = _lastRuntimeTelemetryAt is DateTimeOffset sampledAt &&
                DateTimeOffset.UtcNow - sampledAt < TimeSpan.FromSeconds(3);
            if (pauseForFocusLoss && _timerWasInGameplay)
            {
                if (accrue && _lastSpeedrunTimestamp != 0 && hasRecentSample)
                {
                    long delta = Math.Max(0, Stopwatch.GetElapsedTime(_lastSpeedrunTimestamp, now).Ticks);
                    changed |= AccrueSpeedrunTimerInterval(delta, frameDelta);
                }
                _lastSpeedrunTimestamp = 0;
                _timersPausedForFocusLoss = true;
                UpdateSpeedrunTimerStatus();
                OnPropertyChanged(nameof(GlobalTimerStateText));
                OnPropertyChanged(nameof(LevelSplitsStateText));
                if (changed) SaveSpeedrunTimerState();
                return;
            }
            if (accrue && _timerWasInGameplay && _lastSpeedrunTimestamp != 0 && hasRecentSample)
            {
                long delta = Math.Max(0, Stopwatch.GetElapsedTime(_lastSpeedrunTimestamp, now).Ticks);
                changed |= AccrueSpeedrunTimerInterval(delta, frameDelta);
            }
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
            _timersPausedForFocusLoss = false;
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
        bool crossedLevelBoundary = enteredOrChangedLevel;
        if (enteredOrChangedLevel)
        {
            SpeedrunLevelSplit? previousVisit = _activeLevelSplit ?? _suspendedLevelSplit;
            int? previousProcess = _activeLevelSplit is not null ? _timerGameProcessId : _suspendedGameProcessId;
            if (_activeLevelSplit is not null) _activeLevelSplit.IsActive = false;
            _activeLevelSplit = null;
            _timerWasInGameplay = true;
            _timerLevelCrc = levelCrc;
            _timerGameProcessId = _runtimeTelemetryProcessId;
            _lastSpeedrunTimestamp = now;
            bool resumedVisit = _levelSplitsEnabled &&
                (TryResumeSavedSplit(levelCrc) || TryResumeSuspendedSplit(levelCrc));
            if (previousVisit is not null && !ReferenceEquals(previousVisit, _activeLevelSplit) &&
                previousProcess == _runtimeTelemetryProcessId && previousVisit.ElapsedTicks > 0)
            {
                SavedLevelRecord record = GetLevelVisitRecord(previousVisit.LevelCrc, previousVisit.LevelName);
                if (record.PersonalBestTicks is null || previousVisit.ElapsedTicks < record.PersonalBestTicks)
                {
                    record.PersonalBestTicks = previousVisit.ElapsedTicks;
                    record.PersonalBestFramesInSecond = previousVisit.FramesInSecond;
                }
            }
            if (_levelSplitsEnabled && !resumedVisit)
                StartLevelSplit(levelCrc, _frameCounterAvailable);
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
                changed |= AccrueSpeedrunTimerInterval(delta, frameDelta);
            }

            if (_levelSplitsEnabled && _activeLevelSplit is null)
            {
                StartLevelSplit(levelCrc, _frameCounterAvailable);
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

        if (pauseForFocusLoss)
            _lastSpeedrunTimestamp = 0;
        _timersPausedForFocusLoss = pauseForFocusLoss;

        UpdateSpeedrunTimerStatus();
        OnPropertyChanged(nameof(GlobalTimerStateText));
        OnPropertyChanged(nameof(LevelSplitsStateText));
        if (changed && (persist || crossedLevelBoundary)) SaveSpeedrunTimerState();
    }

    private bool AccrueSpeedrunTimerInterval(long delta, long frameDelta)
    {
        if (delta <= 0) return false;
        bool changed = false;
        if (_globalTimerEnabled)
        {
            long before = _globalElapsedTicks;
            _globalElapsedTicks = before > long.MaxValue - delta ? long.MaxValue : before + delta;
            _globalFramesInSecond = AdvanceFramesInSecond(_globalFramesInSecond, before, delta, frameDelta, _frameCounterAvailable);
            changed = true;
            OnPropertyChanged(nameof(GlobalElapsedTicks));
            OnPropertyChanged(nameof(GlobalElapsedText));
            OnPropertyChanged(nameof(GlobalFramesInSecond));
            OnPropertyChanged(nameof(GlobalFramesInSecondText));
            OnPropertyChanged(nameof(GlobalElapsedWithFramesText));
        }
        if (_levelSplitsEnabled && _activeLevelSplit is not null)
        {
            long before = _activeLevelSplit.ElapsedTicks;
            long? framesInSecond = AdvanceFramesInSecond(_activeLevelSplit.FramesInSecond, before, delta, frameDelta, _frameCounterAvailable);
            _activeLevelSplit.AddElapsed(delta, framesInSecond);
            changed = true;
            OnPropertyChanged(nameof(LevelVisitSummaries));
            OnPropertyChanged(nameof(SpeedrunComparisonRows));
        }
        return changed;
    }

    private void StartLevelSplit(uint levelCrc, bool frameCounterAvailable)
    {
        _activeLevelSplit = new SpeedrunLevelSplit(LevelSplits.Count + 1, levelCrc,
            PcLevelNames.Resolve(levelCrc), 0, frameCounterAvailable ? 0 : null) { IsActive = true };
        LevelSplits.Add(_activeLevelSplit);
        GetLevelVisitRecord(levelCrc, _activeLevelSplit.LevelName);
        OnPropertyChanged(nameof(HasLevelSplits));
        OnPropertyChanged(nameof(NoLevelSplits));
    }

    private static long? AdvanceFramesInSecond(long? existingFrames, long previousTicks,
        long deltaTicks, long frameDelta, bool frameCounterAvailable)
    {
        if (!frameCounterAvailable) return existingFrames;
        if (deltaTicks <= 0) return existingFrames ?? 0;
        long nextTicks = previousTicks > long.MaxValue - deltaTicks ? long.MaxValue : previousTicks + deltaTicks;
        long beforeSecond = previousTicks / TimeSpan.TicksPerSecond;
        long afterSecond = nextTicks / TimeSpan.TicksPerSecond;
        if (beforeSecond == afterSecond)
        {
            long previous = existingFrames ?? 0;
            long safeDelta = Math.Max(0, frameDelta);
            return previous > long.MaxValue - safeDelta ? long.MaxValue : previous + safeDelta;
        }
        long remainderTicks = nextTicks % TimeSpan.TicksPerSecond;
        if (remainderTicks == 0) return 0;
        return Math.Max(0, (long)Math.Round((double)Math.Max(0, frameDelta) * remainderTicks / deltaTicks,
            MidpointRounding.AwayFromZero));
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
        _globalFramesInSecond = _frameCounterAvailable ? 0 : null;
        OnPropertyChanged(nameof(GlobalElapsedTicks));
        OnPropertyChanged(nameof(GlobalElapsedText));
        OnPropertyChanged(nameof(GlobalFramesInSecond));
        OnPropertyChanged(nameof(GlobalFramesInSecondText));
        OnPropertyChanged(nameof(GlobalElapsedWithFramesText));
        SaveSpeedrunTimerState();
    }

    private void ClearLevelSplits()
    {
        RefreshSpeedrunTimers();
        _activeLevelSplit = null;
        ClearSuspendedSplit();
        LevelSplits.Clear();
        _levelVisitRecords.Clear();
        OnPropertyChanged(nameof(HasLevelSplits));
        OnPropertyChanged(nameof(NoLevelSplits));
        OnPropertyChanged(nameof(LevelVisitSummaries));
        OnPropertyChanged(nameof(SpeedrunComparisonRows));
        if (_levelSplitsEnabled && _timerWasInGameplay && _timerLevelCrc is uint crc)
        {
            StartLevelSplit(crc, _frameCounterAvailable);
            _lastSpeedrunTimestamp = Stopwatch.GetTimestamp();
        }
        SaveSpeedrunTimerState();
    }

    private void UpdateSpeedrunTimerStatus()
    {
        string status = _speedrunTimerSaveError ??
            (!_globalTimerEnabled && !_levelSplitsEnabled
                ? "Timers are off. Existing totals and splits remain saved until you clear them."
                : _timersPausedForFocusLoss
                    ? "Timers are paused because Pitfall is out of focus. They resume on return without starting a new level visit."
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
        autoPauseOnFocusLoss = _autoPauseTimersOnFocusLoss,
        pausedForFocusLoss = _timersPausedForFocusLoss,
        globalElapsed = GlobalElapsedText,
        globalElapsedWithFrames = GlobalElapsedWithFramesText,
        globalElapsedTicks = _globalElapsedTicks,
        globalFramesInSecond = _globalFramesInSecond,
        splitsEnabled = _levelSplitsEnabled,
        currentLevel = CurrentLevelName,
        currentLevelCrc = CurrentLevelCrc,
        currentLevelFresh = CurrentLevelIsFresh,
        gameplayEvents = new
        {
            status = GameplayEventStatus,
            runId = DisplayedGameplayEventRunId,
            count = GameplayEventObservationCount,
            pendingRuns = _pendingGameplayEventRuns.Count,
            file = GameplayEventObservationCount > 0 ? GameplayEventRunPathFor(DisplayedGameplayEventRunId) : null,
            observations = DisplayedGameplayEventLedger.SnapshotObservations()
        },
        levelSummaries = LevelVisitSummaries.Select(summary => new
        {
            level = summary.LevelName,
            personalBest = summary.PersonalBestText,
            personalBestWithFrames = summary.PersonalBestWithFramesText,
            personalBestFramesInSecond = summary.PersonalBestFramesInSecond,
            latest = summary.LatestText,
            latestWithFrames = summary.LatestWithFramesText,
            latestFramesInSecond = summary.LatestFramesInSecond,
            state = summary.StateText
        }).ToArray(),
        splits = LevelSplits.Select(split => new
        {
            visit = split.VisitNumber,
            level = split.LevelName,
            levelCrc = split.CrcLabel,
            elapsed = split.ElapsedText,
            elapsedWithFrames = split.ElapsedWithFramesText,
            framesInSecond = split.FramesInSecond,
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
        public string ObjectGravity { get; init; } = "Normal";
        public int StClaireMotionPercent { get; init; } = 100;
        public bool BottomlessCanteen { get; init; }
        public bool Hyperpunch { get; init; }
        // Read old files but omit the retired field when writing preferences.
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public bool StinkBombs { get; init; }
        public bool Pitfall1 { get; init; }
        public bool Pitfall2 { get; init; }
    }
    private sealed class SavedSpeedrunTimerState
    {
        public bool GlobalEnabled { get; init; }
        public bool LevelSplitsEnabled { get; init; }
        public bool AutoPauseOnFocusLoss { get; init; }
        public long GlobalElapsedTicks { get; init; }
        public long? GlobalFramesInSecond { get; init; }
        public uint? ActiveLevelCrc { get; init; }
        public int? ActiveSplitVisitNumber { get; init; }
        public int? GameProcessId { get; init; }
        public List<SavedLevelSplit> Splits { get; init; } = [];
        public List<SavedLevelRecord> LevelRecords { get; init; } = [];
    }
    private sealed class SavedLevelRecord
    {
        public uint LevelCrc { get; init; }
        public string LevelName { get; init; } = "";
        public long? PersonalBestTicks { get; set; }
        public long? PersonalBestFramesInSecond { get; set; }
        public long LatestTicks { get; set; }
        public long? LatestFramesInSecond { get; set; }
    }
    private SavedLevelRecord GetLevelVisitRecord(uint crc, string name)
    {
        if (!_levelVisitRecords.TryGetValue(crc, out SavedLevelRecord? record))
            _levelVisitRecords[crc] = record = new SavedLevelRecord { LevelCrc = crc, LevelName = name };
        return record;
    }
    private List<SavedLevelRecord> UpdateLevelVisitRecords()
    {
        foreach (SpeedrunLevelSplit split in LevelSplits)
        {
            SavedLevelRecord record = GetLevelVisitRecord(split.LevelCrc, split.LevelName);
            record.LatestTicks = split.ElapsedTicks;
            record.LatestFramesInSecond = split.FramesInSecond;
        }
        OnPropertyChanged(nameof(LevelVisitSummaries));
        OnPropertyChanged(nameof(SpeedrunComparisonRows));
        return _levelVisitRecords.Values.ToList();
    }
    private sealed class SavedLevelSplit
    {
        public uint LevelCrc { get; init; }
        public string LevelName { get; init; } = "";
        public long ElapsedTicks { get; init; }
        public long? FramesInSecond { get; init; }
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

    private static bool GameplayEventOccurredDuringRun(int eventTickMs, int runStartTickCount)
    {
        // The native helper records GetTickCount() as a 32-bit value. Signed
        // modular subtraction remains correct across its wraparound for a run
        // shorter than 24.8 days.
        int elapsed = unchecked((int)(unchecked((uint)eventTickMs) - unchecked((uint)runStartTickCount)));
        return elapsed >= 0;
    }

    private void QueueRuntimeTelemetryRead(int? processId, string? executablePath)
    {
        bool targetChanged = processId != _runtimeTelemetryProcessId ||
            !string.Equals(executablePath, _runtimeTelemetryExecutablePath, StringComparison.OrdinalIgnoreCase);
        if (targetChanged)
        {
            PersistGameplayEventRun();
            if (_runtimeTelemetryProcessId is not null)
            {
                _lastGameplayEventLedger = _gameplayEventLedger;
                _lastGameplayEventRunId = _gameplayEventRunId;
            }
            if (_gameplayEventRunNeedsSave && _gameplayEventLedger.SnapshotObservations().Count > 0)
            {
                _pendingGameplayEventRuns.Add(new(_gameplayEventRunId,
                    _gameplayEventRunStartedAtUtc, _gameplayEventLedger));
                _gameplayEventRunNeedsSave = false;
            }
            _gameplayEventRunId = Guid.NewGuid();
            _gameplayEventRunStartedAtUtc = DateTimeOffset.UtcNow;
            _gameplayEventRunStartedTickCount = Environment.TickCount;
            _gameplayEventLedger = new GameplayEventLedger();
            _gameplayEventLevelCrc = null;
            _gameplayEventLevelVisit = 0;
            if (_pendingGameplayEventRuns.Count == 0)
                _gameplayEventRunSaveError = null;
            _idolBalanceChangeTracker.ResetBaseline();
            _healthChangeTracker.ResetBaseline();
            _healthZeroTransitionTracker.ResetBaseline();
            _runtimeTelemetryProcessId = processId;
            _runtimeTelemetryExecutablePath = executablePath;
            NotifyGameplayEventStatusChanged();
            _runtimeTelemetryGeneration++;
            _runtimeTelemetryLastReadSucceeded = false;
            _currentLevelCrc = null;
            _lastRuntimeTelemetry = null;
            _lastRuntimeTelemetryAt = null;
            _observedIdolCount = null;
            _liveIdolCountDraftDirty = false;
            _liveIdolCountLoaded = false;
            OnPropertyChanged(nameof(ObservedIdolCount));
            OnPropertyChanged(nameof(CurrentLevel));
            OnPropertyChanged(nameof(CurrentLevelName));
            OnPropertyChanged(nameof(CurrentLevelCrc));
            OnPropertyChanged(nameof(CurrentLevelIsFresh));
            OnPropertyChanged(nameof(RuntimeTelemetryProcessId));
            OnPropertyChanged(nameof(RuntimeTelemetryLastReadAt));
            OnPropertyChanged(nameof(RuntimeCurrentLevelRaw));
            OnPropertyChanged(nameof(RuntimeActiveCharacter));
            OnPropertyChanged(nameof(RuntimePositionW));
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
            UpdateLiveIdolCountFromTelemetry(result.ObservedIdolCount ?? result.Telemetry?.IdolCount);
            if (!result.Success || result.Telemetry is not { } telemetry)
            {
                _idolBalanceChangeTracker.ResetBaseline();
                _healthChangeTracker.ResetBaseline();
                _healthZeroTransitionTracker.ResetBaseline();
                _runtimeTelemetryLastReadSucceeded = false;
                OnPropertyChanged(nameof(CurrentLevelIsFresh));
                RefreshSpeedrunTimers();
                return;
            }

            string? previous = CurrentLevel;
            _runtimeTelemetryLastReadSucceeded = true;
            _lastRuntimeTelemetry = telemetry;
            _lastRuntimeTelemetryAt = DateTimeOffset.UtcNow;
            OnPropertyChanged(nameof(RuntimeTelemetryProcessId));
            OnPropertyChanged(nameof(RuntimeTelemetryLastReadAt));
            OnPropertyChanged(nameof(RuntimeCurrentLevelRaw));
            OnPropertyChanged(nameof(RuntimeActiveCharacter));
            OnPropertyChanged(nameof(RuntimePositionW));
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
            RefreshSpeedrunTimers(persist: false);
            ObserveIdolBalanceFromTelemetry(telemetry.IdolCount ?? result.ObservedIdolCount);
            ObserveHealthChangeFromTelemetry(telemetry.Health);
            RuntimeTelemetrySampled?.Invoke(telemetry, _lastRuntimeTelemetryAt.Value);
        }
        finally
        {
            _runtimeTelemetryReadPending = false;
            OnPropertyChanged(nameof(CurrentLevelIsFresh));
        }
    }

    private void UpdateLiveIdolCountFromTelemetry(byte? idolCount)
    {
        if (idolCount is not byte idols || _isSettingLiveIdolCount || _isReadingLiveIdolCount)
            return;

        if (_observedIdolCount != idols)
        {
            _observedIdolCount = idols;
            OnPropertyChanged(nameof(ObservedIdolCount));
        }
        if (!_liveIdolCountDraftDirty && _liveIdolCount != idols)
        {
            _liveIdolCount = idols;
            OnPropertyChanged(nameof(LiveIdolCount));
        }
        if (_liveIdolCountLoaded)
            return;

        _liveIdolCountLoaded = true;
        OnPropertyChanged(nameof(CanEditLiveIdolCount));
        OnPropertyChanged(nameof(CanSetLiveIdolCount));
        ((Relay)SetLiveIdolCountCommand).Raise();
        LiveIdolCountStatus = "Idol count follows gameplay automatically. Edited values stay pending until Set count.";
    }

    private void ObserveIdolBalanceFromTelemetry(byte? idolCount)
    {
        if (idolCount is not byte balance || _isSettingLiveIdolCount || _isReadingLiveIdolCount)
        {
            _idolBalanceChangeTracker.ResetBaseline();
            RetryGameplayEventRunWrites();
            return;
        }

        if (!_hasMatchingRunningGame || !_runtimeTelemetryLastReadSucceeded ||
            !CurrentLevelIsFresh || _currentLevelCrc is not uint levelCrc)
        {
            _idolBalanceChangeTracker.ResetBaseline();
            return;
        }

        int levelVisit = GetGameplayEventLevelVisit(levelCrc);
        GameplayEventObservation? observation = _idolBalanceChangeTracker.Observe(
            _gameplayEventRunId.ToString("N"), $"0x{levelCrc:X8}", levelVisit,
            balance, DateTimeOffset.UtcNow);
        if (observation is not null && _gameplayEventLedger.TryRecord(observation))
        {
            _gameplayEventRunNeedsSave = true;
            NotifyGameplayEventStatusChanged();
        }

        // Retry both a dirty current run and any prior session whose save failed. Fresh
        // telemetry arrives regularly, so recovery does not depend on another idol change.
        RetryGameplayEventRunWrites();
    }

    private int GetGameplayEventLevelVisit(uint levelCrc)
    {
        if (_gameplayEventLevelCrc != levelCrc)
        {
            _gameplayEventLevelCrc = levelCrc;
            _gameplayEventLevelVisit = checked(_gameplayEventLevelVisit + 1);
        }
        return _gameplayEventLevelVisit;
    }

    private void ObserveHealthChangeFromTelemetry(PcLiveHealthSnapshot? health)
    {
        if (health is null || _isApplyingLiveResourceAmounts || !_hasMatchingRunningGame ||
            !_runtimeTelemetryLastReadSucceeded || !CurrentLevelIsFresh || _currentLevelCrc is not uint levelCrc)
        {
            _healthChangeTracker.ResetBaseline();
            _healthZeroTransitionTracker.ResetBaseline();
            return;
        }

        int levelVisit = GetGameplayEventLevelVisit(levelCrc);
        DateTimeOffset observedAtUtc = DateTimeOffset.UtcNow;
        GameplayEventObservation?[] observations =
        [
            _healthChangeTracker.Observe(
                _gameplayEventRunId.ToString("N"), $"0x{levelCrc:X8}", levelVisit,
                health.Current, health.Maximum, observedAtUtc),
            _healthZeroTransitionTracker.Observe(
                _gameplayEventRunId.ToString("N"), $"0x{levelCrc:X8}", levelVisit,
                health.Current, health.Maximum, observedAtUtc)
        ];
        bool recorded = false;
        foreach (GameplayEventObservation? observation in observations)
        {
            if (observation is not null && _gameplayEventLedger.TryRecord(observation)) recorded = true;
        }
        if (recorded)
        {
            _gameplayEventRunNeedsSave = true;
            NotifyGameplayEventStatusChanged();
        }
        RetryGameplayEventRunWrites();
    }

    private void RetryGameplayEventRunWrites()
    {
        string? previousError = _gameplayEventRunSaveError;
        PersistGameplayEventRun();
        if (!string.Equals(previousError, _gameplayEventRunSaveError, StringComparison.Ordinal))
            NotifyGameplayEventStatusChanged();
    }

    private void NotifyGameplayEventStatusChanged()
    {
        OnPropertyChanged(nameof(GameplayEventStatus));
        OnPropertyChanged(nameof(GameplayEventObservationCount));
        OnPropertyChanged(nameof(GameplayIdolBalanceChangeSummaryText));
        OnPropertyChanged(nameof(GameplayHealthChangeSummaryText));
        OnPropertyChanged(nameof(GameplayShamanRewardSummaryText));
        OnPropertyChanged(nameof(GameplayCombatSummaryText));
        OnPropertyChanged(nameof(GameplayHealthZeroSummaryText));
        OnPropertyChanged(nameof(GameplayVisitSummaryText));
    }

    private string GameplayEventRunPathFor(Guid runId) => Path.Combine(
        Path.GetDirectoryName(_speedrunTimerPath) ?? AppContext.BaseDirectory,
        "GameplayEvents", $"run-{runId:N}.json");

    private void PersistGameplayEventRun()
    {
        string? lastSaveError = null;
        for (int index = _pendingGameplayEventRuns.Count - 1; index >= 0; index--)
        {
            PendingGameplayEventRun pending = _pendingGameplayEventRuns[index];
            if (TrySaveGameplayEventRun(pending.RunId, pending.StartedAtUtc, pending.Ledger,
                    out string? saveError))
                _pendingGameplayEventRuns.RemoveAt(index);
            else
                lastSaveError = saveError;
        }

        if (_gameplayEventRunNeedsSave && _gameplayEventLedger.SnapshotObservations().Count > 0)
        {
            if (TrySaveGameplayEventRun(_gameplayEventRunId, _gameplayEventRunStartedAtUtc,
                    _gameplayEventLedger, out string? saveError))
                _gameplayEventRunNeedsSave = false;
            else
                lastSaveError = saveError;
        }

        _gameplayEventRunSaveError = _pendingGameplayEventRuns.Count > 0 || _gameplayEventRunNeedsSave
            ? lastSaveError ?? _gameplayEventRunSaveError ?? "the run file could not be written"
            : null;
    }

    private bool TrySaveGameplayEventRun(Guid runId, DateTimeOffset startedAtUtc,
        GameplayEventLedger ledger, out string? saveError)
    {
        try
        {
            GameplayEventRunStore.Save(GameplayEventRunPathFor(runId), runId, startedAtUtc, ledger);
            saveError = null;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                      System.Security.SecurityException or ArgumentException or InvalidOperationException)
        {
            saveError = error.Message;
            return false;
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
        ObserveNativeGameplayEvents(processId);
        RefreshGameResourceUsage(processId);
        RefreshLiveDebug(processId);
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
        if (!Set(ref _hasMatchingRunningGame, found))
        {
            UpdateSpeedrunFrameMonitor();
            return;
        }
        UpdateSpeedrunFrameMonitor();
        OnPropertyChanged(nameof(IsMatchingGameRunning));
        OnPropertyChanged(nameof(CanChangeGameInstall));
        OnPropertyChanged(nameof(CanAutoDetectGamepadBindings));
        ((Relay)AutoDetectGamepadBindingsCommand).Raise();
        if (found && IsGamepadAutoDetecting) CancelGamepadAutoDetect();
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
        OnPropertyChanged(nameof(CanSetLiveItemSelector));
        RaiseLiveInventoryCommands();
        if (!IsPitfallRunning && !_isApplyingLiveCheats)
            LiveCheatStatus = found
                ? "Pitfall is running. Cheat selection changes apply automatically."
                : "No matching Pitfall process is running. Saved cheat selections will be applied at the next Gizmo launch.";
    }

    private void RefreshGameResourceUsage(int? processId)
    {
        if (processId is not int targetProcessId)
        {
            _resourceUsageProcessId = null;
            _previousProcessCpuTime = null;
            _previousResourceSampleTimestamp = 0;
            _gpuUsageMonitor.Reset();
            GameCpuUsageText = "—";
            GameGpuUsageText = "—";
            GameMemoryUsageText = "—";
            GameFrameWatchdogText = "Pitfall is not running.";
            return;
        }

        try
        {
            using Process process = Process.GetProcessById(targetProcessId);
            RefreshGameFrameWatchdog(process.Id);
            TimeSpan cpuTime = process.TotalProcessorTime;
            long workingSet = process.WorkingSet64;
            long sampleTimestamp = Stopwatch.GetTimestamp();
            string cpuText = "Sampling…";

            if (_resourceUsageProcessId == targetProcessId &&
                _previousProcessCpuTime is TimeSpan previousCpuTime &&
                _previousResourceSampleTimestamp > 0)
            {
                double elapsedSeconds = (sampleTimestamp - _previousResourceSampleTimestamp) /
                    (double)Stopwatch.Frequency;
                double cpuSeconds = (cpuTime - previousCpuTime).TotalSeconds;
                if (elapsedSeconds > 0 && cpuSeconds >= 0)
                {
                    double percent = Math.Clamp(cpuSeconds / elapsedSeconds /
                        Math.Max(1, Environment.ProcessorCount) * 100d, 0d, 100d);
                    cpuText = $"{percent:0.0}%";
                }
            }

            _resourceUsageProcessId = targetProcessId;
            _previousProcessCpuTime = cpuTime;
            _previousResourceSampleTimestamp = sampleTimestamp;
            GameCpuUsageText = cpuText;
            double? gpuPercent = _gpuUsageMonitor.ReadMax3DEnginePercent(targetProcessId);
            GameGpuUsageText = gpuPercent is double gpuValue
                ? $"{gpuValue:0}%"
                : _gpuUsageMonitor.Status;
            GameMemoryUsageText = $"{workingSet / (1024d * 1024d):0} MB";
        }
        catch (ArgumentException)
        {
            ResetGameResourceUsage();
        }
        catch (InvalidOperationException)
        {
            ResetGameResourceUsage();
        }
        catch (Win32Exception)
        {
            ResetGameResourceUsage();
        }
    }

    private void ResetGameResourceUsage()
    {
        _resourceUsageProcessId = null;
        _previousProcessCpuTime = null;
        _previousResourceSampleTimestamp = 0;
        _gpuUsageMonitor.Reset();
        GameCpuUsageText = "Unavailable";
        GameGpuUsageText = "Unavailable";
        GameMemoryUsageText = "Unavailable";
        GameFrameWatchdogText = "Pitfall resource data is unavailable.";
    }

    private void RefreshGameFrameWatchdog(int processId)
    {
        GameInstallLocation? location = LocateGameInstall();
        if (location?.IsPlausible != true)
        {
            GameFrameWatchdogText = "No detected Pitfall install.";
            return;
        }

        string logPath = DisplayShim.LogPath(location.GameDirectory);
        if (!File.Exists(logPath))
        {
            GameFrameWatchdogText = "No helper log for this run. Enable helper logging and the FPS counter, speedrun frame counter, or an FPS cap to collect frame diagnostics.";
            return;
        }

        try
        {
            using var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length == 0)
            {
                GameFrameWatchdogText = "Waiting for the current Pitfall helper log.";
                return;
            }

            byte[] headerBytes = new byte[(int)Math.Min(stream.Length, 512)];
            int headerRead = 0;
            while (headerRead < headerBytes.Length)
            {
                int read = stream.Read(headerBytes, headerRead, headerBytes.Length - headerRead);
                if (read == 0) break;
                headerRead += read;
            }
            string header = System.Text.Encoding.UTF8.GetString(headerBytes, 0, headerRead);
            int pidMarker = header.IndexOf("pid=", StringComparison.OrdinalIgnoreCase);
            int pidStart = pidMarker >= 0 ? pidMarker + 4 : -1;
            int pidEnd = pidStart;
            while (pidEnd >= 0 && pidEnd < header.Length && char.IsDigit(header[pidEnd])) pidEnd++;
            if (pidStart < 0 || pidEnd == pidStart ||
                !int.TryParse(header.AsSpan(pidStart, pidEnd - pidStart), out int loggedProcessId) ||
                loggedProcessId != processId)
            {
                GameFrameWatchdogText = "The helper log does not belong to the current Pitfall process yet.";
                return;
            }

            ObserveShamanRewardLog(processId, logPath, stream);
            const int maximumTailBytes = 64 * 1024;
            long tailStart = Math.Max(0, stream.Length - maximumTailBytes);
            stream.Position = tailStart;
            byte[] tailBytes = new byte[(int)(stream.Length - tailStart)];
            int tailRead = 0;
            while (tailRead < tailBytes.Length)
            {
                int read = stream.Read(tailBytes, tailRead, tailBytes.Length - tailRead);
                if (read == 0) break;
                tailRead += read;
            }
            string tail = System.Text.Encoding.UTF8.GetString(tailBytes, 0, tailRead);
            if (tailStart > 0)
            {
                int firstNewline = tail.IndexOf('\n');
                tail = firstNewline >= 0 ? tail[(firstNewline + 1)..] : string.Empty;
            }
            string? latestReport = tail.Split(new[] { '\r', '\n' },
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .LastOrDefault(line => line.StartsWith("frame watchdog:", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("frame diagnostics: low throughput:", StringComparison.OrdinalIgnoreCase));
            GameFrameWatchdogText = latestReport ??
                "No stall or low-throughput report in this run yet. Enable logging and the FPS counter, speedrun frame counter, or a frame cap.";
        }
        catch (IOException)
        {
            GameFrameWatchdogText = "The helper log is temporarily unavailable.";
        }
        catch (UnauthorizedAccessException)
        {
            GameFrameWatchdogText = "Windows did not allow Gizmo to read the helper log.";
        }
        catch (ArgumentException)
        {
            GameFrameWatchdogText = "The helper log path is invalid.";
        }
    }

    private void ObserveNativeGameplayEvents(int? processId)
    {
        bool statusChanged = _nativeGameplayEventProcessId != processId;
        if (_nativeGameplayEventProcessId != processId)
        {
            if (_nativeGameplayEventProcessId is not null)
            {
                _lastNativeGameplayEventsOverwritten = _nativeGameplayEventsOverwritten;
                _lastNativeEnemyDeathChannelReady = _nativeEnemyDeathChannelReady;
                _lastNativeProjectileLaunchChannelReady = _nativeProjectileLaunchChannelReady;
            }
            _nativeGameplayEventProcessId = processId;
            _nativeEnemyDeathSequence = 0;
            _nativeProjectileLaunchSequence = 0;
            _nativeGameplayEventsOverwritten = 0;
            _nativeEnemyDeathChannelReady = false;
            _nativeProjectileLaunchChannelReady = false;
        }
        if (processId is not int targetProcessId)
        {
            if (statusChanged) NotifyGameplayEventStatusChanged();
            return;
        }

        bool recorded = false;
        if (PcLaunchCheatService.TryReadNativeEnemyDeaths(targetProcessId, _nativeEnemyDeathSequence,
                out _, out long consumedDeaths, out long overwrittenDeaths,
                out IReadOnlyList<PcNativeEnemyDeath> deaths))
        {
            if (!_nativeEnemyDeathChannelReady) statusChanged = true;
            _nativeEnemyDeathChannelReady = true;
            _nativeEnemyDeathSequence = Math.Max(_nativeEnemyDeathSequence, consumedDeaths);
            _nativeGameplayEventsOverwritten += overwrittenDeaths;
            foreach (PcNativeEnemyDeath death in deaths)
            {
                bool mappedEnemy = !death.EnemyType.StartsWith("Unmapped EIBeast ", StringComparison.Ordinal);
                string? levelArchiveId = death.LevelCrc == 0 ? null : $"0x{death.LevelCrc:X8}";
                int? levelVisit = death.LevelCrc != 0 && CurrentLevelIsFresh &&
                    _currentLevelCrc == death.LevelCrc
                    ? GetGameplayEventLevelVisit(death.LevelCrc)
                    : null;
                DateTimeOffset observedAt = DateTimeOffset.UtcNow;
                string deathKind = mappedEnemy ? "mapped combat beast" : "unmapped beast class";
                string deathDetails = $"native SetDead; {deathKind}; vtableRva=0x{death.VtableRva:X8}; tickMs={unchecked((uint)death.TickMs)}";
                var deathObservation = new GameplayEventObservation(
                    $"enemy-death:{targetProcessId}:{death.Sequence}",
                    mappedEnemy ? GameplayEventKind.EnemyDefeated : GameplayEventKind.UnmappedBeastDeathObserved,
                    levelArchiveId,
                    levelVisit,
                    observedAt,
                    null,
                    death.EnemyType,
                    1,
                    deathDetails);
                if (_gameplayEventLedger.TryRecord(deathObservation)) recorded = true;

                if (death.LastHitAgeMs == -2)
                {
                    var killAllObservation = new GameplayEventObservation(
                        $"enemy-kill-all:{targetProcessId}:{death.Sequence}",
                        GameplayEventKind.KillAllEnemyDefeated,
                        levelArchiveId,
                        levelVisit,
                        observedAt,
                        null,
                        death.EnemyType,
                        1,
                        "Terminal enemy death was caused by Gizmo Kill All; not a player-attributed kill.");
                    if (_gameplayEventLedger.TryRecord(killAllObservation)) recorded = true;
                }

                // This channel is raised by EIBeast_SetDead. An unresolved
                // subtype remains separately labeled. The death record proves
                // the enemy died; the observer's combat-health fields are not
                // reliable for every class, so use its recent retained latest
                // attacker and keep the evidence inside this attached run.
                bool playerSource = death.LastHitSourceEqualsPlayer ||
                    death.LastHitSourceIsPlayerType == 1 ||
                    death.LastHitProjectileFiredByPlayer == 1;
                // Match the native observer retention window for delayed SetDead transitions.
                if (!playerSource || death.LastHitAgeMs is < 0 or > 60_000 ||
                    !GameplayEventOccurredDuringRun(death.LastHitTickMs, _gameplayEventRunStartedTickCount))
                    continue;

                var playerKillObservation = new GameplayEventObservation(
                    $"enemy-player-kill:{targetProcessId}:{death.Sequence}",
                    GameplayEventKind.EnemyKilledByPlayer,
                    levelArchiveId,
                    levelVisit,
                    observedAt,
                    null,
                    death.EnemyType,
                    1,
                    $"latest-hit attribution; causedSetDead={death.LastHitCausedDeath}; crossedHealthZero={death.LastHitCrossedHealthZero}; hitAgeMs={death.LastHitAgeMs}; sourcePointerMatch={death.LastHitSourceEqualsPlayer}; playerType={death.LastHitSourceIsPlayerType}; playerProjectile={death.LastHitProjectileFiredByPlayer}; sourceVtableRva=0x{death.LastHitSourceVtableRva:X8}; flags=0x{death.LastHitFlags:X8}");
                if (_gameplayEventLedger.TryRecord(playerKillObservation)) recorded = true;
            }
        }

        if (PcLaunchCheatService.TryReadNativeProjectileLaunches(targetProcessId,
                _nativeProjectileLaunchSequence, out _, out long consumedProjectiles,
                out long overwrittenProjectiles, out IReadOnlyList<PcNativeProjectileLaunch> projectiles))
        {
            if (!_nativeProjectileLaunchChannelReady) statusChanged = true;
            _nativeProjectileLaunchChannelReady = true;
            _nativeProjectileLaunchSequence = Math.Max(_nativeProjectileLaunchSequence, consumedProjectiles);
            _nativeGameplayEventsOverwritten += overwrittenProjectiles;
            foreach (PcNativeProjectileLaunch projectile in projectiles)
            {
                string? levelArchiveId = projectile.LevelCrc == 0 ? null : $"0x{projectile.LevelCrc:X8}";
                int? levelVisit = projectile.LevelCrc != 0 && CurrentLevelIsFresh &&
                    _currentLevelCrc == projectile.LevelCrc
                    ? GetGameplayEventLevelVisit(projectile.LevelCrc)
                    : null;
                string candidate = projectile.ProjectileTypeIdCandidate == 0
                    ? "none"
                    : $"0x{projectile.ProjectileTypeIdCandidate:X8}";
                string factoryType = projectile.FactoryTypeId == 0
                    ? "none"
                    : $"0x{projectile.FactoryTypeId:X8}";
                var observation = new GameplayEventObservation(
                    $"projectile-launch:{targetProcessId}:{projectile.Sequence}",
                    GameplayEventKind.ProjectileLaunched,
                    levelArchiveId,
                    levelVisit,
                    DateTimeOffset.UtcNow,
                    null,
                    "unclassified",
                    1,
                    $"player-owned throw; vtableRva=0x{projectile.ProjectileVtableRva:X8}; factoryTypeId={factoryType}; candidateProjectileTypeInfoId={candidate}; gameTickMs={unchecked((uint)projectile.TickMs)}");
                if (_gameplayEventLedger.TryRecord(observation)) recorded = true;
            }
        }

        if (recorded) _gameplayEventRunNeedsSave = true;
        if (!recorded && !statusChanged) return;
        NotifyGameplayEventStatusChanged();
        if (recorded) RetryGameplayEventRunWrites();
    }

    private void ObserveShamanRewardLog(int processId, string logPath, FileStream stream)
    {
        if (_shamanRewardLogProcessId != processId ||
            !string.Equals(_shamanRewardLogPath, logPath, StringComparison.OrdinalIgnoreCase) ||
            stream.Length < _shamanRewardLogOffset)
        {
            _shamanRewardLogProcessId = processId;
            _shamanRewardLogPath = logPath;
            _shamanRewardLogOffset = 0;
            _shamanRewardLineStartOffset = 0;
            _shamanRewardLineBytes.Clear();
            _shamanRewardLineOverflow = false;
            _shamanRewardLogGeneration = checked(_shamanRewardLogGeneration + 1);
        }

        const int maximumReadBytes = 256 * 1024;
        long available = Math.Max(0, stream.Length - _shamanRewardLogOffset);
        int requested = (int)Math.Min(available, maximumReadBytes);
        if (requested == 0) return;

        byte[] bytes = new byte[requested];
        stream.Position = _shamanRewardLogOffset;
        int readTotal = 0;
        while (readTotal < bytes.Length)
        {
            int read = stream.Read(bytes, readTotal, bytes.Length - readTotal);
            if (read == 0) break;
            readTotal += read;
        }

        long blockStart = _shamanRewardLogOffset;
        bool recorded = false;
        for (int index = 0; index < readTotal; index++)
        {
            byte value = bytes[index];
            if (value == (byte)'\n')
            {
                if (!_shamanRewardLineOverflow && _shamanRewardLineBytes.Count > 0)
                {
                    string line = System.Text.Encoding.UTF8.GetString(_shamanRewardLineBytes.ToArray())
                        .TrimEnd('\r');
                    recorded |= TryRecordShamanRewardLine(processId, _shamanRewardLineStartOffset, line);
                }
                _shamanRewardLineBytes.Clear();
                _shamanRewardLineOverflow = false;
                _shamanRewardLineStartOffset = blockStart + index + 1;
                continue;
            }

            if (_shamanRewardLineOverflow) continue;
            if (_shamanRewardLineBytes.Count < 16 * 1024)
                _shamanRewardLineBytes.Add(value);
            else
            {
                _shamanRewardLineBytes.Clear();
                _shamanRewardLineOverflow = true;
            }
        }

        _shamanRewardLogOffset = blockStart + readTotal;
        if (!recorded) return;

        _gameplayEventRunNeedsSave = true;
        NotifyGameplayEventStatusChanged();
        RetryGameplayEventRunWrites();
    }

    private bool TryRecordShamanRewardLine(int processId, long lineOffset, string line)
    {
        if (!line.StartsWith("Shaman message end:", StringComparison.OrdinalIgnoreCase)) return false;

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string token in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int separator = token.IndexOf('=');
            if (separator <= 0 || separator == token.Length - 1) continue;
            values[token[..separator]] = token[(separator + 1)..];
        }

        if (!values.TryGetValue("action", out string? action) ||
            !values.TryGetValue("id", out string? messageId) ||
            !values.TryGetValue("tick", out string? tick) ||
            !values.TryGetValue("immediateRewardChange", out string? rewardChanged) || rewardChanged != "1" ||
            !values.TryGetValue("idolDebit", out string? idolDebit) || idolDebit != "1" ||
            !uint.TryParse(tick, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            return false;

        string? expectedMessageId = action.ToLowerInvariant() switch
        {
            "health" => "0x89",
            "canteen" => "0x8a",
            "smash-strike" => "0x8b",
            "super-sling" => "0x8c",
            "breakdance" => "0x8d",
            _ => null
        };
        if (expectedMessageId is null || !string.Equals(messageId, expectedMessageId,
                StringComparison.OrdinalIgnoreCase))
            return false;

        var observation = new GameplayEventObservation(
            $"shaman:{processId}:{_shamanRewardLogGeneration}:{lineOffset}",
            GameplayEventKind.ShamanRewardObserved,
            null,
            null,
            DateTimeOffset.UtcNow,
            null,
            action.ToLowerInvariant(),
            1,
            $"native message {messageId}; tick={tick}; reward delta and idol debit observed");
        return _gameplayEventLedger.TryRecord(observation);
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
        _gamepadAutoDetectCancellation?.Cancel();
        RefreshSpeedrunTimers();
        SaveSpeedrunTimerState();
        CharacterPreview.Dispose();
        _pitfallFrameCounterReader.Dispose();
        _liveGameMonitor.Stop();
        _positionMonitor.Stop();
        _speedrunFrameMonitor.Stop();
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
    public System.Windows.Input.ICommand RefreshGamepadDevicesCommand { get; }
    public System.Windows.Input.ICommand AutoDetectGamepadBindingsCommand { get; }
    public System.Windows.Input.ICommand TestGamepadLayoutCommand { get; }
    public System.Windows.Input.ICommand CancelGamepadAutoDetectCommand { get; }
    public System.Windows.Input.ICommand SaveGamepadNamesCommand { get; }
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

    public static bool IsProcessForeground(int processId)
    {
        if (!OperatingSystem.IsWindows()) return true;
        IntPtr foregroundWindow = GetForegroundWindow();
        if (foregroundWindow == IntPtr.Zero) return false;
        _ = GetWindowThreadProcessId(foregroundWindow, out uint foregroundProcessId);
        return foregroundProcessId == (uint)processId;
    }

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

