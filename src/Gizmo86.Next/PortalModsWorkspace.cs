using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using Gizmo86.Core.Mods;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    sealed record ActivePortal(string Name, LevelPortalDefinition Definition, PositionPortalTrigger Trigger, ManualLevelRoute Route);
    sealed record PortalSession(int Pid, DateTime StartTime, string Executable, Guid Id, ActivePortal[] Portals);
    PortalSession? portalSession;
    bool portalDispatching;
    long lastPortalSample;
    long nextPortalDiagnostic;

    static ActivePortal ResolvePortal(string path, LevelPortalDefinition definition)
    {

        var arrival = ManualLevelRoute.All.FirstOrDefault(route =>
            route.Destination == definition.DestinationLevel &&
            route.Selector == definition.EntranceSelector &&
            route.CanUseFrom(definition.SourceLevel) &&
            ManualLevelRoute.All.Any(entry => entry.Destination == definition.SourceLevel));
        if (arrival is null)
            throw new InvalidDataException("Portal uses a level or entrance outside Gizmo's supported route table: " + Path.GetFileName(path));
        return new(Path.GetFileNameWithoutExtension(path), definition, definition.MakeTrigger(), arrival);
    }

    void ResetPortalSession(int? pid)
    {
        if (portalSession is { } session && session.Pid != pid)
        {
            ClosePortalVisual();
            portalSession = null;
            portalDispatching = false;
            lastPortalSample = 0;
        }
    }

    void PollPortalMods(int pid, string executable, PcRuntimeTelemetryResult state)
    {
        if (portalSession is not { } session || session.Pid != pid ||
            !string.Equals(session.Executable, executable, StringComparison.OrdinalIgnoreCase) ||
            portalDispatching) return;

        PublishPortalVisual(session);
        long now = Stopwatch.GetTimestamp();
        bool gap = lastPortalSample != 0 && Stopwatch.GetElapsedTime(lastPortalSample, now) > TimeSpan.FromSeconds(3);
        lastPortalSample = now;
        var telemetry = state.Telemetry;
        var invalid = new PositionPortalTrigger.Sample(session.Id, 0, 0, null, true, float.NaN, float.NaN, float.NaN);
        var sample = telemetry is not null && state.Success && !state.InFrontEnd && state.IsLoading != true
            ? new PositionPortalTrigger.Sample(session.Id, telemetry.CurrentLevelCrc, state.MapWorldCrc, false, false,
                telemetry.HarryX, telemetry.HarryY, telemetry.HarryZ)
            : invalid;
        if (gap)
            foreach (var portal in session.Portals) portal.Trigger.Observe(invalid);
        foreach (var portal in session.Portals)
        {
            if (telemetry?.CurrentLevelCrc == portal.Definition.SourceLevel && now >= nextPortalDiagnostic)
            {
                double dx = telemetry.HarryX - portal.Definition.X, dy = telemetry.HarryY - portal.Definition.Y,
                    dz = telemetry.HarryZ - portal.Definition.Z;
                if (dx * dx + dy * dy <= 100)
                {
                    nextPortalDiagnostic = now + Stopwatch.Frequency;
                    LogPitfallEvent($"Portal sample {portal.Name} · distance {Math.Sqrt(dx*dx+dy*dy+dz*dz):0.00} · dz {dz:0.00} · loading {state.IsLoading?.ToString() ?? "unknown"} · world {state.MapWorldCrc:X8} · guarded {state.Success} · gap {gap}");
                }
            }
            if (!portal.Trigger.Observe(sample)) continue;
            // Highest row wins when portals fire on the same sample. Disarm
            // other detectors so they require a new observed crossing.
            foreach (var other in session.Portals)
                if (!ReferenceEquals(other, portal)) other.Trigger.Observe(invalid);
            PublishPortalVisual(session);
            portalDispatching = true;
            _ = DispatchPortalAsync(session, portal, sample.Level);
            break;
        }
    }

    const int PortalVisualMagic = 0x475A5056;
    const int PortalVisualLimit = 16;
    const int PortalVisualHeaderSize = 16;
    const int PortalVisualRowSize = 20;
    MemoryMappedViewAccessor? portalVisualView;
    int? portalVisualPid;
    long nextPortalVisualProbe;

    void ClosePortalVisual()
    {
        if (portalVisualView is { } view)
        {
            try { view.Write(12, 0); }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            view.Dispose();
        }
        portalVisualView = null;
        portalVisualPid = null;
        nextPortalVisualProbe = 0;
    }

    void PublishPortalVisual(PortalSession session)
    {
        if (portalVisualPid != session.Pid)
        {
            ClosePortalVisual();
            portalVisualPid = session.Pid;
        }
        try
        {
            if (portalVisualView is null)
            {
                long now = Stopwatch.GetTimestamp();
                if (now < nextPortalVisualProbe) return;
                nextPortalVisualProbe = now + Stopwatch.Frequency;
                using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-PortalVisual-v1-{session.Pid}",
                    MemoryMappedFileRights.ReadWrite);
                portalVisualView = map.CreateViewAccessor(0,
                    PortalVisualHeaderSize + PortalVisualLimit * PortalVisualRowSize, MemoryMappedFileAccess.ReadWrite);
            }
            var view = portalVisualView;
            if (view.ReadInt32(0) != PortalVisualMagic) return;
            var rows = session.Portals.Where(p => !p.Trigger.HasFired).Take(PortalVisualLimit).ToArray();
            int sequence = unchecked((view.ReadInt32(4) + 1) | 1);
            view.Write(4, sequence);
            Thread.MemoryBarrier();
            view.Write(8, Environment.TickCount);
            view.Write(12, rows.Length);
            for (int i = 0; i < rows.Length; i++)
            {
                var portal = rows[i].Definition;
                int offset = PortalVisualHeaderSize + i * PortalVisualRowSize;
                view.Write(offset, portal.SourceLevel);
                view.Write(offset + 4, portal.X);
                view.Write(offset + 8, portal.Y);
                view.Write(offset + 12, portal.Z);
                view.Write(offset + 16, portal.Radius);
            }
            Thread.MemoryBarrier();
            view.Write(4, unchecked(sequence + 1));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            portalVisualView?.Dispose();
            portalVisualView = null;
            nextPortalVisualProbe = Stopwatch.GetTimestamp() + Stopwatch.Frequency;
        }
    }

    IReadOnlyList<PortalMapMarker> PortalMarkers(uint source) =>
        portalSession?.Portals.Where(p => !p.Trigger.HasFired && p.Definition.SourceLevel == source)
            .Select(p => new PortalMapMarker(new(p.Definition.X,p.Definition.Y), p.Definition.Radius,
                PcLevelNames.Resolve(p.Definition.DestinationLevel))).ToArray() ?? [];

    async Task DispatchPortalAsync(PortalSession session, ActivePortal portal, uint source)
    {
        bool arrived = false;
        try
        {
            using var game = Process.GetProcessById(session.Pid);
            if (game.HasExited || game.StartTime.ToUniversalTime() != session.StartTime ||
                processId != session.Pid || mapFrontEnd || wasGameLoading ||
                mapWorldCrc != source || !IsExpectedProcess(session.Pid, session.Executable))
            {
                LogPitfallEvent($"Portal {portal.Name} · dispatch blocked by session/level guard");
                return;
            }
            string destination = PcLevelNames.Resolve(portal.Route.Destination);
            LogPitfallEvent($"Portal {portal.Name} · {PcLevelNames.Resolve(source)} to {destination} · practice");
            string result = await RequestManualLevelAsync(session.Pid, session.Executable, source, portal.Route, destination);
            arrived = mapWorldCrc == portal.Route.Destination || telemetrySnapshot?.CurrentLevelCrc == portal.Route.Destination;
            if (!IsDisposed) LogPitfallEvent($"Portal {portal.Name} · {result}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            if (!IsDisposed) LogPitfallEvent($"Portal {portal.Name} · {error.Message}");
        }
        finally
        {
            if (ReferenceEquals(portalSession, session))
            {
                if (!arrived) portal.Trigger.RetryAfterFailedDispatch();
                portalDispatching = false;
                lastPortalSample = 0;
            }
        }
    }
}
