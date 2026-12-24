using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Gizmo86.Desktop.ViewModels;
using Microsoft.Win32.SafeHandles;

sealed class PrecisionSpeedrunSampler : IDisposable
{
    internal readonly record struct Sample(long Timestamp, bool Loading, uint World, bool Interrupted);
    internal sealed record WorldExit(uint World, long Timestamp);
    private readonly object gate = new();
    private readonly Queue<Sample> transitions = new();
    private readonly ManualResetEvent stop = new(false);
    private readonly Thread worker;
    private readonly PitfallFrameCounterReader frameCounterReader = new();
    private readonly StreamWriter? trace;
    private readonly object traceGate = new();
    private long previousTimestamp;
    private long previousRuntimeTraceTimestamp;
    private long lastTraceWrite;
    private long lastTraceFlush;
    private Sample? latest;
    private bool overflow;
    private WorldExit? worldExit;
    public WorldExit? LatestWorldExit => Volatile.Read(ref worldExit);

    public int ProcessId { get; }
    public string Executable { get; }
    public string TracePath { get; }
    public static string DefaultTracePath => GizmoUserDataPaths.NextFile("speedrun-precision-trace.csv");

    public PrecisionSpeedrunSampler(int processId, string executable)
    {
        ProcessId = processId;
        Executable = executable;
        string traceDirectory = Path.GetDirectoryName(DefaultTracePath)!;
        Directory.CreateDirectory(traceDirectory);
        TracePath = DefaultTracePath;
        trace = new StreamWriter(new FileStream(TracePath, FileMode.Append, FileAccess.Write,
            FileShare.Read, 16_384, FileOptions.SequentialScan));
        if (trace.BaseStream.Length == 0)
            trace.WriteLine("session_utc,pid,qpc,qpc_frequency,interval_ms,loading,world_crc,presented_frames,read_status");
        else
            trace.WriteLine("# columns_v2,session_utc,pid,qpc,qpc_frequency,interval_ms,loading,world_crc,presented_frames,read_status");
        trace.WriteLine($"# session,{DateTimeOffset.UtcNow:O},{processId},{Stopwatch.Frequency}");
        trace.Flush();
        worker = new Thread(Run) { IsBackground = true, Name = "Pitfall speedrun sampler" };
        worker.Start();
    }

    public void Drain(Action<Sample> observe)
    {
        Sample[] changes;
        Sample? tail;
        lock (gate)
        {
            changes = transitions.ToArray();
            transitions.Clear();
            tail = latest;
            if (overflow && tail is Sample retained) tail = retained with { Interrupted = true };
            overflow = false;
        }
        foreach (Sample change in changes) observe(change);
        if (tail is Sample sample && (changes.Length == 0 || changes[^1].Timestamp != sample.Timestamp))
            observe(sample);
    }

    public void TraceRuntimeTelemetry(uint? worldCrc, bool? loading)
    {
        long timestamp = Stopwatch.GetTimestamp();
        long intervalTicks = previousRuntimeTraceTimestamp == 0 ? 0 : timestamp - previousRuntimeTraceTimestamp;
        previousRuntimeTraceTimestamp = timestamp;
        try
        {
            lock (traceGate)
            {
                trace?.WriteLine(string.Join(',', DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    ProcessId.ToString(CultureInfo.InvariantCulture), timestamp.ToString(CultureInfo.InvariantCulture),
                    Stopwatch.Frequency.ToString(CultureInfo.InvariantCulture),
                    (intervalTicks * 1000.0 / Stopwatch.Frequency).ToString("F4", CultureInfo.InvariantCulture),
                    loading is bool loadingState ? loadingState ? "1" : "0" : "",
                    worldCrc is uint world ? world.ToString("X8", CultureInfo.InvariantCulture) : "", "", "runtime-telemetry"));
                if (lastTraceFlush == 0 || Stopwatch.GetElapsedTime(lastTraceFlush, timestamp) >= TimeSpan.FromMilliseconds(100))
                {
                    trace?.Flush();
                    lastTraceFlush = timestamp;
                }
            }
        }
        catch (IOException) { trace?.Dispose(); }
        catch (ObjectDisposedException) { }
    }

    private void Run()
    {
        using var timer = CreateWaitableTimerExW(IntPtr.Zero, null, 2, 0x00100002);
        long due = -10_000; // One millisecond, in relative 100 ns units.
        bool highResolution = !timer.IsInvalid &&
            SetWaitableTimer(timer, in due, 1, IntPtr.Zero, IntPtr.Zero, false);
        using var timerWait = highResolution ? new TimerWaitHandle(timer) : null;
        WaitHandle[]? waits = timerWait is null ? null : [stop, timerWait];
        long previousObservation = 0;
        PcAutosplitterState? previousState = null;
        uint previousWorld = 0;
        while (!stop.WaitOne(0))
        {
            PcAutosplitterState state = PcLaunchCheatService.ReadAutosplitterState(ProcessId, Executable, precision: true);
            long timestamp = Stopwatch.GetTimestamp();
            if (state.ZoneCrc is uint currentWorld && currentWorld != previousWorld)
            {
                Volatile.Write(ref worldExit, currentWorld == 0 && previousWorld != 0
                    ? new WorldExit(previousWorld, timestamp) : null);
                previousWorld = currentWorld;
            }
            long intervalTicks = previousTimestamp == 0 ? 0 : timestamp - previousTimestamp;
            previousTimestamp = timestamp;
            bool hasCompleteState = state.IsLoading.HasValue && state.ZoneCrc.HasValue;
            string readStatus = state.IsLoading is null
                ? state.ZoneCrc is null ? "loading-and-world-unavailable" : "loading-unavailable"
                : state.ZoneCrc is null ? "world-unavailable" : "complete";

            // Keep the full high-resolution trace when valid states are arriving,
            // but record a low-rate heartbeat when they are not. This makes a
            // missing memory read diagnosable without creating a huge file.
            bool writeTrace = hasCompleteState || state != previousState || lastTraceWrite == 0 ||
                Stopwatch.GetElapsedTime(lastTraceWrite, timestamp) >= TimeSpan.FromMilliseconds(100);
            previousState = state;
            if (writeTrace)
            {
                long? frames = frameCounterReader.TryRead(ProcessId, out long frameCount) ? frameCount : null;
                try
                {
                    lock (traceGate)
                    {
                        trace?.WriteLine(string.Join(',', DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                            ProcessId.ToString(CultureInfo.InvariantCulture), timestamp.ToString(CultureInfo.InvariantCulture),
                            Stopwatch.Frequency.ToString(CultureInfo.InvariantCulture),
                            (intervalTicks * 1000.0 / Stopwatch.Frequency).ToString("F4", CultureInfo.InvariantCulture),
                            state.IsLoading is bool loadingState ? loadingState ? "1" : "0" : "",
                            state.ZoneCrc is uint zone ? zone.ToString("X8", CultureInfo.InvariantCulture) : "",
                            frames?.ToString(CultureInfo.InvariantCulture) ?? "", readStatus));
                        lastTraceWrite = timestamp;
                        if (lastTraceFlush == 0 || Stopwatch.GetElapsedTime(lastTraceFlush, timestamp) >= TimeSpan.FromMilliseconds(100))
                        {
                            trace?.Flush();
                            lastTraceFlush = timestamp;
                        }
                    }
                }
                catch (IOException) { trace?.Dispose(); }
                catch (ObjectDisposedException) { }
            }

            if (state.IsLoading is bool loading && state.ZoneCrc is uint world)
            {
                bool interrupted = previousObservation != 0 &&
                    Stopwatch.GetElapsedTime(previousObservation, timestamp) > TimeSpan.FromMilliseconds(100);
                previousObservation = timestamp;
                var sample = new Sample(timestamp, loading, world, interrupted);
                lock (gate)
                {
                    if (latest is not Sample previous || previous.Loading != loading ||
                        previous.World != world || interrupted)
                    {
                        if (transitions.Count == 4096)
                        {
                            transitions.Clear();
                            overflow = true;
                        }
                        if (!overflow) transitions.Enqueue(sample);
                    }
                    latest = sample;
                }
            }
            if (waits is null ? stop.WaitOne(1) : WaitHandle.WaitAny(waits) == 0) break;
        }
    }

    public void Dispose()
    {
        stop.Set();
        worker.Join();
        trace?.Dispose();
        frameCounterReader.Dispose();
        stop.Dispose();
    }

    private sealed class TimerWaitHandle : WaitHandle
    {
        public TimerWaitHandle(SafeWaitHandle timer) =>
            SafeWaitHandle = new SafeWaitHandle(timer.DangerousGetHandle(), ownsHandle: false);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(IntPtr attributes, string? name, uint flags, uint access);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, in long dueTime, int period,
        IntPtr callback, IntPtr argument, [MarshalAs(UnmanagedType.Bool)] bool resume);
}
