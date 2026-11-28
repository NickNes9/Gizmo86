using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.Json;
using Gizmo86.Desktop.ViewModels;

sealed class SpeedrunClock : IDisposable
{
    private readonly string _speedrunTimerPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86.Next", "speedrun-timers.json");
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

    private bool _globalTimerEnabled, _levelSplitsEnabled, _timerWasInGameplay;
    private bool _autoPauseTimersOnFocusLoss, _timersPausedForFocusLoss, _timersPausedForLoading;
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
    public string GlobalTimerStateText => !_globalTimerEnabled ? "Off" : _timersPausedForLoading ? "Paused — Pitfall is loading" : _timersPausedForFocusLoss ? "Paused — Pitfall is out of focus" : _timerWasInGameplay ? "Running" : "Waiting for gameplay";
    public string LevelSplitsStateText => !_levelSplitsEnabled ? "Off" : _timersPausedForLoading ? "Paused — Pitfall is loading" : _timersPausedForFocusLoss ? "Paused — Pitfall is out of focus" : _activeLevelSplit is not null ? "Current visit running" : "Waiting for gameplay";
    public string SpeedrunTimerStatus { get => _speedrunTimerStatus; private set => Set(ref _speedrunTimerStatus, value); }
    public ObservableCollection<SpeedrunLevelSplit> LevelSplits { get; } = [];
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
            _globalTimerEnabled = saved.GlobalEnabled;
            _levelSplitsEnabled = saved.LevelSplitsEnabled;
            _autoPauseTimersOnFocusLoss = saved.AutoPauseOnFocusLoss;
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
                    split.TotalFrames is long splitTotalFrames ? Math.Max(0, splitTotalFrames) : null));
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
                GlobalEnabled = _globalTimerEnabled,
                LevelSplitsEnabled = _levelSplitsEnabled,
                AutoPauseOnFocusLoss = _autoPauseTimersOnFocusLoss,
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
                    TotalFrames = split.TotalFrames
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
        long now = Stopwatch.GetTimestamp();
        bool inGameplay = _hasMatchingRunningGame && _runtimeTelemetryLastReadSucceeded &&
            _currentLevelCrc is not null && CurrentLevelIsFresh && _gameIsLoading != true;
        bool gameOutOfFocus = _autoPauseTimersOnFocusLoss && _hasMatchingRunningGame &&
            _runtimeTelemetryProcessId is int focusProcessId && !HintOverlay.IsForeground(focusProcessId);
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
        // flag is set. The timer pulse runs independently of level polling, so
        // after this state arrives it stops accumulating during the load.
        if (_hasMatchingRunningGame && _gameIsLoading == true && _timerWasInGameplay)
        {
            if (accrue && _lastSpeedrunTimestamp != 0)
            {
                long delta = Math.Max(0, Stopwatch.GetElapsedTime(_lastSpeedrunTimestamp, now).Ticks);
                changed |= AccrueSpeedrunTimerInterval(delta, frameDelta: 0);
            }
            _lastSpeedrunTimestamp = 0;
            _timersPausedForLoading = true;
            UpdateSpeedrunTimerStatus();
            if (changed) SaveSpeedrunTimerState();
            return;
        }
        _timersPausedForLoading = false;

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


            if (changed) SaveSpeedrunTimerState();
            return;
        }

        uint levelCrc = _currentLevelCrc!.Value;
        bool enteredOrChangedLevel = !_timerWasInGameplay || _timerLevelCrc != levelCrc;
        bool crossedLevelBoundary = enteredOrChangedLevel;
        if (enteredOrChangedLevel)
        {
            // Close the preceding visit at this observed boundary. Without this,
            // the timer discards the interval since its previous clock pulse whenever
            // a level change is detected (nominally 4 ms; Windows may delay callbacks).
            // A load already observed above resets _lastSpeedrunTimestamp to zero,
            // so load time remains excluded when the verified loading flag is used.
            if (_timerWasInGameplay && _lastSpeedrunTimestamp != 0)
            {
                long boundaryDelta = Math.Max(0, Stopwatch.GetElapsedTime(_lastSpeedrunTimestamp, now).Ticks);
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
        _activeLevelSplit = new SpeedrunLevelSplit(LevelSplits.Count + 1, levelCrc,
            PcLevelNames.Resolve(levelCrc), 0, frameCounterAvailable ? 0 : null,
            frameCounterAvailable ? 0 : null) { IsActive = true };
        LevelSplits.Add(_activeLevelSplit);
        GetLevelVisitRecord(levelCrc, _activeLevelSplit.LevelName);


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
            _lastSpeedrunTimestamp = Stopwatch.GetTimestamp();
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

    private sealed class SavedSpeedrunTimerState
    {
        public bool GlobalEnabled { get; init; }
        public bool LevelSplitsEnabled { get; init; }
        public bool AutoPauseOnFocusLoss { get; init; }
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
    }
}
