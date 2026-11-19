using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Avalonia.Threading;
using Gizmo86.Core.Gameplay;
using Gizmo86.Core.Scripts;
using Gizmo86.Desktop;

namespace Gizmo86.Desktop.ViewModels;

public sealed record DeveloperToolsEvent(DateTimeOffset Timestamp, string Category, string Message)
{
    public string TimestampText => Timestamp.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture);
}

public sealed class DeveloperToolsEventLog
{
    public const int Capacity = 24;

    public ObservableCollection<DeveloperToolsEvent> Entries { get; } = [];

    public void Add(string category, string message, DateTimeOffset? timestamp = null)
    {
        Entries.Insert(0, new(timestamp ?? DateTimeOffset.Now, category, message));
        while (Entries.Count > Capacity)
            Entries.RemoveAt(Entries.Count - 1);
    }
}

/// <summary>Read-only adapter over the live state already owned by Game Settings and Memory Watch.</summary>
public sealed class DeveloperToolsViewModel : INotifyPropertyChanged, IDisposable
{
    private static readonly IReadOnlyList<ScriptFunctionCatalogEntry> AllVmFunctions =
        GameScriptDisassembler.FunctionCatalogEntries;
    private readonly GameSettingsViewModel _game;
    private readonly MemoryWatchViewModel _memoryWatch;
    private bool? _previousProcessState;
    private string? _previousTelemetryState;
    private bool? _previousMemoryWatchEnabled;
    private string? _previousScannerState;
    private string _executableFingerprint = "No configured executable found.";
    private string _functionQuery = string.Empty;
    private IReadOnlyList<GameFunctionAtlasEntry> _filteredFunctions = GameFunctionAtlas.Entries;
    private string _vmFunctionQuery = string.Empty;
    private IReadOnlyList<ScriptFunctionCatalogEntry> _filteredVmFunctions = AllVmFunctions;
    private string _vmFunctionCallerFilter = "All functions";
    private string _vmFunctionSort = "Table / index";
    private string _callSiteQuery = string.Empty;
    private string _callSiteCategory = GameFunctionCallSiteIndex.AllCategory;
    private IReadOnlyList<GameFunctionCallSiteReference> _filteredCallSites = GameFunctionCallSiteIndex.Entries;
    private string _resourceCrcLookupInput = string.Empty;
    private string _resourceCrcLookupResult = "Paste resource CRCs from a caller entry to resolve them against the selected PC installation.";
    private string? _resourceCrcIndexDirectory;
    private ScriptResourceKeyIndex? _resourceCrcIndex;
    private bool _isResolvingResourceCrcs;
    private readonly List<PlayerRouteTraceSample> _routeTraceSamples = [];
    private bool _isRouteRecording;
    private long _routeTraceStartedAtTimestamp;
    private DateTimeOffset _routeTraceStartedAtUtc;
    private DateTimeOffset _routeTraceStoppedAtUtc;
    private int? _routeTraceProcessId;
    private uint? _routeTraceLastLevelCrc;
    private int _routeTraceVisitNumber;
    private string _routeTraceExecutableFingerprint = "";
    private string _routeTraceStatusText = "Start an opt-in recording while gameplay telemetry is live.";
    private PlayerRouteTraceDocument? _loadedRouteTraceDocument;
    private PlayerRouteTracePlayback? _loadedRouteTracePlayback;
    private string _loadedRouteTraceFileName = "";
    private string _routeTraceLoadStatusText = "No saved route loaded.";
    private readonly DispatcherTimer _routeReplayTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private bool _isRouteReplayPlaying;
    private int _selectedRouteVisitIndex;
    private double _routeReplayProgress;
    private long _routeReplayElapsedTicks;
    private long _routeReplayLastTimestamp;
    private PlayerRouteGhostPose? _currentRouteGhostPose;
    private IReadOnlyList<PlayerRouteGhostPose> _routeReplayTrack = Array.Empty<PlayerRouteGhostPose>();
    private string _routeReplayStatusText = "Load a saved run to preview its position ghost.";
    private const int MaximumRouteTraceSamples = 250_000;
    private bool _disposed;

    public DeveloperToolsViewModel(GameSettingsViewModel game, MemoryWatchViewModel memoryWatch)
    {
        _game = game ?? throw new ArgumentNullException(nameof(game));
        _memoryWatch = memoryWatch ?? throw new ArgumentNullException(nameof(memoryWatch));
        _game.PropertyChanged += OnGamePropertyChanged;
        _game.CurrentLevelChanged += OnCurrentLevelChanged;
        _game.RuntimeTelemetrySampled += OnRuntimeTelemetrySampled;
        _memoryWatch.PropertyChanged += OnMemoryWatchPropertyChanged;
        _memoryWatch.Processes.CollectionChanged += OnProcessesChanged;
        _routeReplayTimer.Tick += (_, _) => AdvanceRouteReplay();
        RefreshExecutableFingerprint();

        RecentEvents.Add("Session", "Developer Tools opened; values are read-only.");
        _previousProcessState = _game.IsMatchingGameRunning;
        _previousTelemetryState = TelemetryStateKey;
        _previousMemoryWatchEnabled = _memoryWatch.MonitoringEnabled;
        _previousScannerState = ScannerStateKey;
        RecentEvents.Add("Runtime", RuntimeSummaryText);
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public DeveloperToolsEventLog RecentEvents { get; } = new();
    public string FunctionQuery
    {
        get => _functionQuery;
        set
        {
            if (_functionQuery == value) return;
            _functionQuery = value;
            _filteredFunctions = GameFunctionAtlas.Search(value);
            OnPropertyChanged(nameof(FunctionQuery));
            OnPropertyChanged(nameof(FilteredFunctions));
            OnPropertyChanged(nameof(FunctionAtlasCountText));
        }
    }
    public IReadOnlyList<GameFunctionAtlasEntry> FilteredFunctions => _filteredFunctions;
    public string FunctionAtlasCountText =>
        $"Showing {_filteredFunctions.Count:N0} of {GameFunctionAtlas.Entries.Count:N0} curated PC function entries.";
    public string VmFunctionQuery
    {
        get => _vmFunctionQuery;
        set
        {
            if (_vmFunctionQuery == value) return;
            _vmFunctionQuery = value;
            RefreshVmFunctionCatalog();
            OnPropertyChanged(nameof(VmFunctionQuery));
        }
    }
    public IReadOnlyList<ScriptFunctionCatalogEntry> FilteredVmFunctions => _filteredVmFunctions;
    public string VmFunctionCatalogCountText =>
        $"Showing {_filteredVmFunctions.Count:N0} of {AllVmFunctions.Count:N0} PC script-VM entries; " +
        $"{AllVmFunctions.Count(entry => entry.CallSites is > 0):N0} have decoded callers.";
    public string VmFunctionUsageStatusText => GameScriptDisassembler.FunctionUsageSummaryStatusText;
    public IReadOnlyList<string> VmFunctionCallerFilterOptions { get; } =
        ["All functions", "With decoded callers", "No decoded callers"];
    public IReadOnlyList<string> VmFunctionSortOptions { get; } =
        ["Table / index", "Most call sites", "Most script entries"];
    public string VmFunctionCallerFilter
    {
        get => _vmFunctionCallerFilter;
        set
        {
            if (_vmFunctionCallerFilter == value) return;
            _vmFunctionCallerFilter = value;
            RefreshVmFunctionCatalog();
            OnPropertyChanged(nameof(VmFunctionCallerFilter));
        }
    }
    public string VmFunctionSort
    {
        get => _vmFunctionSort;
        set
        {
            if (_vmFunctionSort == value) return;
            _vmFunctionSort = value;
            RefreshVmFunctionCatalog();
            OnPropertyChanged(nameof(VmFunctionSort));
        }
    }
    public string CallSiteQuery
    {
        get => _callSiteQuery;
        set
        {
            if (_callSiteQuery == value) return;
            _callSiteQuery = value;
            _filteredCallSites = GameFunctionCallSiteIndex.Search(value, _callSiteCategory);
            OnPropertyChanged(nameof(CallSiteQuery));
            OnPropertyChanged(nameof(FilteredCallSites));
            OnPropertyChanged(nameof(CallSiteCountText));
        }
    }
    public IReadOnlyList<string> CallSiteCategories => GameFunctionCallSiteIndex.Categories;
    public string CallSiteCategory
    {
        get => _callSiteCategory;
        set
        {
            if (_callSiteCategory == value) return;
            _callSiteCategory = value;
            _filteredCallSites = GameFunctionCallSiteIndex.Search(_callSiteQuery, value);
            OnPropertyChanged(nameof(CallSiteCategory));
            OnPropertyChanged(nameof(FilteredCallSites));
            OnPropertyChanged(nameof(CallSiteCountText));
        }
    }
    public IReadOnlyList<GameFunctionCallSiteReference> FilteredCallSites => _filteredCallSites;
    public string CallSiteIndexStatusText => GameFunctionCallSiteIndex.StatusText;
    public string CallSiteCountText =>
        $"Showing {_filteredCallSites.Count:N0} of {GameFunctionCallSiteIndex.Entries.Count:N0} script/function references.";
    public string ResourceCrcLookupInput
    {
        get => _resourceCrcLookupInput;
        set
        {
            if (_resourceCrcLookupInput == value) return;
            _resourceCrcLookupInput = value;
            OnPropertyChanged(nameof(ResourceCrcLookupInput));
            OnPropertyChanged(nameof(CanResolveResourceCrcs));
        }
    }
    public string ResourceCrcLookupResult
    {
        get => _resourceCrcLookupResult;
        private set
        {
            if (_resourceCrcLookupResult == value) return;
            _resourceCrcLookupResult = value;
            OnPropertyChanged(nameof(ResourceCrcLookupResult));
        }
    }
    public bool CanResolveResourceCrcs => !_isResolvingResourceCrcs &&
        !string.IsNullOrWhiteSpace(_resourceCrcLookupInput) && !string.IsNullOrWhiteSpace(_game.GameDataDirectory);

    public async Task ResolveResourceCrcsAsync()
    {
        if (_isResolvingResourceCrcs) return;
        string? dataDirectory = _game.GameDataDirectory;
        if (string.IsNullOrWhiteSpace(dataDirectory) || !Directory.Exists(dataDirectory))
        {
            ResourceCrcLookupResult = "Choose a valid Pitfall installation in Game Settings first; the lookup reads its PC .arc entry names.";
            return;
        }

        uint[] allResourceCrcs = Regex.Matches(_resourceCrcLookupInput,
                @"(?<![A-Fa-f0-9])(?:0x)?[A-Fa-f0-9]{8}(?![A-Fa-f0-9])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            .Cast<Match>()
            .Select(match => match.Value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? match.Value[2..]
                : match.Value)
            .Select(value => uint.Parse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            .Distinct()
            .ToArray();
        uint[] resourceCrcs = allResourceCrcs.Take(32).ToArray();
        if (resourceCrcs.Length == 0)
        {
            ResourceCrcLookupResult = "Paste one or more 8-digit CRCs, such as 0x6B2231E0.";
            return;
        }

        string fullDirectory;
        try { fullDirectory = Path.GetFullPath(dataDirectory); }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            ResourceCrcLookupResult = $"The configured PC data folder could not be read: {error.Message}";
            return;
        }

        _isResolvingResourceCrcs = true;
        OnPropertyChanged(nameof(CanResolveResourceCrcs));
        ResourceCrcLookupResult = "Reading the selected PC archive names…";
        try
        {
            ScriptResourceKeyIndex index = _resourceCrcIndex is not null &&
                string.Equals(_resourceCrcIndexDirectory, fullDirectory, StringComparison.OrdinalIgnoreCase)
                ? _resourceCrcIndex
                : await Task.Run(() => ScriptResourceKeyIndex.ReadFromDirectory(fullDirectory));
            _resourceCrcIndex = index;
            _resourceCrcIndexDirectory = fullDirectory;

            string[] rows = resourceCrcs.Select(crc =>
            {
                IReadOnlyList<string> matches = index.FindMatches(crc);
                if (matches.Count == 0) return $"0x{crc:X8} — no exact name found in this installation.";
                string[] shown = matches.Take(8).ToArray();
                string suffix = matches.Count > shown.Length ? $"\n  … and {matches.Count - shown.Length} more match(es)" : string.Empty;
                return $"0x{crc:X8}\n  {string.Join("\n  ", shown)}{suffix}";
            }).ToArray();
            string truncated = allResourceCrcs.Length > resourceCrcs.Length
                ? " Only the first 32 distinct CRCs are shown."
                : string.Empty;
            ResourceCrcLookupResult = $"Checked {resourceCrcs.Length} CRC(s) against {index.ReadableArchiveCount} readable archive(s)." +
                (index.UnreadableArchives.Count > 0 ? $" {index.UnreadableArchives.Count} archive(s) were unreadable." : string.Empty) +
                truncated + Environment.NewLine + string.Join(Environment.NewLine + Environment.NewLine, rows);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or System.Security.SecurityException)
        {
            ResourceCrcLookupResult = $"Resource lookup failed without changing game data: {error.Message}";
        }
        finally
        {
            _isResolvingResourceCrcs = false;
            OnPropertyChanged(nameof(CanResolveResourceCrcs));
        }
    }

    public bool IsRouteRecording => _isRouteRecording;
    public bool HasRouteTraceSamples => _routeTraceSamples.Count > 0;
    public bool CanStartRouteRecording => !_isRouteRecording && !HasRouteTraceSamples &&
        _game.IsMatchingGameRunning && _game.CurrentLevelIsFresh &&
        _game.RuntimeTelemetryProcessId is not null && _game.CurrentLevelCrc is not null &&
        _game.HarryX is not null && _game.HarryY is not null && _game.HarryZ is not null;
    public bool CanStopRouteRecording => _isRouteRecording;
    public bool CanExportRouteTrace => !_isRouteRecording && HasRouteTraceSamples;
    public bool CanLoadRouteTrace => !_isRouteRecording;
    public bool HasLoadedRouteTrace => _loadedRouteTracePlayback is not null;
    public string RouteTraceSampleCountText => $"{_routeTraceSamples.Count:N0} position samples · {_routeTraceVisitNumber:N0} level visit(s)";
    public string RouteTraceStatusText => _routeTraceStatusText;
    public string RouteTraceLoadStatusText => _routeTraceLoadStatusText;
    public bool IsRouteReplayPlaying => _isRouteReplayPlaying;
    public bool CanPlayRouteReplay => HasLoadedRouteTrace && !_isRouteReplayPlaying;
    public bool CanPauseRouteReplay => _isRouteReplayPlaying;
    public int SelectedRouteVisitIndex
    {
        get => _selectedRouteVisitIndex;
        set
        {
            int maximum = Math.Max(0, (_loadedRouteTracePlayback?.Visits.Count ?? 0) - 1);
            int selected = Math.Clamp(value, 0, maximum);
            if (_selectedRouteVisitIndex == selected) return;
            PauseRouteReplay(resetStatus: false);
            _selectedRouteVisitIndex = selected;
            _routeReplayElapsedTicks = 0;
            _routeReplayProgress = 0;
            _routeReplayStatusText = _loadedRouteTracePlayback is null
                ? "Load a saved run to preview its position ghost."
                : $"Selected {_loadedRouteTracePlayback.Visits[selected].LevelName}, visit {_loadedRouteTracePlayback.Visits[selected].VisitNumber}.";
            RefreshRouteReplayTrack();
            RefreshRouteReplayPose();
            NotifyRouteReplay();
        }
    }
    public double RouteReplayProgress
    {
        get => _routeReplayProgress;
        set
        {
            double progress = double.IsFinite(value) ? Math.Clamp(value, 0d, 1000d) : 0d;
            if (Math.Abs(_routeReplayProgress - progress) < 0.01) return;
            _routeReplayProgress = progress;
            if (_loadedRouteTracePlayback is not null &&
                _selectedRouteVisitIndex < _loadedRouteTracePlayback.Visits.Count)
            {
                PlayerRouteTraceVisit visit = _loadedRouteTracePlayback.Visits[_selectedRouteVisitIndex];
                double requestedTicks = visit.DurationStopwatchTicks * (progress / 1000d);
                _routeReplayElapsedTicks = requestedTicks >= visit.DurationStopwatchTicks
                    ? visit.DurationStopwatchTicks
                    : (long)Math.Max(0, requestedTicks);
                RefreshRouteReplayPose();
            }
            OnPropertyChanged(nameof(RouteReplayProgress));
            OnPropertyChanged(nameof(RouteReplayTimeText));
        }
    }
    public string RouteReplayStatusText => _routeReplayStatusText;
    public string RouteReplayPositionText => _currentRouteGhostPose is PlayerRouteGhostPose pose
        ? string.Create(CultureInfo.InvariantCulture, $"Ghost position  X {pose.X:0.000}   Y {pose.Y:0.000}   Z {pose.Z:0.000}")
        : "Ghost position —";
    public IReadOnlyList<PlayerRouteGhostPose> RouteReplayTrack => _routeReplayTrack;
    public PlayerRouteGhostPose? CurrentRouteGhostPose => _currentRouteGhostPose;
    public string RouteReplayTimeText
    {
        get
        {
            if (_loadedRouteTracePlayback is null || _selectedRouteVisitIndex >= _loadedRouteTracePlayback.Visits.Count)
                return "00:00:00.000 / 00:00:00.000";
            PlayerRouteTraceVisit visit = _loadedRouteTracePlayback.Visits[_selectedRouteVisitIndex];
            double frequency = _loadedRouteTraceDocument!.StopwatchFrequency;
            return string.Create(CultureInfo.InvariantCulture,
                $"{FormatRouteTime(_routeReplayElapsedTicks / frequency)} / {FormatRouteTime(visit.DurationStopwatchTicks / frequency)}");
        }
    }
    public string LoadedRouteTraceSummaryText => _loadedRouteTraceDocument is null
        ? "Load a saved route JSON to inspect its level visits."
        : $"{_loadedRouteTraceFileName} · {_loadedRouteTraceDocument.Samples.Count:N0} samples · {_loadedRouteTracePlayback!.Visits.Count:N0} visits · schema {_loadedRouteTraceDocument.SchemaVersion}";
    public IReadOnlyList<string> LoadedRouteVisitLines => _loadedRouteTracePlayback is null
        ? Array.Empty<string>()
        : _loadedRouteTracePlayback.Visits.Select(visit =>
        {
            double seconds = visit.DurationStopwatchTicks / (double)_loadedRouteTraceDocument!.StopwatchFrequency;
            return string.Create(CultureInfo.InvariantCulture,
                $"Visit {visit.VisitNumber}: {visit.LevelName} · {seconds:0.00}s · {visit.SampleCount:N0} samples");
        }).ToArray();
    public PlayerRouteTracePlayback? LoadedRoutePlayback => _loadedRouteTracePlayback;

    public void PlayRouteReplay()
    {
        if (_loadedRouteTracePlayback is null || _loadedRouteTracePlayback.Visits.Count == 0)
            return;
        if (_selectedRouteVisitIndex >= _loadedRouteTracePlayback.Visits.Count)
            SelectedRouteVisitIndex = 0;
        PlayerRouteTraceVisit visit = _loadedRouteTracePlayback.Visits[_selectedRouteVisitIndex];
        if (_routeReplayElapsedTicks >= visit.DurationStopwatchTicks)
        {
            _routeReplayElapsedTicks = 0;
            _routeReplayProgress = 0;
        }
        _routeReplayLastTimestamp = Stopwatch.GetTimestamp();
        _isRouteReplayPlaying = true;
        _routeReplayStatusText = $"Playing position ghost preview: {visit.LevelName}, visit {visit.VisitNumber}. This does not create an in-game character.";
        RefreshRouteReplayPose();
        _routeReplayTimer.Start();
        NotifyRouteReplay();
    }

    public void PauseRouteReplay()
    {
        PauseRouteReplay(resetStatus: true);
        NotifyRouteReplay();
    }

    public string ProcessStatusText => _game.IsMatchingGameRunning ? "Running" : "Not running";
    public string ProcessIdText => _game.RuntimeTelemetryProcessId?.ToString(CultureInfo.InvariantCulture) ?? "—";
    public string TelemetryStatusText => _game.CurrentLevelIsFresh
        ? "Live — refreshed about every 100 ms"
        : _game.IsMatchingGameRunning ? "Waiting for a fresh sample" : "Disconnected";
    public string LastTelemetryText => _game.RuntimeTelemetryLastReadAt is DateTimeOffset sampled
        ? sampled.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.CurrentCulture)
        : "No successful sample yet";
    public string CurrentLevelName => _game.CurrentLevelName;
    public string CurrentLevelCrcText => _game.CurrentLevel ?? "—";
    public string CurrentLevelRawText => string.IsNullOrWhiteSpace(_game.RuntimeCurrentLevelRaw)
        ? "—"
        : _game.RuntimeCurrentLevelRaw;
    public string PlayerStateText => !_game.CurrentLevelIsFresh ? "Waiting for a fresh sample"
        : _game.RuntimePlayerStateIndex is int index
            ? $"{_game.RuntimePlayerStateName ?? "Unnamed state"} ({index})" : "Unavailable for this build";
    public string HarryPositionText => FormatPosition(_game.HarryX, _game.HarryY, _game.HarryZ,
        _game.CurrentLevelIsFresh);
    public string ActiveCharacterText => string.IsNullOrWhiteSpace(_game.RuntimeActiveCharacter)
        ? "—"
        : _game.RuntimeActiveCharacter;
    public string PositionWText => _game.RuntimePositionW is float value
        ? value.ToString("0.000", CultureInfo.InvariantCulture)
        : "—";
    public string IdolCountText => _game.ObservedIdolCount is byte count
        ? count.ToString(CultureInfo.InvariantCulture)
        : "No sample yet";
    public string GameInstallStatusText => _game.GameInstallStatusText;
    public string GameExecutablePathText => _game.GameInstallExecutablePath;
    public string ExecutableFingerprintText => _executableFingerprint;
    public string GizmoBuildText => typeof(DeveloperToolsViewModel).Assembly.GetName().Version?.ToString()
        ?? "Version metadata unavailable";
    public string RuntimeSummaryText => $"{ProcessStatusText}; {TelemetryStatusText}; {CurrentLevelName}";
    public string MemoryWatchSummaryText => _memoryWatch.MonitoringSummary;
    public string MemoryWatchStatusText => _memoryWatch.Status;
    public string MemoryWatchScannerText => _memoryWatch.ScanStateText;
    public string MemoryWatchTargetText => !_memoryWatch.MonitoringEnabled
        ? "Process detection is off"
        : _memoryWatch.SelectedProcess?.DisplayName ?? (_memoryWatch.Processes.Count == 0
            ? "No Pitfall process selected"
            : $"{_memoryWatch.Processes.Count} Pitfall process(es) found");

    public void StartRouteRecording()
    {
        if (!CanStartRouteRecording)
        {
            _routeTraceStatusText = HasRouteTraceSamples
                ? "Export the current trace before starting another recording."
                : "Wait for a fresh gameplay level and XYZ sample before recording.";
            NotifyRouteTrace();
            return;
        }

        _routeTraceSamples.Clear();
        _routeTraceStartedAtTimestamp = Stopwatch.GetTimestamp();
        _routeTraceStartedAtUtc = DateTimeOffset.UtcNow;
        _routeTraceStoppedAtUtc = default;
        _routeTraceProcessId = _game.RuntimeTelemetryProcessId;
        _routeTraceLastLevelCrc = null;
        _routeTraceVisitNumber = 0;
        _routeTraceExecutableFingerprint = _executableFingerprint;
        _isRouteRecording = true;
        _routeTraceStatusText = "Recording read-only XYZ samples about every 100 ms, with the latest successful D3D Present counter when available. This is timing groundwork, not an in-game ghost.";
        RecentEvents.Add("Route trace", "Position recording started.");
        NotifyRouteTrace();
    }

    public void StopRouteRecording(string? reason = null)
    {
        if (!_isRouteRecording) return;
        _isRouteRecording = false;
        _routeTraceStoppedAtUtc = DateTimeOffset.UtcNow;
        _routeTraceStatusText = _routeTraceSamples.Count == 0
            ? reason ?? "Recording stopped before a position sample was captured."
            : $"Recording stopped with {_routeTraceSamples.Count:N0} samples. Export the JSON before starting another trace.";
        if (!string.IsNullOrWhiteSpace(reason) && _routeTraceSamples.Count > 0)
            _routeTraceStatusText += $" {reason}";
        RecentEvents.Add("Route trace", _routeTraceStatusText);
        NotifyRouteTrace();
    }

    public PlayerRouteTraceDocument? CreateRouteTraceDocument()
    {
        if (!CanExportRouteTrace) return null;
        DateTimeOffset stoppedAt = _routeTraceStoppedAtUtc == default ? DateTimeOffset.UtcNow : _routeTraceStoppedAtUtc;
        return new PlayerRouteTraceDocument(
            SchemaVersion: 3,
            StartedAtUtc: _routeTraceStartedAtUtc,
            StoppedAtUtc: stoppedAt,
            StopwatchFrequency: Stopwatch.Frequency,
            ExecutableFingerprint: _routeTraceExecutableFingerprint,
            SampleCadenceMilliseconds: 100,
            Samples: _routeTraceSamples.ToArray());
    }

    public void MarkRouteTraceExported(string fileName)
    {
        int sampleCount = _routeTraceSamples.Count;
        _routeTraceSamples.Clear();
        _routeTraceLastLevelCrc = null;
        _routeTraceVisitNumber = 0;
        _routeTraceStartedAtTimestamp = 0;
        _routeTraceProcessId = null;
        _routeTraceStatusText = $"Saved {sampleCount:N0} position samples to {fileName}. You can record another run.";
        RecentEvents.Add("Route trace", $"Exported {sampleCount:N0} samples to {fileName}.");
        NotifyRouteTrace();
    }

    public void SetRouteTraceExportStatus(string message)
    {
        _routeTraceStatusText = message;
        NotifyRouteTrace();
    }

    public void LoadRouteTrace(ReadOnlySpan<byte> json, string fileName)
    {
        PauseRouteReplay(resetStatus: false);
        PlayerRouteTraceDocument document = PlayerRouteTraceJsonCodec.Deserialize(json);
        var playback = new PlayerRouteTracePlayback(document);

        _loadedRouteTraceDocument = document;
        _loadedRouteTracePlayback = playback;
        _loadedRouteTraceFileName = Path.GetFileName(fileName);
        _selectedRouteVisitIndex = 0;
        _routeReplayElapsedTicks = 0;
        _routeReplayProgress = 0;
        _currentRouteGhostPose = null;
        _routeTraceLoadStatusText = "Saved run loaded. Choose a visit and play its position ghost preview; in-game character replay is not connected yet.";
        _routeReplayStatusText = playback.Visits.Count > 0
            ? $"Ready to preview {playback.Visits[0].LevelName}, visit {playback.Visits[0].VisitNumber}."
            : "This saved run has no playable level visits.";
        RefreshRouteReplayTrack();
        RecentEvents.Add("Route replay", $"Loaded {_loadedRouteTraceFileName} ({document.Samples.Count:N0} samples, {playback.Visits.Count:N0} visits).");
        RefreshRouteReplayPose();
        NotifyLoadedRoute();
        OnPropertyChanged(nameof(RouteTraceLoadStatusText));
    }

    public void SetRouteTraceLoadStatus(string message)
    {
        _routeTraceLoadStatusText = message;
        OnPropertyChanged(nameof(RouteTraceLoadStatusText));
    }

    public void UnloadRouteTrace()
    {
        if (_loadedRouteTracePlayback is null) return;
        PauseRouteReplay(resetStatus: false);
        string previousFileName = _loadedRouteTraceFileName;
        _loadedRouteTraceDocument = null;
        _loadedRouteTracePlayback = null;
        _loadedRouteTraceFileName = "";
        _selectedRouteVisitIndex = 0;
        _routeReplayElapsedTicks = 0;
        _routeReplayProgress = 0;
        _currentRouteGhostPose = null;
        _routeReplayTrack = Array.Empty<PlayerRouteGhostPose>();
        _routeTraceLoadStatusText = "Saved route unloaded.";
        _routeReplayStatusText = "Load a saved run to preview its position ghost.";
        RecentEvents.Add("Route replay", $"Unloaded {previousFileName}.");
        NotifyLoadedRoute();
        OnPropertyChanged(nameof(RouteTraceLoadStatusText));
    }

    private bool _entityInspectionBusy;
    private string _entityInspectionJson = "";
    private string _entityInspectionStatus = "No level entity observation captured.";
    public bool CanReadLevelEntities => !_entityInspectionBusy && _game.IsMatchingGameRunning;
    public string EntityInspectionJson => _entityInspectionJson;
    public string EntityInspectionStatus => _entityInspectionStatus;

    public async Task ReadLevelEntitiesAsync()
    {
        if (!CanReadLevelEntities) return;
        _entityInspectionBusy = true;
        _entityInspectionStatus = "Reading the level entity index...";
        OnPropertyChanged(nameof(CanReadLevelEntities));
        OnPropertyChanged(nameof(EntityInspectionStatus));
        try
        {
            var response = await _game.HandleLevelEntitiesControlRequestAsync("ui");
            _entityInspectionStatus = response.Message;
            _entityInspectionJson = response.Success && response.Details is not null
                ? System.Text.Json.JsonSerializer.Serialize(response.Details,
                    new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) : "";
        }
        catch (Exception error)
        {
            _entityInspectionStatus = $"Entity inspection failed: {error.Message}";
            _entityInspectionJson = "";
        }
        finally
        {
            _entityInspectionBusy = false;
            OnPropertyChanged(nameof(CanReadLevelEntities));
            OnPropertyChanged(nameof(EntityInspectionStatus));
            OnPropertyChanged(nameof(EntityInspectionJson));
        }
    }

    private string TelemetryStateKey => !_game.IsMatchingGameRunning
        ? "disconnected"
        : _game.CurrentLevelIsFresh ? "live" : "waiting";

    private string ScannerStateKey => !_memoryWatch.MonitoringEnabled
        ? "off"
        : _memoryWatch.IsWatching ? "running"
        : _memoryWatch.IsPaused ? "paused" : "stopped";

    private static IReadOnlyList<ScriptFunctionCatalogEntry> SearchVmFunctions(string? query)
    {
        IEnumerable<ScriptFunctionCatalogEntry> entries = AllVmFunctions;
        if (!string.IsNullOrWhiteSpace(query))
        {
            string[] terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            entries = entries.Where(entry =>
            {
                string searchable = string.Join(' ', entry.Name, entry.Signature, entry.IdText, entry.StaticUsageText,
                    entry.TableIndex.ToString(CultureInfo.InvariantCulture),
                    entry.FunctionIndex.ToString(CultureInfo.InvariantCulture));
                return terms.All(term => searchable.Contains(term, StringComparison.OrdinalIgnoreCase));
            });
        }

        return entries.ToArray();
    }

    private void RefreshVmFunctionCatalog()
    {
        IEnumerable<ScriptFunctionCatalogEntry> entries = SearchVmFunctions(_vmFunctionQuery);
        entries = _vmFunctionCallerFilter switch
        {
            "With decoded callers" => entries.Where(entry => entry.CallSites is > 0),
            "No decoded callers" => entries.Where(entry => entry.CallSites == 0),
            _ => entries
        };
        entries = _vmFunctionSort switch
        {
            "Most call sites" => entries.OrderByDescending(entry => entry.CallSites ?? -1)
                .ThenBy(entry => entry.TableIndex).ThenBy(entry => entry.FunctionIndex),
            "Most script entries" => entries.OrderByDescending(entry => entry.ScriptReferences ?? -1)
                .ThenBy(entry => entry.TableIndex).ThenBy(entry => entry.FunctionIndex),
            _ => entries.OrderBy(entry => entry.TableIndex).ThenBy(entry => entry.FunctionIndex)
        };
        _filteredVmFunctions = entries.ToArray();
        OnPropertyChanged(nameof(FilteredVmFunctions));
        OnPropertyChanged(nameof(VmFunctionCatalogCountText));
    }

    private static string FormatPosition(float? x, float? y, float? z, bool fresh)
    {
        if (x is not float px || y is not float py || z is not float pz)
            return "No position sample yet";
        string suffix = fresh ? string.Empty : " · last sample is stale";
        return string.Create(CultureInfo.InvariantCulture,
            $"X {px:0.000}    Y {py:0.000}    Z {pz:0.000}{suffix}");
    }

    private static string FormatRouteTime(double seconds) =>
        Format(TimeSpan.FromSeconds(double.IsFinite(seconds)
            ? Math.Clamp(seconds, 0, (TimeSpan.MaxValue.Ticks - TimeSpan.TicksPerSecond) / (double)TimeSpan.TicksPerSecond)
            : 0));

    private static string Format(TimeSpan time) => string.Create(CultureInfo.InvariantCulture,
        $"{(long)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds:000}");

    private void OnGamePropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(GameSettingsViewModel.GameInstallExecutablePath) or
            nameof(GameSettingsViewModel.GameInstallStatusText))
            RefreshExecutableFingerprint();

        NotifyAll();

        if (_game.IsMatchingGameRunning != _previousProcessState)
        {
            _previousProcessState = _game.IsMatchingGameRunning;
            RecentEvents.Add("Process", _previousProcessState.Value
                ? $"Pitfall detected (PID {ProcessIdText})."
                : "Pitfall process closed or was no longer detected.");
            if (!_previousProcessState.Value)
                StopRouteRecording("The game process closed; recording stopped.");
        }

        if (!string.Equals(TelemetryStateKey, _previousTelemetryState, StringComparison.Ordinal))
        {
            _previousTelemetryState = TelemetryStateKey;
            RecentEvents.Add("Telemetry", TelemetryStatusText);
        }

        NotifyRouteTrace();
    }

    private void OnCurrentLevelChanged(string? previous, string current)
    {
        RecentEvents.Add("Level", $"Loaded {CurrentLevelName} ({current}).");
        NotifyAll();
        NotifyRouteTrace();
    }

    private void OnRuntimeTelemetrySampled(PcRuntimeTelemetrySnapshot telemetry, DateTimeOffset sampledAtUtc)
    {
        if (!_isRouteRecording)
            return;

        if (!_game.IsMatchingGameRunning || _game.RuntimeTelemetryProcessId != _routeTraceProcessId)
        {
            StopRouteRecording("The game process changed; recording stopped.");
            return;
        }

        if (_routeTraceSamples.Count >= MaximumRouteTraceSamples)
        {
            StopRouteRecording("The 250,000-sample safety limit was reached.");
            return;
        }

        if (!float.IsFinite(telemetry.HarryX) || !float.IsFinite(telemetry.HarryY) || !float.IsFinite(telemetry.HarryZ))
            return;

        if (_routeTraceLastLevelCrc != telemetry.CurrentLevelCrc)
        {
            _routeTraceLastLevelCrc = telemetry.CurrentLevelCrc;
            _routeTraceVisitNumber++;
        }

        long elapsedTicks = Math.Max(0, Stopwatch.GetTimestamp() - _routeTraceStartedAtTimestamp);
        _routeTraceSamples.Add(new PlayerRouteTraceSample(
            Sequence: _routeTraceSamples.Count + 1,
            ElapsedStopwatchTicks: elapsedTicks,
            PresentedFrameCount: _game.RuntimePresentedFrameCount,
            SampledAtUtc: sampledAtUtc,
            LevelCrc: telemetry.CurrentLevelCrc,
            LevelName: _game.CurrentLevelName,
            VisitNumber: _routeTraceVisitNumber,
            ActiveCharacter: telemetry.ActiveCharacter,
            X: telemetry.HarryX,
            Y: telemetry.HarryY,
            Z: telemetry.HarryZ,
            RotationEulerX: telemetry.RotationEulerX,
            RotationEulerY: telemetry.RotationEulerY,
            RotationEulerZ: telemetry.RotationEulerZ));
        NotifyRouteTrace();
    }

    private void OnMemoryWatchPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        NotifyMemoryWatch();
        if (_memoryWatch.MonitoringEnabled != _previousMemoryWatchEnabled)
        {
            _previousMemoryWatchEnabled = _memoryWatch.MonitoringEnabled;
            RecentEvents.Add("Memory Watch", _memoryWatch.MonitoringEnabled ? "Enabled." : "Disabled.");
        }
        if (!string.Equals(ScannerStateKey, _previousScannerState, StringComparison.Ordinal))
        {
            _previousScannerState = ScannerStateKey;
            RecentEvents.Add("Memory Watch", $"Scanner {_memoryWatch.ScanStateText.ToLowerInvariant()}.");
        }
    }

    private void OnProcessesChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        OnPropertyChanged(nameof(MemoryWatchTargetText));
    }

    private void AdvanceRouteReplay()
    {
        if (!_isRouteReplayPlaying || _loadedRouteTracePlayback is null ||
            _selectedRouteVisitIndex >= _loadedRouteTracePlayback.Visits.Count)
        {
            PauseRouteReplay(resetStatus: false);
            NotifyRouteReplay();
            return;
        }

        long now = Stopwatch.GetTimestamp();
        long elapsedTimestampTicks = Math.Max(0, now - _routeReplayLastTimestamp);
        _routeReplayLastTimestamp = now;
        double frequency = _loadedRouteTraceDocument!.StopwatchFrequency;
        double elapsedTicks = elapsedTimestampTicks / (double)Stopwatch.Frequency * frequency;
        PlayerRouteTraceVisit visit = _loadedRouteTracePlayback.Visits[_selectedRouteVisitIndex];
        double nextTicks = _routeReplayElapsedTicks + elapsedTicks;
        _routeReplayElapsedTicks = nextTicks >= visit.DurationStopwatchTicks
            ? visit.DurationStopwatchTicks
            : (long)Math.Max(0, nextTicks);
        _routeReplayProgress = visit.DurationStopwatchTicks <= 0
            ? 1000d
            : Math.Clamp(_routeReplayElapsedTicks / (double)visit.DurationStopwatchTicks * 1000d, 0d, 1000d);
        RefreshRouteReplayPose();

        if (_routeReplayElapsedTicks >= visit.DurationStopwatchTicks)
        {
            _isRouteReplayPlaying = false;
            _routeReplayTimer.Stop();
            _routeReplayStatusText = $"Preview complete: {visit.LevelName}, visit {visit.VisitNumber}.";
        }
        NotifyRouteReplay();
    }

    private void PauseRouteReplay(bool resetStatus)
    {
        _routeReplayTimer.Stop();
        bool wasPlaying = _isRouteReplayPlaying;
        _isRouteReplayPlaying = false;
        if (resetStatus && wasPlaying)
        {
            string detail = _loadedRouteTracePlayback is not null &&
                _selectedRouteVisitIndex < _loadedRouteTracePlayback.Visits.Count
                ? $"Paused at {_loadedRouteTracePlayback.Visits[_selectedRouteVisitIndex].LevelName}."
                : "Replay paused.";
            _routeReplayStatusText = detail;
        }
    }

    private void RefreshRouteReplayPose()
    {
        _currentRouteGhostPose = null;
        if (_loadedRouteTracePlayback is not null && _loadedRouteTraceDocument is not null &&
            _selectedRouteVisitIndex < _loadedRouteTracePlayback.Visits.Count)
        {
            PlayerRouteTraceVisit visit = _loadedRouteTracePlayback.Visits[_selectedRouteVisitIndex];
            if (_loadedRouteTracePlayback.TrySample(visit.LevelCrc, visit.VisitNumber,
                    _routeReplayElapsedTicks, out PlayerRouteGhostPose pose))
                _currentRouteGhostPose = pose;
        }
        OnPropertyChanged(nameof(RouteReplayPositionText));
        OnPropertyChanged(nameof(CurrentRouteGhostPose));
        OnPropertyChanged(nameof(RouteReplayTimeText));
    }

    private void RefreshRouteReplayTrack()
    {
        if (_loadedRouteTraceDocument is null || _loadedRouteTracePlayback is null ||
            _selectedRouteVisitIndex >= _loadedRouteTracePlayback.Visits.Count)
        {
            _routeReplayTrack = Array.Empty<PlayerRouteGhostPose>();
            OnPropertyChanged(nameof(RouteReplayTrack));
            return;
        }

        PlayerRouteTraceVisit visit = _loadedRouteTracePlayback.Visits[_selectedRouteVisitIndex];
        PlayerRouteTraceSample[] samples = _loadedRouteTraceDocument.Samples
            .Where(sample => sample.LevelCrc == visit.LevelCrc && sample.VisitNumber == visit.VisitNumber)
            .OrderBy(sample => sample.ElapsedStopwatchTicks)
            .ToArray();
        const int maximumPreviewPoints = 4_000;
        int stride = Math.Max(1, (int)Math.Ceiling(samples.Length / (double)maximumPreviewPoints));
        var points = new List<PlayerRouteGhostPose>(Math.Min(samples.Length, maximumPreviewPoints + 1));
        for (int index = 0; index < samples.Length; index += stride)
        {
            PlayerRouteTraceSample sample = samples[index];
            points.Add(new PlayerRouteGhostPose(sample.LevelCrc, sample.LevelName, sample.VisitNumber,
                Math.Max(0, sample.ElapsedStopwatchTicks - visit.StartElapsedStopwatchTicks),
                sample.X, sample.Y, sample.Z,
                sample.RotationEulerX, sample.RotationEulerY, sample.RotationEulerZ));
        }
        if (samples.Length > 0 && points.Count > 0 &&
            points[^1].VisitElapsedStopwatchTicks != samples[^1].ElapsedStopwatchTicks - visit.StartElapsedStopwatchTicks)
        {
            PlayerRouteTraceSample sample = samples[^1];
            points.Add(new PlayerRouteGhostPose(sample.LevelCrc, sample.LevelName, sample.VisitNumber,
                Math.Max(0, sample.ElapsedStopwatchTicks - visit.StartElapsedStopwatchTicks),
                sample.X, sample.Y, sample.Z,
                sample.RotationEulerX, sample.RotationEulerY, sample.RotationEulerZ));
        }
        _routeReplayTrack = points;
        OnPropertyChanged(nameof(RouteReplayTrack));
    }

    private void RefreshExecutableFingerprint()
    {
        string path = _game.GameInstallExecutablePath;
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
        {
            _executableFingerprint = "No configured executable file to fingerprint.";
            OnPropertyChanged(nameof(ExecutableFingerprintText));
            return;
        }

        try
        {
            using FileStream stream = File.OpenRead(path);
            string hash = Convert.ToHexString(SHA256.HashData(stream));
            var file = new FileInfo(path);
            _executableFingerprint = $"On-disk SHA-256 {hash} · {file.Length:N0} bytes";
        }
        catch (IOException)
        {
            _executableFingerprint = "Executable exists, but its fingerprint could not be read.";
        }
        catch (UnauthorizedAccessException)
        {
            _executableFingerprint = "Executable exists, but its fingerprint could not be read.";
        }
        OnPropertyChanged(nameof(ExecutableFingerprintText));
    }

    private void NotifyAll()
    {
        OnPropertyChanged(nameof(ProcessStatusText));
        OnPropertyChanged(nameof(ProcessIdText));
        OnPropertyChanged(nameof(TelemetryStatusText));
        OnPropertyChanged(nameof(LastTelemetryText));
        OnPropertyChanged(nameof(CurrentLevelName));
        OnPropertyChanged(nameof(CurrentLevelCrcText));
        OnPropertyChanged(nameof(CurrentLevelRawText));
        OnPropertyChanged(nameof(HarryPositionText));
        OnPropertyChanged(nameof(CanReadLevelEntities));
        OnPropertyChanged(nameof(PlayerStateText));
        OnPropertyChanged(nameof(ActiveCharacterText));
        OnPropertyChanged(nameof(PositionWText));
        OnPropertyChanged(nameof(IdolCountText));
        OnPropertyChanged(nameof(GameInstallStatusText));
        OnPropertyChanged(nameof(GameExecutablePathText));
        OnPropertyChanged(nameof(GizmoBuildText));
        OnPropertyChanged(nameof(RuntimeSummaryText));
        OnPropertyChanged(nameof(CanResolveResourceCrcs));
    }

    private void NotifyRouteTrace()
    {
        OnPropertyChanged(nameof(IsRouteRecording));
        OnPropertyChanged(nameof(HasRouteTraceSamples));
        OnPropertyChanged(nameof(CanStartRouteRecording));
        OnPropertyChanged(nameof(CanStopRouteRecording));
        OnPropertyChanged(nameof(CanExportRouteTrace));
        OnPropertyChanged(nameof(CanLoadRouteTrace));
        OnPropertyChanged(nameof(RouteTraceSampleCountText));
        OnPropertyChanged(nameof(RouteTraceStatusText));
    }

    private void NotifyLoadedRoute()
    {
        OnPropertyChanged(nameof(HasLoadedRouteTrace));
        OnPropertyChanged(nameof(LoadedRouteTraceSummaryText));
        OnPropertyChanged(nameof(LoadedRouteVisitLines));
        NotifyRouteReplay();
    }

    private void NotifyRouteReplay()
    {
        OnPropertyChanged(nameof(IsRouteReplayPlaying));
        OnPropertyChanged(nameof(CanPlayRouteReplay));
        OnPropertyChanged(nameof(CanPauseRouteReplay));
        OnPropertyChanged(nameof(SelectedRouteVisitIndex));
        OnPropertyChanged(nameof(RouteReplayProgress));
        OnPropertyChanged(nameof(RouteReplayStatusText));
        OnPropertyChanged(nameof(RouteReplayTrack));
        OnPropertyChanged(nameof(CurrentRouteGhostPose));
        OnPropertyChanged(nameof(RouteReplayPositionText));
        OnPropertyChanged(nameof(RouteReplayTimeText));
    }

    private void NotifyMemoryWatch()
    {
        OnPropertyChanged(nameof(MemoryWatchSummaryText));
        OnPropertyChanged(nameof(MemoryWatchStatusText));
        OnPropertyChanged(nameof(MemoryWatchScannerText));
        OnPropertyChanged(nameof(MemoryWatchTargetText));
    }

    private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new(name));

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _routeReplayTimer.Stop();
        _game.PropertyChanged -= OnGamePropertyChanged;
        _game.CurrentLevelChanged -= OnCurrentLevelChanged;
        _game.RuntimeTelemetrySampled -= OnRuntimeTelemetrySampled;
        _memoryWatch.PropertyChanged -= OnMemoryWatchPropertyChanged;
        _memoryWatch.Processes.CollectionChanged -= OnProcessesChanged;
    }
}
