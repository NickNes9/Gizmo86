using System.Diagnostics;
using System.IO.MemoryMappedFiles;

namespace Gizmo86.Desktop.ViewModels;

internal static partial class PcLaunchCheatService
{
    private const int KillAllChannelMagic = 0x474B4131;
    private const long KillAllChannelBytes = 28;
    private const long KillAllRequestSequenceOffset = 4;
    private const long KillAllCompletedSequenceOffset = 8;
    private const long KillAllStatusOffset = 12;
    private const long KillAllLevelCrcOffset = 16;
    private const long KillAllAffectedOffset = 20;
    private const long KillAllExpiresAtTickOffset = 24;

    internal static Task<string> RequestKillAllEnemiesAsync(int processId,
        string expectedExecutablePath, uint expectedLevelCrc, Action<int>? confirmedAffected = null) => Task.Run(async () =>
            await RequestKillAllEnemies(processId, expectedExecutablePath, expectedLevelCrc, confirmedAffected));

    private static async Task<string> RequestKillAllEnemies(int processId,
        string expectedExecutablePath, uint expectedLevelCrc, Action<int>? confirmedAffected)
    {
        if (!OperatingSystem.IsWindows() || expectedLevelCrc == 0)
            return "Kill all is available only during a supported PC gameplay level.";

        try
        {
            using Process process = Process.GetProcessById(processId);
            ProcessModule? module = process.MainModule;
            if (process.HasExited || module is null || module.BaseAddress.ToInt64() != 0x00400000 ||
                !string.Equals(Path.GetFullPath(module.FileName), Path.GetFullPath(expectedExecutablePath),
                    StringComparison.OrdinalIgnoreCase) || !HasConfirmedExecutableFile(module.FileName))
                return "The running game is not the supported PC executable.";

            PcRuntimeTelemetryResult live = await ReadRuntimeTelemetryAsync(processId, expectedExecutablePath);
            if (live.Telemetry?.CurrentLevelCrc != expectedLevelCrc)
                return "The game changed level. Refresh and retry in the level you intend to affect.";

            PcEnemyDeathSnapshot? snapshot = await ReadEnemyDeathSnapshotAsync(processId, expectedExecutablePath);
            if (snapshot is null || snapshot.LevelCrc != expectedLevelCrc)
                return "Could not safely verify the current level's enemy list.";
            string name = $@"Local\Gizmo86-KillAll-v1-{processId}";
            using MemoryMappedFile mapping = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.ReadWrite);
            using MemoryMappedViewAccessor view = mapping.CreateViewAccessor(0, KillAllChannelBytes,
                MemoryMappedFileAccess.ReadWrite);
            if (view.ReadInt32(0) != KillAllChannelMagic)
                return "The game helper returned an unsupported kill-command channel.";

            int previousSequence = view.ReadInt32(KillAllRequestSequenceOffset);
            int previousCompleted = view.ReadInt32(KillAllCompletedSequenceOffset);
            int previousStatus = view.ReadInt32(KillAllStatusOffset);
            if (previousStatus is 1 or 3 || previousSequence != previousCompleted && previousStatus != -4)
                return "A kill-all request is already queued or being applied.";

            int sequence = unchecked(previousSequence + 1);
            if (sequence <= 0) sequence = 1;
            view.Write(KillAllLevelCrcOffset, unchecked((int)expectedLevelCrc));
            view.Write(KillAllAffectedOffset, 0);
            view.Write(KillAllExpiresAtTickOffset, Environment.TickCount + 3_000);
            view.Write(KillAllRequestSequenceOffset, sequence);
            Thread.MemoryBarrier();
            view.Write(KillAllStatusOffset, 1); // Publish last: the native game-thread hook claims status 1.
            view.Flush();

            long deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 3;
            while (Stopwatch.GetTimestamp() < deadline)
            {
                int status = view.ReadInt32(KillAllStatusOffset);
                int completed = view.ReadInt32(KillAllCompletedSequenceOffset);
                if (completed == sequence)
                {
                    int affected = view.ReadInt32(KillAllAffectedOffset);
                    if (affected > 0 && (status is 2 or -5))
                    {
                        try { confirmedAffected?.Invoke(affected); }
                        catch (InvalidOperationException) { /* UI closed before its queued result could be posted. */ }
                    }
                    return status switch
                    {
                        2 when affected > 0 => $"Marked {affected:N0} recognized non-boss enemies dead and cleared their visibility in this level. This changes live game state only; it does not write the save file.",
                        2 => "No eligible non-boss enemies needed an update. They may already be dead or dying, or this level may contain no supported enemies.",
                        -2 => "The game changed level before the request ran; no enemies were affected.",
                        -3 => "This level has more live recognized enemies than the safe per-command limit; no enemies were affected.",
                        -4 => "The game did not process the request before its short safety window expired; no enemies were affected.",
                        -5 when affected > 0 => $"Pitfall marked {affected:N0} recognized enemies dead before stopping because an entity or level changed. Visibility cleanup may be incomplete; check the scene before retrying.",
                        -5 => "Pitfall stopped because an entity or level changed while applying the command; no enemy was confirmed dead. Check the scene before retrying.",
                        _ => "Pitfall refused the command after validating its live enemy list. No enemies were affected."
                    };
                }
                await Task.Delay(25);
            }

            int finalStatus = view.ReadInt32(KillAllStatusOffset);
            int finalCompleted = view.ReadInt32(KillAllCompletedSequenceOffset);
            if (finalStatus == 1 && finalCompleted != sequence)
                return "No game update handled the request. It will expire without acting; retry while gameplay is moving.";
            return "The request is still being handled by Pitfall. Wait a moment before trying again.";
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or
            System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or
            System.Security.SecurityException or NotSupportedException or OverflowException)
        {
            return $"Kill all is unavailable: {error.Message}";
        }
    }
}
