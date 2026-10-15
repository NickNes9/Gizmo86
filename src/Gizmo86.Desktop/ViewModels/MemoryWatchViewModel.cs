using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security;
using System.Text.Json;
using System.Xml;
using Avalonia.Threading;
using Gizmo86.Core.Memory;

namespace Gizmo86.Desktop.ViewModels;

public sealed record MemoryWatchProcessChoice(int ProcessId, string ProcessName, string ExecutablePath)
{
    public string DisplayName => $"{ProcessName} · PID {ProcessId} · {ExecutablePath}";
}

public sealed class MemoryChangeRow : INotifyPropertyChanged
{
    private string _beforeAfterText;
    private string _knownText;
    private string? _userLabel;
    private int _changeCount;
    private DateTimeOffset _lastChangedAt;

    internal MemoryChangeRow(MemoryWatchChange change, string? savedLabel, DateTimeOffset at)
    {
        Address = change.Address;
        ModuleRva = change.ModuleRva;
        _beforeAfterText = $"{change.BeforeHex}  →  {change.AfterHex}";
        _knownText = string.Join(", ", change.KnownNames);
        _userLabel = change.UserLabel ?? savedLabel;
        _changeCount = 1;
        _lastChangedAt = at;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ulong Address { get; }
    public uint? ModuleRva { get; }
    public string AddressText => ModuleRva is { } rva
        ? $"0x{Address:X8}  (module + 0x{rva:X})"
        : $"0x{Address:X8}";
    public string BeforeAfterText { get => _beforeAfterText; private set => Set(ref _beforeAfterText, value); }
    public string KnownText { get => _knownText; private set { if (Set(ref _knownText, value)) OnPropertyChanged(nameof(IsKnownOrNamed)); } }
    public string? UserLabel { get => _userLabel; internal set { if (Set(ref _userLabel, value)) OnPropertyChanged(nameof(IsKnownOrNamed)); } }
    public int ChangeCount { get => _changeCount; private set { if (Set(ref _changeCount, value)) { OnPropertyChanged(nameof(IsFrequent)); OnPropertyChanged(nameof(FrequencyText)); } } }
    public bool IsFrequent => ChangeCount >= 4;
    public bool IsKnownOrNamed => !string.IsNullOrWhiteSpace(KnownText) || !string.IsNullOrWhiteSpace(UserLabel);
    public DateTimeOffset LastChangedAt { get => _lastChangedAt; private set => Set(ref _lastChangedAt, value); }
    public string FrequencyText => IsFrequent ? $"Frequent · {ChangeCount}" : $"{ChangeCount} change(s)";

    internal void Update(MemoryWatchChange change, DateTimeOffset at)
    {
        BeforeAfterText = $"{change.BeforeHex}  →  {change.AfterHex}";
        if (change.KnownNames.Count > 0)
            KnownText = string.Join(", ", change.KnownNames);
        if (!string.IsNullOrWhiteSpace(change.UserLabel))
            UserLabel = change.UserLabel;
        ChangeCount++;
        LastChangedAt = at;
        OnPropertyChanged(nameof(FrequencyText));
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed record MemorySnapshotChangeRow(string AddressText, string BeforeAfterText, string KnownText, string? UserLabel);

/// <summary>UI state for the read-only process memory observer page.</summary>
public sealed class MemoryWatchViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly Dictionary<ulong, MemoryChangeRow> _rowsByAddress = [];
    private readonly Dictionary<string, string> _savedLabels;
    private readonly string _labelStorePath;
    private readonly string _snapshotRoot;
    private readonly string _legacySnapshotRoot;
    private readonly string _fallbackSnapshotRoot;
    private readonly DispatcherTimer _processMonitor = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly SemaphoreSlim _attachGate = new(1, 1);
    private readonly SemaphoreSlim _snapshotGate = new(1, 1);
    private CancellationTokenSource? _baselineCancellation;
    private CancellationTokenSource? _watchCancellation;
    private Task<ReadOnlyMemoryWatchSession>? _baselineTask;
    private Task? _watchTask;
    private ReadOnlyMemoryWatchSession? _session;
    private readonly Queue<MemoryWatchGizmoAction> _pendingGizmoActions = new();
    private KnownMemoryTableResult? _table;
    private MemoryWatchProcessChoice? _selectedProcess;
    private MemoryChangeRow? _selectedChange;
    private MemoryWatchSnapshot? _selectedSnapshotA;
    private MemoryWatchSnapshot? _selectedSnapshotB;
    private string _tablePath = string.Empty;
    private string _status = "Memory Watch is off. Turn it on before launching Pitfall to capture a launch snapshot.";
    private string _labelText = string.Empty;
    private string _snapshotLabelText = string.Empty;
    private string _snapshotStatus = "Turn on Memory Watch before launching Pitfall to capture its launch snapshot.";
    private string _comparisonSummary = "Choose two snapshots to compare.";
    private string _sessionDirectory = string.Empty;
    private bool _isStarting;
    private bool _isWatching;
    private bool _isPaused;
    private bool _isCapturingSnapshot;
    private bool _isComparingSnapshots;
    private bool _showFrequentChanges;
    private bool _monitoringEnabled;
    private bool _isClearingLogs;
    private bool _disposed;

    public MemoryWatchViewModel()
    {
        _labelStorePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Gizmo86", "memory-labels.json");
        string localDataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86");
        _legacySnapshotRoot = Path.Combine(localDataRoot, "MemoryWatch");
        _fallbackSnapshotRoot = Path.Combine(localDataRoot, "logs");
        _snapshotRoot = ResolveSnapshotRoot(_fallbackSnapshotRoot);
        _savedLabels = LoadLabels(_labelStorePath);
        LoadSavedSnapshots();
        string defaultTable = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads", "PitFall - The Lost Expedition.CT");
        if (File.Exists(defaultTable))
            LoadTable(defaultTable);
        _processMonitor.Tick += OnProcessMonitorTick;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<MemoryWatchProcessChoice> Processes { get; } = [];
    public ObservableCollection<MemoryChangeRow> Changes { get; } = [];
    public ObservableCollection<MemoryChangeRow> VisibleChanges { get; } = [];
    public ObservableCollection<MemoryWatchSnapshot> Snapshots { get; } = [];
    public ObservableCollection<MemorySnapshotChangeRow> SnapshotDifferences { get; } = [];
    public MemoryWatchProcessChoice? SelectedProcess { get => _selectedProcess; set => Set(ref _selectedProcess, value); }
    public MemoryChangeRow? SelectedChange
    {
        get => _selectedChange;
        set
        {
            if (!Set(ref _selectedChange, value)) return;
            OnPropertyChanged(nameof(SelectedAddressSummary));
            LabelText = value?.UserLabel ?? string.Empty;
        }
    }
    public string SelectedAddressSummary => SelectedChange is null
        ? "Select a changed address below to give it a name."
        : SelectedChange.AddressText;
    public string TablePath { get => _tablePath; set => Set(ref _tablePath, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string LabelText { get => _labelText; set => Set(ref _labelText, value); }
    public string SnapshotLabelText { get => _snapshotLabelText; set => Set(ref _snapshotLabelText, value); }
    public string SnapshotStatus { get => _snapshotStatus; private set => Set(ref _snapshotStatus, value); }
    public string ComparisonSummary { get => _comparisonSummary; private set => Set(ref _comparisonSummary, value); }
    public string SessionDirectory { get => _sessionDirectory; private set => Set(ref _sessionDirectory, value); }
    public bool RecordGizmoAction(MemoryWatchGizmoAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!MonitoringEnabled || _disposed ||
            (action.TargetProcessId is null && string.IsNullOrWhiteSpace(action.TargetPath)))
            return false;

        if (_session is { } session && session.IsTargetAlive && TargetsSession(action, session.ProcessInfo))
            return TryRecordGizmoAction(session, action);

        _pendingGizmoActions.Enqueue(action);
        return true;
    }

    public bool MonitoringEnabled
    {
        get => _monitoringEnabled;
        set
        {
            if (!Set(ref _monitoringEnabled, value)) return;
            OnPropertyChanged(nameof(MonitoringSummary));
            if (value)
                EnableMonitoring();
            else
                _ = DisableMonitoringAsync();
            NotifyState();
        }
    }
    public string MonitoringSummary => MonitoringEnabled
        ? "On — checking for Pitfall and taking a launch snapshot when detected."
        : "Off — process detection and memory reads are stopped; saved snapshots remain available.";
    public bool IsStarting { get => _isStarting; private set => Set(ref _isStarting, value); }
    public bool IsWatching { get => _isWatching; private set => Set(ref _isWatching, value); }
    public bool IsPaused { get => _isPaused; private set => Set(ref _isPaused, value); }
    public bool IsCapturingSnapshot { get => _isCapturingSnapshot; private set => Set(ref _isCapturingSnapshot, value); }
    public bool IsComparingSnapshots { get => _isComparingSnapshots; private set => Set(ref _isComparingSnapshots, value); }
    public bool IsClearingLogs { get => _isClearingLogs; private set => Set(ref _isClearingLogs, value); }
    public bool CanClearSavedLogs => !MonitoringEnabled && _session is null && !IsStarting && !IsWatching &&
                                     !IsPaused && !IsCapturingSnapshot && !IsComparingSnapshots && !IsClearingLogs;
    public MemoryWatchSnapshot? SelectedSnapshotA
    {
        get => _selectedSnapshotA;
        set { if (Set(ref _selectedSnapshotA, value)) OnPropertyChanged(nameof(CanCompareSnapshots)); }
    }
    public MemoryWatchSnapshot? SelectedSnapshotB
    {
        get => _selectedSnapshotB;
        set { if (Set(ref _selectedSnapshotB, value)) OnPropertyChanged(nameof(CanCompareSnapshots)); }
    }
    public bool CanStart => MonitoringEnabled && !IsStarting && !IsWatching && SelectedProcess is not null;
    public bool CanPause => MonitoringEnabled && IsWatching;
    public bool CanStop => MonitoringEnabled && (IsWatching || IsPaused);
    public bool CanCaptureSnapshot => MonitoringEnabled && !IsStarting && !IsCapturingSnapshot && SelectedProcess is not null;
    public bool CanCompareSnapshots => !IsComparingSnapshots && SelectedSnapshotA is not null &&
                                       SelectedSnapshotB is not null && SelectedSnapshotA != SelectedSnapshotB;
    public string ScanStateText => IsWatching ? "Running" : IsPaused ? "Paused" : "Stopped";
    public string StopLabel => "Stop scanner";
    public bool CanMark => MonitoringEnabled && _session is not null && SelectedChange is not null && !string.IsNullOrWhiteSpace(LabelText);
    public string TableSummary => _table is null
        ? "No Cheat Engine table loaded. You can still name addresses you discover."
        : $"{_table.Symbols.Count:N0} direct PC address labels loaded from {_table.SourceName}; {_table.SkippedPointerChains:N0} pointer chains need separate resolution.";
    public bool ShowFrequentChanges
    {
        get => _showFrequentChanges;
        set
        {
            if (!Set(ref _showFrequentChanges, value)) return;
            OnPropertyChanged(nameof(HideFrequentChanges));
            RebuildVisibleChanges();
        }
    }
    public bool HideFrequentChanges
    {
        get => !ShowFrequentChanges;
        set => ShowFrequentChanges = !value;
    }

    public void RefreshProcesses()
    {
        ThrowIfDisposed();
        if (!MonitoringEnabled)
        {
            Status = "Memory Watch is off. Turn it on to check for Pitfall.";
            return;
        }
        RefreshProcessList(updateStatus: true);
        if (Processes.Count == 1 && _session?.ProcessInfo.ProcessId != Processes[0].ProcessId)
            _ = AttachProcessAsync(Processes[0], automatic: true);
    }

    private void FlushPendingGizmoActions(ReadOnlyMemoryWatchSession session)
    {
        int pendingCount = _pendingGizmoActions.Count;
        for (int i = 0; i < pendingCount; i++)
        {
            MemoryWatchGizmoAction action = _pendingGizmoActions.Dequeue();
            if (TargetsSession(action, session.ProcessInfo))
                TryRecordGizmoAction(session, action);
            else
                _pendingGizmoActions.Enqueue(action);
        }
    }

    private bool TryRecordGizmoAction(ReadOnlyMemoryWatchSession session, MemoryWatchGizmoAction action)
    {
        try
        {
            return session.TryRecordGizmoAction(action);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                                      ObjectDisposedException or System.Text.Json.JsonException or NotSupportedException)
        {
            Status = $"Could not add a Gizmo action to the Memory Watch log: {error.Message}";
            return false;
        }
    }

    private static bool TargetsSession(MemoryWatchGizmoAction action, MemoryWatchProcessInfo process)
    {
        if (action.TargetProcessId is int targetProcessId && targetProcessId != process.ProcessId)
            return false;
        if (!string.IsNullOrWhiteSpace(action.TargetPath) &&
            !string.Equals(Path.GetFullPath(action.TargetPath), Path.GetFullPath(process.ExecutablePath),
                StringComparison.OrdinalIgnoreCase))
            return false;
        return action.TargetProcessId.HasValue || !string.IsNullOrWhiteSpace(action.TargetPath);
    }

    private void EnableMonitoring()
    {
        if (_disposed) return;
        Status = "Memory Watch enabled. Checking for Pitfall…";
        SnapshotStatus = "Waiting for Pitfall. A launch snapshot is captured automatically when the game is detected.";
        _processMonitor.Start();
        RefreshProcesses();
    }

    private async Task DisableMonitoringAsync()
    {
        _processMonitor.Stop();
        _baselineCancellation?.Cancel();
        await StopScannerLoopAsync();
        await _attachGate.WaitAsync();
        await _snapshotGate.WaitAsync();
        try
        {
            _session?.Dispose();
            _session = null;
            _pendingGizmoActions.Clear();
            IsPaused = false;
            Processes.Clear();
            SelectedProcess = null;
            SessionDirectory = string.Empty;
            Status = "Memory Watch is off. Process detection and memory reads have stopped; saved snapshots remain available.";
            SnapshotStatus = "Memory Watch is off. Turn it on before launching Pitfall to capture a launch snapshot.";
        }
        finally
        {
            _snapshotGate.Release();
            _attachGate.Release();
            NotifyState();
        }
    }

    private async void OnProcessMonitorTick(object? sender, EventArgs e)
    {
        if (_disposed || !MonitoringEnabled)
            return;

        try
        {
            RefreshProcessList(updateStatus: false);
            if (_session is not null && !_session.IsTargetAlive)
            {
                await StopScannerLoopAsync();
                FlushPendingGizmoActions(_session);
                _session.Dispose();
                _session = null;
                SessionDirectory = string.Empty;
                Status = "Pitfall closed. Saved snapshots are still available for comparison.";
                NotifyState();
            }

            if (_session is null && Processes.Count == 1)
                await AttachProcessAsync(Processes[0], automatic: true);
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or UnauthorizedAccessException or SecurityException)
        {
            Status = $"Could not check for Pitfall: {error.Message}";
        }
    }

    private void RefreshProcessList(bool updateStatus)
    {
        int? previousProcessId = SelectedProcess?.ProcessId;
        var found = new List<MemoryWatchProcessChoice>();
        foreach (Process process in Process.GetProcesses())
        {
            try
            {
                if (!process.ProcessName.Contains("pitfall", StringComparison.OrdinalIgnoreCase))
                    continue;
                string? path = process.MainModule?.FileName;
                if (path is not null)
                    found.Add(new MemoryWatchProcessChoice(process.Id, process.ProcessName, path));
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or NotSupportedException or SecurityException)
            {
                // A process may exit during enumeration or deny module-path inspection.
            }
            finally
            {
                process.Dispose();
            }
        }

        Processes.Clear();
        foreach (MemoryWatchProcessChoice choice in found.OrderBy(item => item.ProcessId))
            Processes.Add(choice);
        SelectedProcess = Processes.FirstOrDefault(item => item.ProcessId == previousProcessId) ?? Processes.FirstOrDefault();
        if (updateStatus)
            Status = Processes.Count == 0
                ? "Waiting for Pitfall. A launch snapshot will be captured automatically when the game is detected."
                : Processes.Count == 1
                    ? "Pitfall detected. Capturing its launch snapshot automatically."
                    : $"Found {Processes.Count:N0} Pitfall processes. Select the copy you want to observe.";
    }

    public void LoadTable(string path)
    {
        ThrowIfDisposed();
        try
        {
            _table = CheatEngineTableReader.Read(path);
            TablePath = Path.GetFullPath(path);
            OnPropertyChanged(nameof(TableSummary));
            Status = TableSummary;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or XmlException or InvalidDataException)
        {
            _table = null;
            TablePath = path;
            OnPropertyChanged(nameof(TableSummary));
            Status = $"Could not read the table: {error.Message}";
        }
    }

    public void SetStatusMessage(string message) => Status = message;

    public async Task StartAsync()
    {
        ThrowIfDisposed();
        if (!MonitoringEnabled)
        {
            Status = "Turn on Memory Watch before starting the scanner.";
            return;
        }
        if (SelectedProcess is null)
        {
            Status = "Select a running Pitfall process first.";
            return;
        }

        if (!await AttachProcessAsync(SelectedProcess, automatic: false) || _session is null || !MonitoringEnabled)
            return;

        await StopScannerLoopAsync();
        _watchCancellation?.Dispose();
        _watchCancellation = new CancellationTokenSource();
        CancellationToken cancellationToken = _watchCancellation.Token;
        IsPaused = false;
        IsWatching = true;
        Status = "Real-time scanner running. It reads the selected Pitfall process once per second.";
        NotifyState();
        _watchTask = Task.Run(() => WatchLoopAsync(cancellationToken));
    }

    public async Task PauseAsync()
    {
        if (!IsWatching)
            return;
        await StopScannerLoopAsync();
        IsPaused = _session is not null;
        Status = "Real-time scanner paused. The process remains attached, so manual snapshots are still available.";
        NotifyState();
    }

    public async Task StopAsync()
    {
        await StopScannerLoopAsync();
        IsPaused = false;
        Status = _session is null
            ? "Real-time scanner stopped. Saved snapshots remain available for comparison."
            : $"Real-time scanner stopped. The process remains attached for snapshots. Session: {SessionDirectory}";
        NotifyState();
    }

    private async Task<bool> AttachProcessAsync(MemoryWatchProcessChoice process, bool automatic)
    {
        if (!MonitoringEnabled || _disposed)
            return false;
        await _attachGate.WaitAsync();
        NotifyState();
        try
        {
            if (!MonitoringEnabled || _disposed)
                return false;
            if (_session is not null && _session.ProcessInfo.ProcessId == process.ProcessId && _session.IsTargetAlive)
                return true;

            await StopScannerLoopAsync();
            _session?.Dispose();
            _session = null;
            _rowsByAddress.Clear();
            Changes.Clear();
            VisibleChanges.Clear();
            SessionDirectory = string.Empty;
            IsStarting = true;
            IsPaused = false;
            NotifyState();

            IReadOnlyList<KnownMemorySymbol> symbols = _table?.Symbols ?? [];
            int processId = process.ProcessId;
            _baselineCancellation?.Dispose();
            _baselineCancellation = new CancellationTokenSource();
            CancellationToken baselineToken = _baselineCancellation.Token;
            _baselineTask = Task.Run(() => ReadOnlyMemoryWatchSession.Start(
                processId, _snapshotRoot, symbols,
                message => Dispatcher.UIThread.Post(() => Status = message),
                cancellationToken: baselineToken,
                baselineName: automatic ? "Launch snapshot" : "Attached baseline"));
            ReadOnlyMemoryWatchSession startedSession = await _baselineTask;
            _baselineTask = null;
            if (_disposed || !MonitoringEnabled)
            {
                startedSession.Dispose();
                return false;
            }

            _session = startedSession;
            FlushPendingGizmoActions(startedSession);
            ApplySavedLabels(startedSession);
            SessionDirectory = startedSession.Baseline.SessionDirectory;
            AddSnapshot(startedSession.BaselineSnapshot, resetSelection: true);
            string walkResult = startedSession.Baseline.AddressSpaceWalkCompleted
                ? "address-space walk complete"
                : $"address-space walk stopped at 0x{startedSession.Baseline.AddressSpaceWalkStoppedAt:X}";
            string symbolResult = $"{startedSession.KnownSymbols.Count:N0} known labels matched to this executable";
            if (startedSession.IgnoredSymbolModules.Count > 0)
                symbolResult += $"; ignored {startedSession.IgnoredSymbolModules.Count:N0} other-module/out-of-range group(s)";
            Status = $"Launch snapshot saved: {startedSession.Baseline.ReadableBytes:N0} readable bytes in {startedSession.Baseline.ReadableRegions:N0} regions; {startedSession.Baseline.UnreadableBytes:N0} bytes could not be read; {walkResult}; {symbolResult}. Session: {SessionDirectory}";
            SnapshotStatus = "Launch snapshot saved. Take more snapshots whenever you want to compare game states.";
            return true;
        }
        catch (OperationCanceledException) when (!MonitoringEnabled || _disposed)
        {
            _baselineTask = null;
            return false;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception or UnauthorizedAccessException or SecurityException or IOException or PlatformNotSupportedException or InvalidDataException)
        {
            _baselineTask = null;
            _session?.Dispose();
            _session = null;
            Status = $"Could not capture a launch snapshot: {error.Message}";
            SnapshotStatus = Status;
            return false;
        }
        finally
        {
            IsStarting = false;
            _baselineTask = null;
            _baselineCancellation?.Dispose();
            _baselineCancellation = null;
            _attachGate.Release();
            NotifyState();
        }
    }

    public async Task CaptureSnapshotAsync()
    {
        ThrowIfDisposed();
        if (!MonitoringEnabled)
        {
            SnapshotStatus = "Turn on Memory Watch before taking a snapshot.";
            return;
        }
        if (SelectedProcess is null)
        {
            SnapshotStatus = "Launch Pitfall before taking a snapshot.";
            return;
        }
        if (!await AttachProcessAsync(SelectedProcess, automatic: false) || _session is null || !MonitoringEnabled)
            return;

        ReadOnlyMemoryWatchSession session = _session;
        await _snapshotGate.WaitAsync();
        try
        {
            if (!MonitoringEnabled || !ReferenceEquals(_session, session))
                return;
            IsCapturingSnapshot = true;
            SnapshotStatus = "Capturing a full read-only memory snapshot…";
            NotifyState();
            MemoryWatchSnapshot snapshot = await Task.Run(() => session.CaptureSnapshot(SnapshotLabelText));
            AddSnapshot(snapshot);
            SnapshotLabelText = string.Empty;
            SnapshotStatus = $"Saved “{snapshot.Name}” at {snapshot.CapturedAt.ToLocalTime():HH:mm:ss}. {snapshot.ReadableBytes:N0} readable bytes captured.";
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception or IOException or UnauthorizedAccessException or SecurityException or InvalidDataException)
        {
            SnapshotStatus = $"Could not capture snapshot: {error.Message}";
        }
        finally
        {
            IsCapturingSnapshot = false;
            _snapshotGate.Release();
            NotifyState();
        }
    }

    public async Task CompareSnapshotsAsync()
    {
        if (!CanCompareSnapshots || SelectedSnapshotA is null || SelectedSnapshotB is null)
            return;

        MemoryWatchSnapshot before = SelectedSnapshotA;
        MemoryWatchSnapshot after = SelectedSnapshotB;
        IsComparingSnapshots = true;
        SnapshotDifferences.Clear();
        ComparisonSummary = "Comparing saved memory snapshots…";
        NotifyState();
        try
        {
            MemorySnapshotComparison comparison = await Task.Run(() => MemorySnapshotComparer.Compare(before, after));
            foreach (MemorySnapshotChange change in comparison.Changes)
            {
                uint? rva = change.Address >= after.ModuleBaseAddress &&
                            change.Address - after.ModuleBaseAddress < after.ModuleSizeBytes
                    ? (uint)(change.Address - after.ModuleBaseAddress)
                    : null;
                string known = rva is null ? string.Empty : string.Join(", ", (_table?.Symbols ?? [])
                    .Where(symbol => symbol.ModuleRva == rva &&
                                     Path.GetFileName(symbol.ModuleName).Equals(Path.GetFileName(after.ExecutablePath), StringComparison.OrdinalIgnoreCase))
                    .Select(symbol => symbol.Name)
                    .Distinct(StringComparer.OrdinalIgnoreCase));
                string key = LabelKey(after.ExecutableSha256, rva, change.Address);
                _savedLabels.TryGetValue(key, out string? label);
                string addressText = rva is { } moduleRva
                    ? $"0x{change.Address:X8}  (module + 0x{moduleRva:X})"
                    : $"0x{change.Address:X8}";
                SnapshotDifferences.Add(new MemorySnapshotChangeRow(addressText,
                    $"{change.BeforeHex}  →  {change.AfterHex}", known, label));
            }

            ComparisonSummary = $"Compared {comparison.ComparedBytes:N0} bytes · {comparison.ChangedCells:N0} changed cells · " +
                                $"{comparison.AddedBytes:N0} bytes newly readable · {comparison.RemovedBytes:N0} bytes no longer readable" +
                                (comparison.OmittedChangeDetails > 0 ? $" · {comparison.OmittedChangeDetails:N0} more changed cells omitted from the list" : string.Empty);
            if (before.ProcessId != after.ProcessId || !before.ExecutableSha256.Equals(after.ExecutableSha256, StringComparison.OrdinalIgnoreCase))
                ComparisonSummary += " · These snapshots are from different runs; relocated addresses may appear as additions/removals.";
            SnapshotStatus = ComparisonSummary;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            ComparisonSummary = $"Could not compare snapshots: {error.Message}";
            SnapshotStatus = ComparisonSummary;
        }
        finally
        {
            IsComparingSnapshots = false;
            NotifyState();
        }
    }

    private async Task StopScannerLoopAsync()
    {
        _watchCancellation?.Cancel();
        if (_watchTask is not null)
            await IgnoreFailureAsync(_watchTask);
        _watchTask = null;
        _watchCancellation?.Dispose();
        _watchCancellation = null;
        IsWatching = false;
    }

    private void AddSnapshot(MemoryWatchSnapshot snapshot, bool resetSelection = false)
    {
        if (Snapshots.Any(item => item.SnapshotFile.Equals(snapshot.SnapshotFile, StringComparison.OrdinalIgnoreCase)))
            return;
        int insertAt = 0;
        while (insertAt < Snapshots.Count && Snapshots[insertAt].CapturedAt > snapshot.CapturedAt)
            insertAt++;
        Snapshots.Insert(insertAt, snapshot);
        if (resetSelection)
        {
            SelectedSnapshotA = snapshot;
            SelectedSnapshotB = null;
        }
        else if (SelectedSnapshotA is null)
            SelectedSnapshotA = snapshot;
        if (!resetSelection && SelectedSnapshotB is null)
            SelectedSnapshotB = snapshot;
        else if (!resetSelection && SelectedSnapshotB?.SessionDirectory.Equals(snapshot.SessionDirectory, StringComparison.OrdinalIgnoreCase) == true &&
                 snapshot.CapturedAt > SelectedSnapshotB.CapturedAt)
            SelectedSnapshotB = snapshot;
    }

    private void LoadSavedSnapshots()
    {
        try
        {
            string[] roots = new[] { _snapshotRoot, _fallbackSnapshotRoot, _legacySnapshotRoot }
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(Directory.Exists)
                .ToArray();
            if (roots.Length == 0)
                return;
            var snapshots = new Dictionary<string, MemoryWatchSnapshot>(StringComparer.OrdinalIgnoreCase);
            foreach (string rootPath in roots)
            {
                foreach (string metadataPath in Directory.EnumerateFiles(rootPath, "*.snapshot.json", SearchOption.AllDirectories))
                {
                    try
                    {
                        MemoryWatchSnapshot? snapshot = JsonSerializer.Deserialize<MemoryWatchSnapshot>(File.ReadAllText(metadataPath));
                        if (snapshot is not null && File.Exists(snapshot.SnapshotFile))
                            snapshots[snapshot.SnapshotFile] = snapshot;
                    }
                    catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
                    {
                        // Ignore incomplete metadata and preserve the other saved snapshots.
                    }
                }

                foreach (string sessionPath in Directory.EnumerateFiles(rootPath, "session.json", SearchOption.AllDirectories))
                {
                    try
                    {
                        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(sessionPath));
                        JsonElement root = document.RootElement;
                        JsonElement process = Property(root, "process");
                        JsonElement baseline = Property(root, "baseline");
                        string snapshotPath = StringProperty(baseline, "SnapshotFile");
                        if (!File.Exists(snapshotPath) || snapshots.ContainsKey(snapshotPath))
                            continue;
                        string sessionDirectory = StringProperty(baseline, "SessionDirectory");
                        var snapshot = new MemoryWatchSnapshot("Launch snapshot", DateProperty(baseline, "CapturedAt"),
                            IntProperty(process, "ProcessId"), StringProperty(process, "ProcessName"),
                            StringProperty(process, "ExecutablePath"), StringProperty(process, "ExecutableSha256"),
                            UlongProperty(process, "ModuleBaseAddress"), UIntProperty(process, "ModuleSizeBytes"),
                            LongProperty(baseline, "ReadableBytes"), IntProperty(baseline, "ReadableRegions"),
                            LongProperty(baseline, "UnreadableBytes"), IntProperty(baseline, "UnreadableBlocks"),
                            sessionDirectory, snapshotPath, Path.Combine(sessionDirectory, "baseline.snapshot.json"));
                        snapshots[snapshotPath] = snapshot;
                    }
                    catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException or FormatException)
                    {
                        // Older sessions without complete metadata are unavailable for comparison.
                    }
                }
            }

            foreach (MemoryWatchSnapshot snapshot in snapshots.Values.OrderByDescending(item => item.CapturedAt))
                Snapshots.Add(snapshot);
            if (Snapshots.Count > 0)
            {
                MemoryWatchSnapshot latest = Snapshots[0];
                MemoryWatchSnapshot[] latestSession = Snapshots
                    .Where(snapshot => snapshot.SessionDirectory.Equals(latest.SessionDirectory, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(snapshot => snapshot.CapturedAt)
                    .ToArray();
                SelectedSnapshotA = latestSession[^1];
                if (latestSession.Length > 1)
                    SelectedSnapshotB = latestSession[0];
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            SnapshotStatus = $"Could not load saved snapshots: {error.Message}";
        }
    }

    public async Task ClearSavedLogsAsync()
    {
        if (!CanClearSavedLogs)
            return;

        IsClearingLogs = true;
        SnapshotStatus = "Removing saved Memory Watch sessions…";
        try
        {
            (int removed, int failed) = await Task.Run(() => DeleteManagedLogSessions(
                [_snapshotRoot, _fallbackSnapshotRoot, _legacySnapshotRoot]));

            Snapshots.Clear();
            SnapshotDifferences.Clear();
            SelectedSnapshotA = null;
            SelectedSnapshotB = null;
            ComparisonSummary = "Choose two snapshots to compare.";
            LoadSavedSnapshots();

            SnapshotStatus = failed == 0
                ? $"Cleared {removed:N0} saved Memory Watch session(s)."
                : $"Cleared {removed:N0} session(s); {failed:N0} could not be removed. Any remaining snapshots are still listed.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            SnapshotStatus = $"Could not clear saved Memory Watch logs: {error.Message}";
        }
        finally
        {
            IsClearingLogs = false;
            NotifyState();
        }
    }

    private static (int Removed, int Failed) DeleteManagedLogSessions(IEnumerable<string> roots)
    {
        int removed = 0;
        int failed = 0;
        foreach (string root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(root))
                continue;

            try
            {
                foreach (string sessionDirectory in Directory.EnumerateDirectories(root, "*", SearchOption.TopDirectoryOnly))
                {
                    try
                    {
                        bool isMemoryWatchSession =
                            File.Exists(Path.Combine(sessionDirectory, "session.json")) ||
                            File.Exists(Path.Combine(sessionDirectory, "events.jsonl")) ||
                            File.Exists(Path.Combine(sessionDirectory, "baseline.memory.gz")) ||
                            Directory.EnumerateFiles(sessionDirectory, "*.memory.gz", SearchOption.TopDirectoryOnly).Any() ||
                            Directory.EnumerateFiles(sessionDirectory, "*.snapshot.json", SearchOption.TopDirectoryOnly).Any();
                        if (!isMemoryWatchSession)
                            continue;

                        Directory.Delete(sessionDirectory, recursive: true);
                        removed++;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
                    {
                        failed++;
                    }
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
            {
                failed++;
            }
        }

        return (removed, failed);
    }

    private static string ResolveSnapshotRoot(string fallbackRoot)
    {
        string appDirectory = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        string packageDirectory = Path.GetFileName(appDirectory).Equals("Data", StringComparison.OrdinalIgnoreCase)
            ? Directory.GetParent(appDirectory)?.FullName ?? appDirectory
            : appDirectory;
        string portableRoot = Path.Combine(packageDirectory, "logs");
        try
        {
            Directory.CreateDirectory(portableRoot);
            return portableRoot;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            Directory.CreateDirectory(fallbackRoot);
            return fallbackRoot;
        }
    }

    private static JsonElement Property(JsonElement element, string name) =>
        element.EnumerateObject().First(property => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;

    private static string StringProperty(JsonElement element, string name) => Property(element, name).GetString() ?? string.Empty;
    private static int IntProperty(JsonElement element, string name) => Property(element, name).GetInt32();
    private static long LongProperty(JsonElement element, string name) => Property(element, name).GetInt64();
    private static uint UIntProperty(JsonElement element, string name) => Property(element, name).GetUInt32();
    private static ulong UlongProperty(JsonElement element, string name) => Property(element, name).GetUInt64();
    private static DateTimeOffset DateProperty(JsonElement element, string name) => Property(element, name).GetDateTimeOffset();

    public void MarkSelectedAddress()
    {
        if (_session is null || SelectedChange is null)
        {
            Status = "Select a changed address while the game is attached.";
            return;
        }

        string label = LabelText.Trim();
        if (label.Length == 0)
        {
            Status = "Enter a short name for the selected memory address.";
            return;
        }

        _session.SetUserLabel(SelectedChange.Address, label);
        string key = LabelKey(_session.ProcessInfo.ExecutableSha256, SelectedChange.ModuleRva, SelectedChange.Address);
        _savedLabels[key] = label;
        try
        {
            SaveLabels(_labelStorePath, _savedLabels);
            SelectedChange.UserLabel = label;
            Status = $"Named {SelectedChange.AddressText} as “{label}”. The name is saved for this executable fingerprint.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            SelectedChange.UserLabel = label;
            Status = $"Named {SelectedChange.AddressText} for this session, but could not save the label for next time: {error.Message}";
        }
        OnPropertyChanged(nameof(CanMark));
    }

    private async Task WatchLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            ReadOnlyMemoryWatchSession? session = _session;
            if (session is null)
                return;
            try
            {
                MemoryWatchScan scan = await Task.Run(session.CaptureChanges, cancellationToken);
                Dispatcher.UIThread.Post(() => ApplyScan(scan));
                await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or IOException)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    Status = $"Watching stopped: {error.Message}";
                    _watchCancellation?.Cancel();
                    IsWatching = false;
                    NotifyState();
                });
                return;
            }
        }
    }

    private void ApplyScan(MemoryWatchScan scan)
    {
        foreach (MemoryWatchChange change in scan.Changes)
        {
            if (_rowsByAddress.TryGetValue(change.Address, out MemoryChangeRow? row))
            {
                row.Update(change, scan.CapturedAt);
                if (ShouldShow(row))
                    MoveToFront(row);
                else
                    VisibleChanges.Remove(row);
                continue;
            }

            string? savedLabel = _session is null ? null : _savedLabels.GetValueOrDefault(
                LabelKey(_session.ProcessInfo.ExecutableSha256, change.ModuleRva, change.Address));
            row = new MemoryChangeRow(change, savedLabel, scan.CapturedAt);
            row.PropertyChanged += OnRowChanged;
            _rowsByAddress[change.Address] = row;
            Changes.Add(row);
            if (ShouldShow(row))
                VisibleChanges.Insert(0, row);
        }

        // Keep the live panel responsive on very active render pages. The full number of changes and
        // the capped-detail count are still recorded in the session journal.
        while (Changes.Count > 2500)
        {
            MemoryChangeRow oldest = Changes.OrderBy(item => item.LastChangedAt).First();
            Changes.Remove(oldest);
            VisibleChanges.Remove(oldest);
            _rowsByAddress.Remove(oldest.Address);
        }

        Status = $"Real-time scan · {scan.BytesRead:N0} bytes scanned in {scan.Duration.TotalMilliseconds:N0} ms · " +
                 $"{scan.ChangedWords:N0} changed cells, {scan.OmittedChangeDetails:N0} details omitted by the per-scan cap · " +
                 $"{scan.UnreadableBytes:N0} bytes temporarily unreadable. Session: {SessionDirectory}";
        OnPropertyChanged(nameof(CanMark));
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not MemoryChangeRow row || e.PropertyName is not (nameof(MemoryChangeRow.IsFrequent) or
            nameof(MemoryChangeRow.ChangeCount) or nameof(MemoryChangeRow.UserLabel) or nameof(MemoryChangeRow.KnownText)))
            return;
        if (ShouldShow(row))
            MoveToFront(row);
        else
            VisibleChanges.Remove(row);
    }

    private void MoveToFront(MemoryChangeRow row)
    {
        int index = VisibleChanges.IndexOf(row);
        if (index < 0)
            VisibleChanges.Insert(0, row);
        else if (index > 0)
            VisibleChanges.Move(index, 0);
    }

    private void RebuildVisibleChanges()
    {
        VisibleChanges.Clear();
        foreach (MemoryChangeRow row in Changes.OrderByDescending(item => item.LastChangedAt))
            if (ShouldShow(row))
                VisibleChanges.Add(row);
    }

    private bool ShouldShow(MemoryChangeRow row) => ShowFrequentChanges || !row.IsFrequent || row.IsKnownOrNamed;

    private static string LabelKey(string fingerprint, uint? moduleRva, ulong address) =>
        moduleRva is { } rva ? $"{fingerprint}:module+{rva:X8}" : $"{fingerprint}:address:{address:X16}";

    private void ApplySavedLabels(ReadOnlyMemoryWatchSession session)
    {
        string modulePrefix = session.ProcessInfo.ExecutableSha256 + ":module+";
        string addressPrefix = session.ProcessInfo.ExecutableSha256 + ":address:";
        foreach ((string key, string label) in _savedLabels)
        {
            if (key.StartsWith(modulePrefix, StringComparison.OrdinalIgnoreCase) &&
                uint.TryParse(key.AsSpan(modulePrefix.Length), System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out uint rva))
                session.SetUserLabel(session.ProcessInfo.ModuleBaseAddress + rva, label);
            else if (key.StartsWith(addressPrefix, StringComparison.OrdinalIgnoreCase) &&
                     ulong.TryParse(key.AsSpan(addressPrefix.Length), System.Globalization.NumberStyles.HexNumber,
                         System.Globalization.CultureInfo.InvariantCulture, out ulong address))
                session.SetUserLabel(address, label);
        }
    }

    private static Dictionary<string, string> LoadLabels(string path)
    {
        try
        {
            if (!File.Exists(path)) return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ??
                   new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static void SaveLabels(string path, Dictionary<string, string> labels)
    {
        string? directory = Path.GetDirectoryName(path);
        if (directory is null) return;
        Directory.CreateDirectory(directory);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(labels, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, true);
    }

    private static async Task IgnoreFailureAsync(Task task)
    {
        try { await task; }
        catch (Exception) { }
    }

    private void NotifyState()
    {
        OnPropertyChanged(nameof(MonitoringSummary));
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanPause));
        OnPropertyChanged(nameof(CanStop));
        OnPropertyChanged(nameof(CanCaptureSnapshot));
        OnPropertyChanged(nameof(CanCompareSnapshots));
        OnPropertyChanged(nameof(CanClearSavedLogs));
        OnPropertyChanged(nameof(CanMark));
        OnPropertyChanged(nameof(ScanStateText));
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        if (name is nameof(MonitoringEnabled) or nameof(SelectedProcess) or nameof(IsStarting) or nameof(IsWatching))
            OnPropertyChanged(nameof(CanStart));
        if (name is nameof(MonitoringEnabled) or nameof(IsWatching))
            OnPropertyChanged(nameof(CanPause));
        if (name is nameof(MonitoringEnabled) or nameof(IsWatching) or nameof(IsPaused))
            OnPropertyChanged(nameof(CanStop));
        if (name is nameof(MonitoringEnabled) or nameof(IsStarting) or nameof(IsCapturingSnapshot) or nameof(SelectedProcess))
            OnPropertyChanged(nameof(CanCaptureSnapshot));
        if (name == nameof(IsComparingSnapshots))
            OnPropertyChanged(nameof(CanCompareSnapshots));
        if (name is nameof(MonitoringEnabled) or nameof(IsStarting) or nameof(IsWatching) or nameof(IsPaused) or
            nameof(IsCapturingSnapshot) or nameof(IsComparingSnapshots) or nameof(IsClearingLogs))
            OnPropertyChanged(nameof(CanClearSavedLogs));
        if (name is nameof(IsWatching) or nameof(IsPaused))
            OnPropertyChanged(nameof(ScanStateText));
        if (name is nameof(MonitoringEnabled) or nameof(SelectedChange) or nameof(LabelText))
            OnPropertyChanged(nameof(CanMark));
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _processMonitor.Stop();
        _processMonitor.Tick -= OnProcessMonitorTick;
        _baselineCancellation?.Cancel();
        _watchCancellation?.Cancel();
        if (_baselineTask is not null)
        {
            try { _baselineTask.GetAwaiter().GetResult().Dispose(); }
            catch (Exception) { }
        }
        try { _watchTask?.GetAwaiter().GetResult(); }
        catch (Exception) { }
        _session?.Dispose();
        _pendingGizmoActions.Clear();
        _baselineCancellation?.Dispose();
        _watchCancellation?.Dispose();
        _session = null;
    }
}
