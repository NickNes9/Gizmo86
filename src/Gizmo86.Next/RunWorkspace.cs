using System.Diagnostics;
using System.Security.Cryptography;
using Gizmo86.Core.Gameplay;
using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    const int RouteInterval = 100;
    readonly HealthChangeTracker healthChanges = new();
    readonly PlayerStateEventTracker playerStateChanges = new();
    readonly Dictionary<string, bool> enemyDeathBaseline = new(StringComparer.Ordinal);
    GameplayEventLedger runLedger = new();
    Guid runId = Guid.Empty;
    DateTimeOffset runStart;
    uint? activeLevel;
    int visit;
    bool healthAvailable, playerStateAvailable, enemyDeathAvailable, enemyDeathScanInFlight;
    long lastEnemyDeathScanTimestamp;
    RouteRecording? recording;
    PlayerRouteTraceDocument? savedRoute;
    Action? displayGhost;
    string observationStorageWarning = "";
    static string ObservationPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Gizmo86.Next", "last-statistics.json");

    sealed record RouteRecording(int Pid, string Fingerprint, long Start, DateTimeOffset StartUtc,
        List<PlayerRouteTraceSample> Samples);

    void ResetRun(int? pid)
    {
        if (recording is not null && recording.Pid != pid) StopRoute();
        if (processId is not null && processId != pid) SaveObservations();
        ResetObservationBaseline();
        activeLevel = null;
        visit = 0;
        lastEnemyDeathScanTimestamp = 0;
        enemyDeathBaseline.Clear();
        if (pid is null) return;
        runLedger = new();
        runId = Guid.NewGuid();
        runStart = DateTimeOffset.UtcNow;
        healthAvailable = playerStateAvailable = enemyDeathAvailable = false;
    }

    void SaveObservations()
    {
        if (runId == Guid.Empty || (!healthAvailable && !playerStateAvailable && !enemyDeathAvailable)) return;
        try
        {
            GameplayEventRunStore.Save(ObservationPath, runId, runStart, runLedger);
            observationStorageWarning = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        { observationStorageWarning = error.Message; }
    }

    void RestoreObservations()
    {
        try
        {
            if (!File.Exists(ObservationPath)) return;
            var retained = GameplayEventRunStore.Load(ObservationPath);
            runId = retained.RunId;
            runStart = retained.StartedAtUtc;
            runLedger = retained.Ledger;
            // SnapshotCounters intentionally includes every known kind, even when its total is
            // zero. Availability must reflect observations that were actually captured.
            var kinds = runLedger.SnapshotObservations().Select(observation => observation.Kind).ToHashSet();
            healthAvailable = kinds.Contains(GameplayEventKind.HealthLost) || kinds.Contains(GameplayEventKind.HealthRestored);
            playerStateAvailable = kinds.Contains(GameplayEventKind.JumpTakeoff) ||
                kinds.Contains(GameplayEventKind.PunchCommitted) || kinds.Contains(GameplayEventKind.PlayerHitReaction);
            enemyDeathAvailable = kinds.Contains(GameplayEventKind.EnemyDefeated);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        { observationStorageWarning = error.Message; }
    }

    void ResetObservationBaseline()
    {
        healthChanges.ResetBaseline();
        playerStateChanges.ResetBaseline();
        enemyDeathBaseline.Clear();
    }

    void ObserveRun(PcRuntimeTelemetrySnapshot? current)
    {
        if (current is null || current.CurrentLevelCrc == 0)
        {
            ResetObservationBaseline();
            return;
        }
        if (activeLevel != current.CurrentLevelCrc)
        {
            activeLevel = current.CurrentLevelCrc;
            visit++;
            enemyDeathBaseline.Clear();
            enemyDeathAvailable = false;
        }
        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (recording is { } capture && capture.Pid == processId &&
            float.IsFinite(current.HarryX) && float.IsFinite(current.HarryY) && float.IsFinite(current.HarryZ))
        {
            capture.Samples.Add(new(capture.Samples.Count + 1, Stopwatch.GetTimestamp() - capture.Start, null,
                now, current.CurrentLevelCrc, PcLevelNames.Resolve(current.CurrentLevelCrc), visit,
                current.ActiveCharacter, current.HarryX, current.HarryY, current.HarryZ,
                current.RotationEulerX, current.RotationEulerY, current.RotationEulerZ));
            if (capture.Samples.Count >= 100_000) StopRoute();
        }
        if (changingCheats)
        {
            ResetObservationBaseline();
            return;
        }
        string id = runId.ToString("N");
        if (current.Health is { Maximum: >= 1 and <= 10 } hp && hp.Current >= 0 && hp.Current <= hp.Maximum)
        {
            healthAvailable = true;
            if (healthChanges.Observe(id, current.CurrentLevel, visit, hp.Current, hp.Maximum, now) is { } change)
                runLedger.TryRecord(change);
        }
        else healthChanges.ResetBaseline();
        if (current.PlayerStateIndex is not null || current.PlayerStateName is not null)
        {
            playerStateAvailable = true;
            foreach (GameplayEventObservation observation in playerStateChanges.Observe(id, current.CurrentLevel, visit,
                current.ActiveCharacter, current.PlayerStateIndex, current.PlayerStateName, now))
                runLedger.TryRecord(observation);
        }
        else playerStateChanges.ResetBaseline();
    }

    void StartEnemyDeathSample(int pid, string executablePath, uint levelCrc)
    {
        if (levelCrc == 0 || changingCheats || enemyDeathScanInFlight) return;
        long now = Stopwatch.GetTimestamp();
        if (lastEnemyDeathScanTimestamp != 0 &&
            Stopwatch.GetElapsedTime(lastEnemyDeathScanTimestamp, now) < TimeSpan.FromMilliseconds(500)) return;

        lastEnemyDeathScanTimestamp = now;
        enemyDeathScanInFlight = true;
        _ = CompleteEnemyDeathSampleAsync(pid, executablePath, levelCrc, runId, visit);
    }

    async Task CompleteEnemyDeathSampleAsync(int pid, string executablePath, uint requestedLevelCrc,
        Guid requestedRunId, int requestedVisit)
    {
        try
        {
            PcEnemyDeathSnapshot? snapshot = await PcLaunchCheatService.ReadEnemyDeathSnapshotAsync(pid, executablePath);
            if (IsDisposed || processId != pid || runId != requestedRunId || activeLevel != requestedLevelCrc ||
                visit != requestedVisit || changingCheats) return;
            if (snapshot is null || snapshot.LevelCrc != requestedLevelCrc)
            {
                enemyDeathAvailable = false;
                enemyDeathBaseline.Clear();
                return;
            }

            var nextBaseline = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (PcEnemyDeathObservation enemy in snapshot.Enemies)
            {
                string key = $"{snapshot.LevelCrc:X8}:{enemy.EntityId:X8}";
                if (enemyDeathBaseline.TryGetValue(key, out bool wasDead) && !wasDead && enemy.IsDead)
                {
                    runLedger.TryRecord(new(
                        ObservationId: $"enemy-dead:{requestedRunId:N}:{requestedLevelCrc:X8}:{requestedVisit}:{enemy.EntityId:X8}",
                        Kind: GameplayEventKind.EnemyDefeated,
                        LevelArchiveId: PcLevelNames.Resolve(snapshot.LevelCrc),
                        LevelVisit: requestedVisit,
                        ObservedAtUtc: DateTimeOffset.UtcNow,
                        GameFrame: null,
                        SubjectId: $"{enemy.EnemyType}:{enemy.EntityId:X8}"));
                }
                nextBaseline[key] = enemy.IsDead;
            }

            enemyDeathBaseline.Clear();
            foreach ((string key, bool dead) in nextBaseline) enemyDeathBaseline[key] = dead;
            enemyDeathAvailable = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            if (IsDisposed || processId != pid || runId != requestedRunId || activeLevel != requestedLevelCrc ||
                visit != requestedVisit) return;
            enemyDeathAvailable = false;
            enemyDeathBaseline.Clear();
        }
        finally
        {
            enemyDeathScanInFlight = false;
            if (!IsDisposed) DisplayStatistics();
        }
    }

    void OpenStatistics(TableLayoutPanel table)
    {
        Row(table, "Capture");
        Row(table, "Jumps observed");
        Row(table, "Punch / strike sequences");
        Row(table, "Hits taken (observed reactions)");
        Row(table, "Enemy defeats observed");
        Row(table, "Health restored (sampled)");
        Row(table, "Export status");
        if (observationStorageWarning.Length > 0) Set("Export status", observationStorageWarning);
        table.Controls.Add(ButtonFor("Export CSV", () =>
        {
            if (runId == Guid.Empty) { Set("Export status", "No session to export."); return; }
            using var picker = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "Gizmo86-observations.csv" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(picker.FileName, GameplayEventCsvExporter.Build(
                    new GameplayEventRun(runId, runStart, DateTimeOffset.UtcNow, runLedger)));
                Set("Export status", "Observations exported.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Set("Export status", error.Message); }
        }, Dips(135)), 1, table.RowCount++);
        DisplayStatistics();
    }

    void DisplayStatistics()
    {
        var counters = runLedger.SnapshotCounters().ToDictionary(counter => counter.Kind);
        Set("Capture", processId is null ? runId == Guid.Empty ? "Waiting for Pitfall." : "Last connected session." :
            "Sampling player actions, health changes, and enemy defeats.");
        Set("Jumps observed", ShowCount(playerStateAvailable, GameplayEventKind.JumpTakeoff));
        Set("Punch / strike sequences", ShowCount(playerStateAvailable, GameplayEventKind.PunchCommitted));
        Set("Hits taken (observed reactions)", ShowCount(playerStateAvailable, GameplayEventKind.PlayerHitReaction));
        Set("Enemy defeats observed", ShowCount(enemyDeathAvailable, GameplayEventKind.EnemyDefeated));
        Set("Health restored (sampled)", ShowQuantity(healthAvailable, GameplayEventKind.HealthRestored));
        string ShowCount(bool available, GameplayEventKind kind)
        {
            if (!available) return "Waiting for a valid sample";
            var counter = counters.GetValueOrDefault(kind);
            return $"{counter?.Total ?? 0:N0}";
        }
        string ShowQuantity(bool available, GameplayEventKind kind)
        {
            if (!available) return "Waiting for a valid sample";
            var counter = counters.GetValueOrDefault(kind);
            return $"{counter?.QuantityTotal ?? 0:N0} HP";
        }
    }

    void StopRoute()
    {
        if (recording is not { } capture) return;
        recording = null;
        pulse.Interval = processId is null ? 750 : RouteInterval;
        if (capture.Samples.Count > 0)
            savedRoute = new(3, capture.StartUtc, DateTimeOffset.UtcNow, Stopwatch.Frequency,
                capture.Fingerprint, RouteInterval, capture.Samples.ToArray());
        displayGhost?.Invoke();
    }

    void OpenGhost(TableLayoutPanel table)
    {
        Row(table, "Route");
        Row(table, "File status");
        var visits = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(252), AccessibleName = "Level visit" };
        var seek = new TrackBar { Minimum = 0, Maximum = 1000, TickStyle = TickStyle.None,
            Width = Dips(280), AccessibleName = "Playback position" };
        var plot = new Panel { Dock = DockStyle.Top, Height = Dips(286), BackColor = PanelColor, AccessibleName = "Recorded XZ route" };
        var player = new System.Windows.Forms.Timer { Interval = 33 };
        var clock = new Stopwatch();
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        PlayerRouteTraceDocument? showed = null;
        PlayerRouteTracePlayback? playback = null;
        PlayerRouteTraceVisit? selectedVisit = null;
        PointF[] points = [];
        RectangleF bounds = RectangleF.Empty;
        double playStart = 0;
        bool preparingRecord = false;
        var record = ButtonFor("Record", async () =>
        {
            if (recording is not null || preparingRecord) return;
            if (install?.IsPlausible != true || processId is not int pid)
            { Set("File status", "Load into Pitfall first."); return; }
            preparingRecord = true;
            string path = Path.Combine(install.GameDirectory, GameInstallLocation.ExecutableName);
            try
            {
                string hash = await Task.Run(() =>
                {
                    using var stream = File.OpenRead(path);
                    return Convert.ToHexString(SHA256.HashData(stream));
                });
                if (table.IsDisposed || processId != pid) return;
                player.Stop();
                recording = new(pid, hash, Stopwatch.GetTimestamp(), DateTimeOffset.UtcNow, []);
                pulse.Interval = RouteInterval;
                displayGhost?.Invoke();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { if (!table.IsDisposed) Set("File status", error.Message); }
            finally { preparingRecord = false; }
        }, Dips(90));
        var stop = ButtonFor("Stop", StopRoute, Dips(82));
        var save = ButtonFor("Save", async () =>
        {
            if (savedRoute is not { } document) return;
            using var picker = new SaveFileDialog { Filter = "Gizmo86 route (*.json)|*.json", FileName = "Gizmo86-route.json" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                byte[] data = await Task.Run(() => PlayerRouteTraceJsonCodec.Serialize(document));
                await File.WriteAllBytesAsync(picker.FileName, data);
                Set("File status", "Route saved.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { Set("File status", error.Message); }
        }, Dips(82));
        var load = ButtonFor("Load", async () =>
        {
            using var picker = new OpenFileDialog { Filter = "Gizmo86 route (*.json)|*.json" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var document = await Task.Run(() =>
                {
                    if (new FileInfo(picker.FileName).Length > PlayerRouteTraceJsonCodec.MaximumDocumentBytes)
                        throw new InvalidDataException("Route file is too large.");
                    return PlayerRouteTraceJsonCodec.Deserialize(File.ReadAllBytes(picker.FileName));
                });
                if (recording is not null) return;
                savedRoute = document;
                displayGhost?.Invoke();
                if (!table.IsDisposed) Set("File status", "Route loaded.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            { if (!table.IsDisposed) Set("File status", error.Message); }
        }, Dips(82));
        var play = ButtonFor("Play / pause", () =>
        {
            if (player.Enabled) { player.Stop(); return; }
            if (selectedVisit is not { DurationStopwatchTicks: > 0 }) return;
            if (seek.Value == seek.Maximum) seek.Value = 0;
            playStart = seek.Value;
            clock.Restart();
            player.Start();
        }, Dips(125));
        actions.Controls.AddRange([record, stop, save, load, play]);
        Wide(actions);
        Wide(visits);
        Wide(seek);
        Wide(plot);
        Row(table, "Playback");
        player.Tick += (_, _) =>
        {
            if (selectedVisit is not { DurationStopwatchTicks: > 0 } track || showed is null)
            { player.Stop(); return; }
            double elapsed = clock.Elapsed.TotalSeconds * showed.StopwatchFrequency / track.DurationStopwatchTicks;
            seek.Value = Math.Clamp((int)(playStart + elapsed * seek.Maximum), 0, seek.Maximum);
            if (seek.Value == seek.Maximum) player.Stop();
        };
        seek.Scroll += (_, _) => player.Stop();
        seek.ValueChanged += (_, _) => UpdatePose();
        visits.SelectedIndexChanged += (_, _) =>
        {
            player.Stop();
            selectedVisit = visits.SelectedIndex < 0 ? null : playback?.Visits[visits.SelectedIndex];
            points = selectedVisit is { } track && showed is not null
                ? showed.Samples.Where(sample => sample.LevelCrc == track.LevelCrc && sample.VisitNumber == track.VisitNumber)
                    .OrderBy(sample => sample.ElapsedStopwatchTicks).Select(sample => new PointF(sample.X, sample.Z)).ToArray()
                : [];
            bounds = points.Length == 0 ? RectangleF.Empty :
                RectangleF.FromLTRB(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
            const int maxPlotPoints = 4096;
            if (points.Length > maxPlotPoints)
                points = Enumerable.Range(0, maxPlotPoints)
                    .Select(index => points[(int)((long)index * (points.Length - 1) / (maxPlotPoints - 1))])
                    .ToArray();
            seek.Value = 0;
            UpdatePose();
        };
        plot.Resize += (_, _) => plot.Invalidate();
        plot.Paint += (_, e) =>
        {
            if (points.Length == 0) return;
            float pad = Dips(18);
            float scale = Math.Min(Math.Max(1, plot.Width - 2 * pad) / Math.Max(1, bounds.Width),
                Math.Max(1, plot.Height - 2 * pad) / Math.Max(1, bounds.Height));
            PointF Project(PointF point) => new(plot.Width / 2f + (point.X - bounds.Left - bounds.Width / 2) * scale,
                plot.Height / 2f - (point.Y - bounds.Top - bounds.Height / 2) * scale);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var path = new Pen(Muted, 1.5f);
            if (points.Length > 1) e.Graphics.DrawLines(path, points.Select(Project).ToArray());
            if (!TryPose(out var pose)) return;
            PointF marker = Project(new(pose.X, pose.Z));
            using var brush = new SolidBrush(Accent);
            e.Graphics.FillEllipse(brush, marker.X - 4, marker.Y - 4, 8, 8);
        };
        displayGhost = () =>
        {
            record.Enabled = recording is null && processId is not null;
            stop.Enabled = recording is not null;
            save.Enabled = savedRoute is not null && recording is null;
            load.Enabled = recording is null;
            if (!ReferenceEquals(showed, savedRoute))
            {
                showed = savedRoute;
                playback = showed is null ? null : new(showed);
                visits.Items.Clear();
                if (playback is not null)
                    visits.Items.AddRange(playback.Visits.Select(track => (object)$"{track.LevelName} - visit {track.VisitNumber}").ToArray());
                if (visits.Items.Count > 0) visits.SelectedIndex = 0;
            }
            Set("Route", recording is { } live ? $"Recording: {live.Samples.Count:N0} samples" :
                showed is { } document ? $"{document.Samples.Count:N0} samples" : "Record or load a route.");
        };
        table.Disposed += (_, _) => { player.Dispose(); displayGhost = null; };
        displayGhost();

        void Wide(Control control)
        {
            table.Controls.Add(control, 0, table.RowCount++);
            table.SetColumnSpan(control, 2);
        }
        bool TryPose(out PlayerRouteGhostPose pose)
        {
            pose = default;
            return selectedVisit is { } track && playback is not null &&
                playback.TrySample(track.LevelCrc, track.VisitNumber,
                    (long)(track.DurationStopwatchTicks * ((double)seek.Value / seek.Maximum)), out pose);
        }
        void UpdatePose()
        {
            if (TryPose(out var pose) && showed is not null)
                Set("Playback", $"{TimeSpan.FromSeconds((double)pose.VisitElapsedStopwatchTicks / showed.StopwatchFrequency):hh\\:mm\\:ss\\.fff}   X {pose.X:0.00}   Y {pose.Y:0.00}   Z {pose.Z:0.00}");
            else Set("Playback", "-");
            plot.Invalidate();
        }
    }
}
