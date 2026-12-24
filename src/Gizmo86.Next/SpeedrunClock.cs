using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using Gizmo86.Desktop.ViewModels;

sealed class SpeedrunClock : IDisposable
{
    private readonly string _speedrunTimerPath = GizmoUserDataPaths.NextFile("speedrun-timers.json");
    private bool _hasMatchingRunningGame;
    private bool _runtimeTelemetryLastReadSucceeded;
    private bool? _gameIsLoading;
    private int? _fastLoadingFlagProcessId;
    private DateTimeOffset? _fastLoadingFlagSampledAt;
    private int? _fastZoneProcessId;
    private DateTimeOffset? _fastZoneSampledAt;
    private uint? _currentLevelCrc;
    private int? _runtimeTelemetryProcessId;
    private DateTimeOffset? _lastRuntimeTelemetryAt;
    private long lastCheckpoint;
    private bool precisionMode;
    private long precisionTimestamp;
    private uint precisionWorld;
    private bool precisionLoading;
    private long precisionBoundaryTimestamp;
    private long frameTickRemainder;
    private bool _includeLoadingTime, _loadingIntervalActive;
    public int NominalFrameRate { get; set; } = 60;

    public bool PrecisionMode
    {
        get => precisionMode;
        set
        {
            if (precisionMode == value) return;
            RefreshSpeedrunTimers();
            InvalidateCurrentVisitTimingBasis();
            precisionMode = value;
            ResetPrecisionObservation();
            frameTickRemainder = 0;
            _lastPresentedFrameCount = null;
            SaveSpeedrunTimerState();
        }
    }

    public void ResetPrecisionObservation()
    {
        precisionTimestamp = 0;
        precisionBoundaryTimestamp = 0;
        _lastSpeedrunTimestamp = 0;
    }

    public void ObservePrecisionSample(PrecisionSpeedrunSampler.Sample sample)
    {
        if (!precisionMode || sample.Timestamp <= precisionTimestamp) return;
        bool changed = precisionTimestamp == 0 || sample.Loading != precisionLoading ||
            sample.World != precisionWorld || sample.Interrupted;
        if (sample.Interrupted) _lastSpeedrunTimestamp = 0;
        precisionTimestamp = sample.Timestamp;
        precisionLoading = sample.Loading;
        precisionWorld = sample.World;
        if (changed)
        {
            precisionBoundaryTimestamp = sample.Timestamp;
            RefreshSpeedrunTimers();
            precisionBoundaryTimestamp = 0;
        }
    }

    private bool PrecisionObservationMissing => precisionMode && (precisionTimestamp == 0 ||
        Stopwatch.GetElapsedTime(precisionTimestamp) >= TimeSpan.FromMilliseconds(100));
    private bool HasFreshRuntimeObservation => _hasMatchingRunningGame &&
        _runtimeTelemetryLastReadSucceeded && CurrentLevelIsFresh;
    private bool HasFreshTimingObservation => precisionMode
        ? !PrecisionObservationMissing || HasFreshRuntimeObservation
        : HasFreshRuntimeObservation;

    public string TimingSourceText => precisionMode
        ? !PrecisionObservationMissing
            ? IncludeLoadingTime
                ? "Elapsed time · QPC; includes level loads"
                : "Elapsed time · game memory sampled with a 1 ms target"
            : HasFreshRuntimeObservation
                ? IncludeLoadingTime
                    ? "Elapsed time · telemetry fallback; includes level loads"
                    : "Elapsed time · live gameplay telemetry fallback"
                : "Elapsed time · waiting for game state"
        : _frameCounterAvailable
            ? IncludeLoadingTime
                ? $"Frame time · 1/{NominalFrameRate} per gameplay frame; QPC during loads"
                : $"Frame time · 1/{NominalFrameRate} second per presented frame"
            : IncludeLoadingTime
                ? "Frame time · waiting for frame counter; QPC during loads"
                : $"Frame time · waiting for the game helper’s frame counter (1/{NominalFrameRate} second per frame)";
    private bool CurrentLevelIsFresh => _lastRuntimeTelemetryAt is DateTimeOffset sampled &&
        DateTimeOffset.UtcNow - sampled < TimeSpan.FromSeconds(3);

    public SpeedrunClock() => LoadSpeedrunTimerState();

    public void UpdateSession(int? pid, uint? level, bool? isLoading = null)
    {
        bool processChanged = _runtimeTelemetryProcessId != pid;
        _hasMatchingRunningGame = pid is not null;
        _runtimeTelemetryProcessId = pid;
        if (processChanged)
        {
            ResetPrecisionObservation();
            _loadingIntervalActive = false;
            _fastLoadingFlagProcessId = null;
            _fastLoadingFlagSampledAt = null;
            _fastZoneProcessId = null;
            _fastZoneSampledAt = null;
        }
        bool hasFreshFastLoadingSample = pid is int currentPid &&
            _fastLoadingFlagProcessId == currentPid &&
            _fastLoadingFlagSampledAt is DateTimeOffset sampledAt &&
            DateTimeOffset.UtcNow - sampledAt < TimeSpan.FromSeconds(1);
        if (!hasFreshFastLoadingSample) _gameIsLoading = isLoading;
        bool hasFreshFastZone = level is > 0 && pid is int levelPid &&
            _fastZoneProcessId == levelPid && _fastZoneSampledAt is DateTimeOffset zoneSampledAt &&
            DateTimeOffset.UtcNow - zoneSampledAt < TimeSpan.FromSeconds(1);
        if (!hasFreshFastZone) _currentLevelCrc = level;
        _runtimeTelemetryLastReadSucceeded = level is > 0;
        if (_runtimeTelemetryLastReadSucceeded) _lastRuntimeTelemetryAt = DateTimeOffset.UtcNow;
        Advance();
    }

    public bool HasEnabledTimers => GlobalTimerEnabled || LevelSplitsEnabled;

    public void UpdateAutosplitterState(int processId, bool? isLoading, uint? zoneCrc)
    {
        if (_runtimeTelemetryProcessId != processId) return;
        bool changed = false;
        if (isLoading is bool value)
        {
            _fastLoadingFlagProcessId = processId;
            _fastLoadingFlagSampledAt = DateTimeOffset.UtcNow;
            changed |= _gameIsLoading != value;
            _gameIsLoading = value;
        }
        if (zoneCrc is uint currentZone && PcLevelNames.IsKnown(currentZone) &&
            _runtimeTelemetryLastReadSucceeded && CurrentLevelIsFresh)
        {
            _fastZoneProcessId = processId;
            _fastZoneSampledAt = DateTimeOffset.UtcNow;
            if (_currentLevelCrc != currentZone)
            {
                _currentLevelCrc = currentZone;
                changed = true;
            }
        }
        if (changed) Advance();
    }

    public void Advance()
    {
        if (!GlobalTimerEnabled && !LevelSplitsEnabled) return;
        bool checkpoint = lastCheckpoint == 0 || Stopwatch.GetElapsedTime(lastCheckpoint) >= TimeSpan.FromSeconds(2);
        if (checkpoint) lastCheckpoint = Stopwatch.GetTimestamp();
        RefreshSpeedrunTimers(persist: checkpoint);
    }

    public void Dispose()
    {
        if (GlobalTimerEnabled || LevelSplitsEnabled) SaveSpeedrunTimerState();
        _pitfallFrameCounterReader.Dispose();
    }

    private static bool Set<T>(ref T field, T value)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        return true;
    }

    private bool _globalTimerEnabled = true, _levelSplitsEnabled = true, _timerWasInGameplay;
    private bool _autoPauseTimersOnFocusLoss, _timersPausedForFocusLoss, _timersPausedForLoading;
    private bool _pauseInBook, _timersPausedForBook;
    private bool _roundNativeTimeToMilliseconds;
    public bool RoundNativeTimeToMilliseconds
    {
        get => _roundNativeTimeToMilliseconds;
        set
        {
            if (!Set(ref _roundNativeTimeToMilliseconds, value)) return;
            SaveSpeedrunTimerState();
        }
    }
    public long BookEdge { get; private set; }
    public bool PauseInBook
    {
        get => _pauseInBook;
        set
        {
            if (_pauseInBook == value) return;
            RefreshSpeedrunTimers();
            InvalidateCurrentVisitTimingBasis();
            _pauseInBook = value;
            RefreshSpeedrunTimers(accrue: false);
            SaveSpeedrunTimerState();
        }
    }
    public bool IncludeLoadingTime
    {
        get => _includeLoadingTime;
        set
        {
            if (_includeLoadingTime == value) return;
            RefreshSpeedrunTimers();
            InvalidateCurrentVisitTimingBasis();
            _includeLoadingTime = value;
            _loadingIntervalActive = value && _gameIsLoading == true && _timerWasInGameplay;
            if (_gameIsLoading == true && _timerWasInGameplay)
            {
                // Apply changes from this instant when the option is changed mid-load.
                _lastSpeedrunTimestamp = value ? Stopwatch.GetTimestamp() : 0;
                _timersPausedForLoading = !value;
            }
            RefreshSpeedrunTimers(accrue: false);
            SaveSpeedrunTimerState();
        }
    }
    private long _globalElapsedTicks, _lastSpeedrunTimestamp;
    private long? _globalFramesInSecond, _globalTotalFrames, _lastPresentedFrameCount;
    private int? _lastFrameCounterProcessId;
    private bool _frameCounterAvailable;
    private readonly PitfallFrameCounterReader _pitfallFrameCounterReader = new();
    private uint? _timerLevelCrc;
    private int? _timerGameProcessId;
    private uint? _pendingResumeLevelCrc;
    private int? _pendingResumeSplitVisit, _pendingResumeGameProcessId;
    private SpeedrunLevelSplit? _activeLevelSplit;
    private readonly Dictionary<uint, SavedLevelRecord> _levelVisitRecords = [];
    private SpeedrunLevelSplit? _suspendedLevelSplit;
    private uint? _suspendedLevelCrc;
    private int? _suspendedGameProcessId;
    private long _suspendedAtTimestamp;
    private string _speedrunTimerStatus = "Timers are off. Enable either timer to begin recording loaded gameplay.";
    private string? _speedrunTimerSaveError;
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

        }
    }
    public bool AutoPauseTimersOnFocusLoss
    {
        get => _autoPauseTimersOnFocusLoss;
        set
        {
            if (_autoPauseTimersOnFocusLoss == value) return;
            RefreshSpeedrunTimers();
            InvalidateCurrentVisitTimingBasis();
            if (!Set(ref _autoPauseTimersOnFocusLoss, value)) return;
            RefreshSpeedrunTimers(accrue: false);
            SaveSpeedrunTimerState();
        }
    }
    public long GlobalElapsedTicks => _globalElapsedTicks;
    public string GlobalElapsedText => SpeedrunLevelSplit.Format(_globalElapsedTicks);
    public string GlobalElapsedWithFramesText => $"{GlobalElapsedText} {GlobalFramesInSecondText}";
    public long? GlobalFramesInSecond => _globalFramesInSecond;
    public long? GlobalTotalFrames => _globalTotalFrames;
    public string GlobalFramesInSecondText => SpeedrunLevelSplit.FormatFrames(_globalFramesInSecond);
    public string GlobalTimerStateText => !_globalTimerEnabled ? "Off · enable the global timer to record time"
        : _timersPausedForLoading ? "Paused · Pitfall is loading"
        : _timersPausedForFocusLoss ? "Paused · Pitfall is out of focus"
        : _timersPausedForBook ? "Paused · book menu is open"
        : _loadingIntervalActive && IncludeLoadingTime ? "Running · loads included"
        : _timerWasInGameplay ? "Running"
        : HasFreshTimingObservation ? "Waiting for gameplay" : "Waiting for game state";
    public string LevelSplitsStateText => !_levelSplitsEnabled ? "Off"
        : _timersPausedForLoading ? "Paused · Pitfall is loading"
        : _timersPausedForFocusLoss ? "Paused · Pitfall is out of focus"
        : _timersPausedForBook ? "Paused · book menu is open"
        : _loadingIntervalActive && IncludeLoadingTime ? "Current visit · includes load"
        : _activeLevelSplit is not null ? "Current visit running"
        : HasFreshTimingObservation ? "Waiting for gameplay" : "Waiting for game state";
    public string SpeedrunTimerStatus { get => _speedrunTimerStatus; private set => Set(ref _speedrunTimerStatus, value); }
    public ObservableCollection<SpeedrunLevelSplit> LevelSplits { get; } = [];
    public string VisitTimingBasis =>
        $"{(PrecisionMode ? "qpc" : $"frames-{NominalFrameRate}")};loads:{(IncludeLoadingTime ? "included-qpc" : "excluded")};book:{PauseInBook};focus:{AutoPauseTimersOnFocusLoss}";
    public IReadOnlyList<SpeedrunLevelSummary> LevelVisitSummaries => _levelVisitRecords.Values
        .OrderBy(record => record.LevelName, StringComparer.OrdinalIgnoreCase)
        .Select(record => new SpeedrunLevelSummary(record.LevelCrc, record.LevelName,
            record.PersonalBestTicks,
            _activeLevelSplit?.LevelCrc == record.LevelCrc ? _activeLevelSplit.ElapsedTicks : record.LatestTicks,
            _activeLevelSplit?.LevelCrc == record.LevelCrc ? "Current" : "Latest",
            record.PersonalBestFramesInSecond,
            _activeLevelSplit?.LevelCrc == record.LevelCrc ? _activeLevelSplit.FramesInSecond : record.LatestFramesInSecond,
            record.PersonalBestTotalFrames,
            _activeLevelSplit?.LevelCrc == record.LevelCrc ? _activeLevelSplit.TotalFrames : record.LatestTotalFrames)).ToArray();
    public bool HasLevelSplits => LevelSplits.Count > 0;
    public bool NoLevelSplits => LevelSplits.Count == 0;
    public string CreateSpeedrunCsv()
    {
        RefreshSpeedrunTimers();
        UpdateLevelVisitRecords();
        return SpeedrunCsvExporter.Build(_globalElapsedTicks, LevelSplits, LevelVisitSummaries,
            _globalFramesInSecond, _globalTotalFrames);
    }


    private void LoadSpeedrunTimerState()
    {
        try
        {
            if (!File.Exists(_speedrunTimerPath)) return;
            SavedSpeedrunTimerState saved = JsonSerializer.Deserialize<SavedSpeedrunTimerState>(
                File.ReadAllText(_speedrunTimerPath)) ?? new();
            precisionMode = saved.PrecisionMode;
            _globalTimerEnabled = saved.GlobalEnabled;
            _levelSplitsEnabled = saved.LevelSplitsEnabled;
            _autoPauseTimersOnFocusLoss = saved.AutoPauseOnFocusLoss;
            _pauseInBook = saved.PauseInBook;
            _includeLoadingTime = saved.IncludeLoadingTime;
            _roundNativeTimeToMilliseconds = saved.RoundNativeTimeToMilliseconds;
            _globalElapsedTicks = Math.Max(0, saved.GlobalElapsedTicks);
            _globalFramesInSecond = saved.GlobalFramesInSecond is long globalFrames ? Math.Max(0, globalFrames) : null;
            _globalTotalFrames = saved.GlobalTotalFrames is long totalFrames ? Math.Max(0, totalFrames) : null;
            _pendingResumeLevelCrc = saved.ActiveLevelCrc;
            _pendingResumeSplitVisit = saved.ActiveSplitVisitNumber;
            _pendingResumeGameProcessId = saved.GameProcessId;
            foreach (SavedLevelRecord record in saved.LevelRecords ?? [])
                if (record.LevelCrc != 0 && record.LatestTicks >= 0 &&
                    (record.PersonalBestTicks is null || record.PersonalBestTicks > 0) &&
                    (record.LatestFramesInSecond is null or >= 0) &&
                    (record.PersonalBestFramesInSecond is null or >= 0) &&
                    (record.LatestTotalFrames is null or >= 0) &&
                    (record.PersonalBestTotalFrames is null or >= 0))
                    _levelVisitRecords[record.LevelCrc] = record;
            foreach (SavedLevelSplit split in saved.Splits ?? [])
            {
                if (split.LevelCrc == 0) continue;
                LevelSplits.Add(new SpeedrunLevelSplit(LevelSplits.Count + 1, split.LevelCrc,
                    string.IsNullOrWhiteSpace(split.LevelName) ? PcLevelNames.Resolve(split.LevelCrc) : split.LevelName,
                    Math.Max(0, split.ElapsedTicks),
                    split.FramesInSecond is long frames ? Math.Max(0, frames) : null,
                    split.TotalFrames is long splitTotalFrames ? Math.Max(0, splitTotalFrames) : null)
                {
                    TimingBasis = split.TimingBasis,
                    PriorBestTicks = split.PriorBestTicks is > 0 ? split.PriorBestTicks : null,
                    CompletedVisit = split.CompletedVisit
                });
            }

            UpdateLevelVisitRecords();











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
                PrecisionMode = precisionMode,
                GlobalEnabled = _globalTimerEnabled,
                LevelSplitsEnabled = _levelSplitsEnabled,
                AutoPauseOnFocusLoss = _autoPauseTimersOnFocusLoss,
                PauseInBook = _pauseInBook,
                IncludeLoadingTime = _includeLoadingTime,
                RoundNativeTimeToMilliseconds = _roundNativeTimeToMilliseconds,
                GlobalElapsedTicks = Math.Max(0, _globalElapsedTicks),
                GlobalFramesInSecond = _globalFramesInSecond,
                GlobalTotalFrames = _globalTotalFrames,
                ActiveLevelCrc = resumeSplit?.LevelCrc,
                ActiveSplitVisitNumber = resumeSplit?.VisitNumber,
                GameProcessId = _activeLevelSplit is not null ? _timerGameProcessId : _suspendedGameProcessId,
                LevelRecords = UpdateLevelVisitRecords(),
                Splits = LevelSplits.Select(split => new SavedLevelSplit
                {
                    LevelCrc = split.LevelCrc,
                    LevelName = split.LevelName,
                    ElapsedTicks = split.ElapsedTicks,
                    FramesInSecond = split.FramesInSecond,
                    TotalFrames = split.TotalFrames,
                    TimingBasis = split.TimingBasis,
                    PriorBestTicks = split.PriorBestTicks,
                    CompletedVisit = split.CompletedVisit
                }).ToList()
            };
            Directory.CreateDirectory(Path.GetDirectoryName(_speedrunTimerPath)!);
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

    private void RefreshSpeedrunTimers(bool accrue = true, bool persist = true)
    {
        bool usePrecisionSample = precisionMode && !PrecisionObservationMissing;
        long now = usePrecisionSample && precisionBoundaryTimestamp != 0
            ? precisionBoundaryTimestamp : Stopwatch.GetTimestamp();
        bool loading = usePrecisionSample ? precisionLoading : _gameIsLoading == true;
        uint? observedWorld = usePrecisionSample ? precisionWorld : _currentLevelCrc;
        bool inGameplay = _hasMatchingRunningGame && !loading &&
            (usePrecisionSample ? observedWorld is > 0 : _runtimeTelemetryLastReadSucceeded &&
                observedWorld is not null && CurrentLevelIsFresh);
        bool gameOutOfFocus = _autoPauseTimersOnFocusLoss && _hasMatchingRunningGame &&
            _runtimeTelemetryProcessId is int focusProcessId && !HintOverlay.IsForeground(focusProcessId);
        bool pauseForFocusLoss = gameOutOfFocus && (_timerWasInGameplay || inGameplay);
        bool readFrames = !usePrecisionSample || now > _lastSpeedrunTimestamp;
        long? presentCount = _runtimeTelemetryProcessId is int framePid &&
            readFrames && _pitfallFrameCounterReader.TryRead(framePid, out long observedFrames)
                ? observedFrames : readFrames ? null : _lastPresentedFrameCount;
        if (readFrames) BookEdge = presentCount is not null ? _pitfallFrameCounterReader.ReadBookEdge() : 0;
        _timersPausedForBook = _pauseInBook && inGameplay && (BookEdge & 1) != 0;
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
                _globalFramesInSecond = 0;
            // Old timer files have no cumulative count. Only initialize one at
            // zero when no elapsed time has yet been recorded; otherwise keep it
            // unknown rather than reporting a misleading partial count.
            if (_globalTotalFrames is null && _globalElapsedTicks == 0)
                _globalTotalFrames = 0;
            _activeLevelSplit?.MarkFramesAvailable();
            _suspendedLevelSplit?.MarkFramesAvailable();
            frameAvailabilityChanged |= _activeLevelSplit?.MarkTotalFramesAvailable() ?? false;
            frameAvailabilityChanged |= _suspendedLevelSplit?.MarkTotalFramesAvailable() ?? false;
        }
        else
        {
            _lastFrameCounterProcessId = null;
            _lastPresentedFrameCount = null;
            _frameCounterAvailable = false;
            if (_globalFramesInSecond is not null || _globalTotalFrames is not null)
            {
                _globalFramesInSecond = null;
                _globalTotalFrames = null;
                frameAvailabilityChanged = true;
            }
            frameAvailabilityChanged |= _activeLevelSplit?.MarkFramesUnavailable() ?? false;
            frameAvailabilityChanged |= _suspendedLevelSplit?.MarkFramesUnavailable() ?? false;
        }
        bool changed = frameAvailabilityChanged;

        // Preserve the active visit while the autosplitter's verified load
        // flag is set. By default timing pauses; opt-in RTA mode includes the
        // loading interval using QPC even when gameplay timing uses frames.
        if (_hasMatchingRunningGame && loading && _timerWasInGameplay)
        {
            bool continuingLoadInterval = _loadingIntervalActive;
            if (IncludeLoadingTime)
            {
                if (accrue && _lastSpeedrunTimestamp != 0)
                {
                    long delta = continuingLoadInterval
                        ? QpcElapsedInterval(now, _lastSpeedrunTimestamp)
                        : ElapsedInterval(now, frameDelta);
                    changed |= AccrueSpeedrunTimerInterval(delta, frameDelta);
                }
                _loadingIntervalActive = true;
                _lastSpeedrunTimestamp = pauseForFocusLoss ? 0 : now;
                _timersPausedForLoading = false;
                _timersPausedForFocusLoss = pauseForFocusLoss;
                UpdateSpeedrunTimerStatus();
                if (changed) SaveSpeedrunTimerState();
                return;
            }

            _loadingIntervalActive = false;
            if (accrue && _lastSpeedrunTimestamp != 0)
            {
                long delta = ElapsedInterval(now, frameDelta);
                changed |= AccrueSpeedrunTimerInterval(delta, precisionMode ? 0 : frameDelta);
            }
            _lastSpeedrunTimestamp = 0;
            _timersPausedForLoading = true;
            UpdateSpeedrunTimerStatus();
            if (changed) SaveSpeedrunTimerState();
            return;
        }

        // Include the final loading interval through the first observation
        // that clears the loading flag, then resume the selected gameplay clock.
        if (_loadingIntervalActive)
        {
            if (IncludeLoadingTime && accrue && _lastSpeedrunTimestamp != 0)
                changed |= AccrueSpeedrunTimerInterval(
                    QpcElapsedInterval(now, _lastSpeedrunTimestamp), frameDelta);
            _loadingIntervalActive = false;
            _lastSpeedrunTimestamp = pauseForFocusLoss ? 0 : now;
        }
        _timersPausedForLoading = false;

        if (_timersPausedForBook && _timerWasInGameplay && _timerLevelCrc == observedWorld)
        {
            // Keep the current visit and discard book frames from its totals.
            _lastSpeedrunTimestamp = 0;
            UpdateSpeedrunTimerStatus();
            if (changed) SaveSpeedrunTimerState();
            return;
        }

        if (!inGameplay)
        {
            bool hasRecentSample = precisionMode
                ? !PrecisionObservationMissing || HasFreshRuntimeObservation
                : _lastRuntimeTelemetryAt is DateTimeOffset sampledAt &&
                    DateTimeOffset.UtcNow - sampledAt < TimeSpan.FromSeconds(3);
            if (pauseForFocusLoss && _timerWasInGameplay)
            {
                if (accrue && _lastSpeedrunTimestamp != 0 && hasRecentSample)
                {
                    long delta = ElapsedInterval(now, frameDelta);
                    changed |= AccrueSpeedrunTimerInterval(delta, frameDelta);
                }
                _lastSpeedrunTimestamp = 0;
                _timersPausedForFocusLoss = true;
                UpdateSpeedrunTimerStatus();


                if (changed) SaveSpeedrunTimerState();
                return;
            }
            if (accrue && _timerWasInGameplay && _lastSpeedrunTimestamp != 0 && hasRecentSample)
            {
                long delta = ElapsedInterval(now, frameDelta);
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


            if (changed) SaveSpeedrunTimerState();
            return;
        }

        uint levelCrc = observedWorld!.Value;
        bool enteredOrChangedLevel = !_timerWasInGameplay || _timerLevelCrc != levelCrc ||
            _timerGameProcessId != _runtimeTelemetryProcessId;
        bool crossedLevelBoundary = enteredOrChangedLevel;
        if (enteredOrChangedLevel)
        {
            // Close the preceding visit at this observed boundary. Without this,
            // the timer discards the interval since its previous clock pulse whenever
            // a level change is detected (nominally 4 ms; Windows may delay callbacks).
            // A load already observed above resets _lastSpeedrunTimestamp to zero,
            // so load time remains excluded when the verified loading flag is used.
            if (accrue && _timerWasInGameplay && _lastSpeedrunTimestamp != 0)
            {
                long boundaryDelta = ElapsedInterval(now, frameDelta);
                changed |= AccrueSpeedrunTimerInterval(boundaryDelta, frameDelta);
            }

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
                previousVisit.CompletedVisit = previousVisit.LevelCrc != levelCrc;
                SavedLevelRecord record = GetLevelVisitRecord(previousVisit.LevelCrc, previousVisit.LevelName);
                if (record.PersonalBestTicks is null || previousVisit.ElapsedTicks < record.PersonalBestTicks)
                {
                    record.PersonalBestTicks = previousVisit.ElapsedTicks;
                    record.PersonalBestFramesInSecond = previousVisit.FramesInSecond;
                    record.PersonalBestTotalFrames = previousVisit.TotalFrames;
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
                long delta = ElapsedInterval(now, frameDelta);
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

        if (pauseForFocusLoss || _timersPausedForBook)
            _lastSpeedrunTimestamp = 0;
        _timersPausedForFocusLoss = pauseForFocusLoss;

        UpdateSpeedrunTimerStatus();


        if (changed && (persist || crossedLevelBoundary)) SaveSpeedrunTimerState();
    }

    private long ElapsedInterval(long now, long frameDelta)
    {
        if (precisionMode)
        {
            return QpcElapsedInterval(now, _lastSpeedrunTimestamp);
        }

        if (frameDelta <= 0) return 0;
        int rate = Math.Max(1, NominalFrameRate);
        Int128 ticks = (Int128)frameDelta * TimeSpan.TicksPerSecond + frameTickRemainder;
        frameTickRemainder = (long)(ticks % rate);
        return (long)Int128.Min(long.MaxValue, ticks / rate);
    }

    private static long QpcElapsedInterval(long now, long previous)
    {
        // Convert absolute counter values before subtracting so rounding never
        // accumulates at each timer pulse.
        long end = (long)((Int128)now * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
        long start = (long)((Int128)previous * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
        return Math.Max(0, end - start);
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
            _globalTotalFrames = AdvanceTotalFrames(_globalTotalFrames, frameDelta, _frameCounterAvailable);
            changed = true;





        }
        if (_levelSplitsEnabled && _activeLevelSplit is not null)
        {
            long before = _activeLevelSplit.ElapsedTicks;
            long? framesInSecond = AdvanceFramesInSecond(_activeLevelSplit.FramesInSecond, before, delta, frameDelta, _frameCounterAvailable);
            long? totalFrames = AdvanceTotalFrames(_activeLevelSplit.TotalFrames, frameDelta, _frameCounterAvailable);
            _activeLevelSplit.AddElapsed(delta, framesInSecond, totalFrames);
            changed = true;

        }
        return changed;
    }

    private void StartLevelSplit(uint levelCrc, bool frameCounterAvailable)
    {
        string basis = VisitTimingBasis;
        long? previousBest = LevelSplits.Where(split => split.LevelCrc == levelCrc &&
            split.CompletedVisit == true && split.TimingBasis == basis && split.ElapsedTicks > 0)
            .Select(split => (long?)split.ElapsedTicks).Min();
        _activeLevelSplit = new SpeedrunLevelSplit(LevelSplits.Count + 1, levelCrc,
            PcLevelNames.Resolve(levelCrc), 0, frameCounterAvailable ? 0 : null,
            frameCounterAvailable ? 0 : null)
        {
            IsActive = true,
            CompletedVisit = false,
            TimingBasis = basis,
            PriorBestTicks = previousBest
        };
        LevelSplits.Add(_activeLevelSplit);
        GetLevelVisitRecord(levelCrc, _activeLevelSplit.LevelName);


    }

    private void InvalidateCurrentVisitTimingBasis()
    {
        foreach (var visit in new[] { _activeLevelSplit, _suspendedLevelSplit })
            if (visit is not null) { visit.TimingBasis = null; visit.PriorBestTicks = null; }
    }

    private static long? AdvanceTotalFrames(long? existingFrames, long frameDelta, bool frameCounterAvailable)
    {
        if (!frameCounterAvailable || existingFrames is not long total) return null;
        long safeDelta = Math.Max(0, frameDelta);
        return total > long.MaxValue - safeDelta ? long.MaxValue : total + safeDelta;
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

    public void ClearGlobalTimer()
    {
        RefreshSpeedrunTimers();
        _globalElapsedTicks = 0;
        _globalFramesInSecond = _frameCounterAvailable ? 0 : null;
        _globalTotalFrames = _frameCounterAvailable ? 0 : null;





        SaveSpeedrunTimerState();
    }

    public void ClearLevelSplits()
    {
        RefreshSpeedrunTimers();
        _activeLevelSplit = null;
        ClearSuspendedSplit();
        LevelSplits.Clear();
        _levelVisitRecords.Clear();


        if (_levelSplitsEnabled && _timerWasInGameplay && _timerLevelCrc is uint crc)
        {
            StartLevelSplit(crc, _frameCounterAvailable);
            _lastSpeedrunTimestamp = precisionMode ? precisionTimestamp : Stopwatch.GetTimestamp();
        }
        SaveSpeedrunTimerState();
    }

    private void UpdateSpeedrunTimerStatus()
    {
        string status = _speedrunTimerSaveError ??
            (!_globalTimerEnabled && !_levelSplitsEnabled
                ? "Timers are off. Existing totals and splits remain saved until you clear them."
                : _timersPausedForLoading
                    ? "Timers are paused while Pitfall's loading flag is set. The current level visit is retained."
                : _loadingIntervalActive && IncludeLoadingTime
                    ? "Timing includes QPC time while Pitfall loads; load time is added to the current visit."
                : _timersPausedForBook
                    ? "Paused while the book menu is open."
                : _timersPausedForFocusLoss
                    ? "Timers are paused because Pitfall is out of focus. They resume on return without starting a new level visit."
                : !_timerWasInGameplay
                    ? HasFreshTimingObservation
                        ? "Game state is live. Enabled timers start when a loaded gameplay level is recognized."
                        : "Waiting for fresh game state. Timers start when a loaded gameplay level is recognized."
                    : _globalTimerEnabled && _levelSplitsEnabled
                        ? "Global timer and current level split are running."
                        : _globalTimerEnabled
                            ? "Global timer is running; per-level splits are off."
                            : "Per-level split is running; global timer is off.");
        SpeedrunTimerStatus = status;
    }

    private sealed class SavedSpeedrunTimerState
    {
        public bool PrecisionMode { get; init; }
        public bool GlobalEnabled { get; init; }
        public bool LevelSplitsEnabled { get; init; }
        public bool AutoPauseOnFocusLoss { get; init; }
        public bool PauseInBook { get; init; }
        public bool IncludeLoadingTime { get; init; }
        public bool RoundNativeTimeToMilliseconds { get; init; }
        public long GlobalElapsedTicks { get; init; }
        public long? GlobalFramesInSecond { get; init; }
        public long? GlobalTotalFrames { get; init; }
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
        public long? PersonalBestTotalFrames { get; set; }
        public long LatestTicks { get; set; }
        public long? LatestFramesInSecond { get; set; }
        public long? LatestTotalFrames { get; set; }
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
            record.LatestTotalFrames = split.TotalFrames;
        }

        return _levelVisitRecords.Values.ToList();
    }
    private sealed class SavedLevelSplit
    {
        public uint LevelCrc { get; init; }
        public string LevelName { get; init; } = "";
        public long ElapsedTicks { get; init; }
        public long? FramesInSecond { get; init; }
        public long? TotalFrames { get; init; }
        public string? TimingBasis { get; init; }
        public long? PriorBestTicks { get; init; }
        public bool? CompletedVisit { get; init; }
    }
}
