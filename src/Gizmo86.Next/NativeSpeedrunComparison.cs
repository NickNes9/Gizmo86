using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Text;
using Gizmo86.Desktop.ViewModels;

// Session-only comparison. Arrival, player update, and transition phase
// retain the game thread's timestamps even when the UI is slow to refresh.
sealed class NativeSpeedrunComparison : IDisposable
{
    private const int Capacity = 128;
    private const int RecordSize = 32;
    private readonly StringBuilder report = new();
    private readonly Clock gameTime = new();
    private MemoryMappedFile? mapping;
    private MemoryMappedViewAccessor? view;
    private int? process;
    private int sequence;
    private long retryAfter;
    private long regularStart;
    private long regularTicks;
    private long requestAt, arrivalAt, playerAt;
    private long lastBookEdge;
    private uint world;
    private bool awaitingWorld, lostEvents, leftForMenu, bookPaused, bookOption;
    public bool RoundUpToMilliseconds { get; set; }

    public void Poll(int? pid, long regularTotal, bool pauseInBook, long bookEdge)
    {
        long now = Stopwatch.GetTimestamp();
        if (process != pid)
        {
            if (process is not null)
            {
                regularTicks = Math.Max(0, regularTotal - regularStart);
                Drain(now);
                CloseVisit(Stopwatch.GetTimestamp());
                Dispose();
            }
            process = pid;
            if (pid is null) return;
            report.Clear();
            report.AppendLine($"Native timing comparison · PID {pid}");
            sequence = 0;
            retryAfter = 0;
            regularStart = regularTotal;
            regularTicks = 0;
            gameTime.Reset();
            world = 0;
            requestAt = arrivalAt = playerAt = 0;
            lastBookEdge = 0;
            awaitingWorld = lostEvents = leftForMenu = bookPaused = bookOption = false;
        }
        if (pid is not int target || lostEvents) return;
        regularTicks = Math.Max(0, regularTotal - regularStart);
        if (view is null && now >= retryAfter)
        {
            retryAfter = now + Stopwatch.Frequency / 4;
            try
            {
                mapping = MemoryMappedFile.OpenExisting($"Local\\Gizmo86-Pitfall-Timing-v2-{target}",
                    MemoryMappedFileRights.Read);
                view = mapping.CreateViewAccessor(0, Capacity * RecordSize, MemoryMappedFileAccess.Read);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Dispose();
            }
        }
        Drain(now);
        if (bookEdge != lastBookEdge || bookOption != pauseInBook)
        {
            now = Stopwatch.GetTimestamp();
            long boundary = bookOption == pauseInBook ? bookEdge >> 1 : now;
            lastBookEdge = bookEdge;
            bookOption = pauseInBook;
            bool open = pauseInBook && (bookEdge & 1) != 0;
            if (bookPaused == open) return;
            bookPaused = open;
            if (world == 0) return;
            boundary = Math.Clamp(boundary, arrivalAt, now);
            report.AppendLine($"Book menu {(open ? "opened" : "closed")} · QPC {boundary}");
            if (open) gameTime.Stop(boundary);
            else if (!gameTime.Running) gameTime.Resume(boundary);
        }
    }

    public void ObserveMenu(int pid, bool inFrontEnd, uint? playableWorld, bool? loading,
        PrecisionSpeedrunSampler.WorldExit? exit)
    {
        if (pid != process || lostEvents) return;
        long now = Stopwatch.GetTimestamp();
        Drain(now);
        bool matchingExit = exit is { } observed && observed.World == world &&
            observed.Timestamp >= arrivalAt && observed.Timestamp <= now;
        bool worldStillMissing = world != 0 && playableWorld is not > 0 && matchingExit &&
            Stopwatch.GetElapsedTime(exit!.Timestamp, now) >= TimeSpan.FromMilliseconds(150);
        if (inFrontEnd || worldStillMissing)
        {
            if (world == 0) return;
            long boundary = matchingExit ? exit!.Timestamp : now;
            string reason = inFrontEnd ? "Returned to menu" : "Active zone lost while gameplay telemetry was unavailable";
            report.AppendLine($"{reason} · QPC {boundary}");
            CloseVisit(boundary);
            ResetArrival();
            awaitingWorld = leftForMenu = true;
            return;
        }
        if (!leftForMenu || world != 0 || loading == true || playableWorld is not > 0) return;
        // A save can reuse the same world identity. The guarded player telemetry
        // provides a fallback when there was no fresh native registration event.
        report.AppendLine($"Save gameplay observed by telemetry · QPC {now}");
        Observe(3, now, playableWorld.Value, 0, 0);
    }

    private void Drain(long now)
    {
        if (view is null || lostEvents) return;
        for (int read = 0; read < Capacity; read++)
        {
            int expected = sequence + 1;
            long offset = ((expected - 1) % Capacity) * RecordSize;
            int published = view.ReadInt32(offset);
            if (published < expected) return;
            if (published > expected)
            {
                Stop(now);
                lostEvents = true;
                report.AppendLine("Native event history overflowed. Restart Pitfall for another comparison.");
                return;
            }
            int kind = view.ReadInt32(offset + 4);
            long timestamp = view.ReadInt64(offset + 8);
            uint key = view.ReadUInt32(offset + 16);
            uint detail = view.ReadUInt32(offset + 20);
            int request = view.ReadInt32(offset + 24);
            Thread.MemoryBarrier();
            if (view.ReadInt32(offset) != published) return;
            sequence = expected;
            Observe(kind, timestamp, key, detail, request);
        }
    }

    private void Observe(int kind, long at, uint key, uint detail, int request)
    {
        switch (kind)
        {
            case 1: // Native load routine
                CloseVisit(at);
                requestAt = at;
                ResetArrival();
                awaitingWorld = true;
                report.AppendLine($"Load {request} → {PcLevelNames.Resolve(detail)} · QPC {at}");
                break;
            case 2: // World owner phase
                report.AppendLine($"Transition phase {detail} · QPC {at}");
                break;
            case 3: // Registered world observed on update
            case 9: // Active-world pointer store, bounded by two QPC readings
                if (world != 0) CloseVisit(at);
                ResetArrival();
                world = key;
                arrivalAt = at;
                awaitingWorld = false;
                leftForMenu = false;
                string loadTime = requestAt == 0 ? "" : $" · {FormatInterval(requestAt, at)} from load";
                requestAt = 0;
                string source = kind == 9
                    ? $"world commit · QPC before {at - detail} · after {at} · window {FormatWindow(detail)}"
                    : $"world update observation · QPC {at}";
                report.AppendLine($"{PcLevelNames.Resolve(key)} active · {source}{loadTime}");
                if (!bookPaused) gameTime.Resume(at);
                report.AppendLine($"In game · QPC {at} · zone registered");
                break;
            case 4: // World released, including a return to the menu
                CloseVisit(at);
                ResetArrival();
                break;
            case 5 when !awaitingWorld && key != 0 && key == world && playerAt == 0:
                playerAt = at;
                report.AppendLine($"First player update · QPC {at} · {FormatInterval(arrivalAt, at)} after arrival");
                break;
            case 6 when key != 0 && key == world && playerAt != 0:
                report.AppendLine($"First observed XY movement · QPC {at} · {FormatInterval(playerAt, at)} after player update");
                break;
            case 7 when key != 0 && key == world:
                report.AppendLine($"Camera · QPC {at} · follow={(detail & 1) != 0} widescreen={(detail & 2) != 0} override={(detail & 4) != 0}");
                break;
            case 8 when key != 0 && key == world:
                report.AppendLine($"Jump request edge · QPC {at} · player state {detail}");
                break;
        }
    }

    private void ResetArrival()
    {
        world = 0;
        arrivalAt = playerAt = 0;
    }

    private void CloseVisit(long at)
    {
        if (world != 0 && gameTime.HasVisit)
            report.AppendLine($"{PcLevelNames.Resolve(world)} split · {gameTime.Visit(at)}");
        Stop(at);
        gameTime.ClearVisit();
    }

    private void Stop(long at)
    {
        gameTime.Stop(at);
    }

    private const long NanosecondsPerSecond = 1_000_000_000;
    private static Int128 ToNanoseconds(long ticks, long frequency) =>
        (Int128)ticks * NanosecondsPerSecond / frequency;
    private static string FormatSeconds(long ticks, long frequency)
    {
        Int128 nanoseconds = ToNanoseconds(ticks, frequency);
        return $"{nanoseconds / NanosecondsPerSecond}.{nanoseconds % NanosecondsPerSecond:D9} s";
    }
    private static string FormatDisplaySeconds(long ticks)
    {
        Int128 tenthsOfMicroseconds = (Int128)ticks * TimeSpan.TicksPerSecond / Stopwatch.Frequency;
        return $"{tenthsOfMicroseconds / TimeSpan.TicksPerSecond}.{tenthsOfMicroseconds % TimeSpan.TicksPerSecond:D7} s";
    }
    private static string FormatInterval(long from, long to) =>
        $"{ToNanoseconds(to - from, Stopwatch.Frequency):N0} ns";
    private static string FormatWindow(uint ticks) => ticks == 0
        ? "0 ticks (same QPC tick)"
        : $"{ToNanoseconds(ticks, Stopwatch.Frequency):N0} ns ({ticks} QPC ticks)";
    private static string FormatCeilingMilliseconds(long ticks)
    {
        long frequency = Stopwatch.Frequency;
        Int128 millis = ((Int128)ticks * 1000 + frequency - 1) / frequency;
        return $"{millis / 1000}.{millis % 1000:D3} s";
    }
    public string Status => FormatStatus(gameTime.TotalTicks);
    private string FormatStatus(long ticks)
    {
        if (lostEvents) return "Event history overflowed";
        if (sequence == 0) return "Waiting for native timing events";
        string state = process is null ? "Game closed" : world != 0 && bookPaused
            ? "Paused in book menu" : gameTime.Running ? "In game" : "Loading";
        string elapsed = RoundUpToMilliseconds
            ? FormatCeilingMilliseconds(ticks)
            : FormatDisplaySeconds(ticks);
        return $"{state} · {elapsed}";
    }
    public string Report
    {
        get
        {
            long ticks = gameTime.TotalTicks;
            return $"{FormatStatus(ticks)}{Environment.NewLine}" +
                $"Native timer unrounded {FormatSeconds(ticks, Stopwatch.Frequency)}{Environment.NewLine}" +
                $"Regular timer added {FormatSeconds(regularTicks, TimeSpan.TicksPerSecond)}{Environment.NewLine}" +
                $"QPC frequency {Stopwatch.Frequency:N0} Hz · nominal tick {NanosecondsPerSecond / (decimal)Stopwatch.Frequency:G6} ns{Environment.NewLine}" +
                report;
        }
    }

    public void Dispose()
    {
        view?.Dispose();
        view = null;
        mapping?.Dispose();
        mapping = null;
    }

    private sealed class Clock
    {
        private long start, elapsed, visitElapsed;
        public bool Running => start != 0;
        public bool HasVisit => Running || visitElapsed > 0;
        public void Resume(long stamp) => start = stamp;
        public void Reset() => start = elapsed = visitElapsed = 0;
        public void ClearVisit() => visitElapsed = 0;
        public void Stop(long at)
        {
            if (!Running) return;
            long delta = Math.Max(0, at - start);
            elapsed += delta;
            visitElapsed += delta;
            start = 0;
        }
        public string Visit(long at) =>
            FormatSeconds(visitElapsed + (Running ? Math.Max(0, at - start) : 0), Stopwatch.Frequency);
        public long TotalTicks =>
            elapsed + (Running ? Math.Max(0, Stopwatch.GetTimestamp() - start) : 0);
    }
}
