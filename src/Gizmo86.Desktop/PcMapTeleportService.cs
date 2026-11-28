using System.Diagnostics;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Numerics;
using Gizmo86.Core.Assets;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Desktop.ViewModels;

internal static class PcMapTeleportService
{
    internal static Task<string> TeleportToPinAsync(int processId, string expectedExecutablePath,
        string expectedShimPath, uint expectedLevelCrc, uint entityId, PcPlacementKind kind,
        Vector3 mapPosition) =>
        Task.Run(() => TeleportToPin(processId, expectedExecutablePath, expectedShimPath,
            expectedLevelCrc, entityId, kind, mapPosition));

    private static async Task<string> TeleportToPin(int processId, string executablePath,
        string shimPath, uint levelCrc, uint entityId, PcPlacementKind kind, Vector3 mapPosition)
    {
        if (!OperatingSystem.IsWindows() || levelCrc == 0 || entityId == 0 ||
            kind is not (PcPlacementKind.Explorer or PcPlacementKind.Shaman or PcPlacementKind.Idol or PcPlacementKind.GoldIdol) ||
            !float.IsFinite(mapPosition.X) || !float.IsFinite(mapPosition.Y) || !float.IsFinite(mapPosition.Z) ||
            MathF.Abs(mapPosition.X) > 100_000f || MathF.Abs(mapPosition.Y) > 100_000f || MathF.Abs(mapPosition.Z) > 99_992f)
            return "Choose a valid Explorer, Shaman, or placed Idol pin in the current level.";

        string? request = null, temporary = null, result = null;
        try
        {
            using Process process = Process.GetProcessById(processId);
            ProcessModule? module = process.MainModule;
            if (process.HasExited || module is null ||
                module.BaseAddress.ToInt64() != 0x00400000 ||
                !string.Equals(Path.GetFullPath(module.FileName), Path.GetFullPath(executablePath),
                    StringComparison.OrdinalIgnoreCase))
                return "The running game does not match the selected installation.";

            using (FileStream executable = new(module.FileName, FileMode.Open, FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            {
                string hash = Convert.ToHexString(SHA256.HashData(executable));
                if (!PcLaunchCheatService.IsConfirmedExecutableHash(hash))
                    return "This Pitfall executable is not approved for live map teleporting.";
            }

            if (!PcLaunchCheatService.TryVerifyLiveCharacterHelper(process, executablePath, shimPath,
                    out string? helperError))
                return $"Teleport request not sent: {helperError}.";

            PcRuntimeTelemetryResult telemetry =
                await PcLaunchCheatService.ReadRuntimeTelemetryAsync(processId, executablePath);
            if (telemetry.Telemetry?.CurrentLevelCrc != levelCrc)
                return "The game changed level. Select a pin from the current Local Map.";

            var target = await PcLaunchCheatService.FindLevelEntityAsync(processId, executablePath,
                levelCrc, entityId, kind);
            if (!target.Success || target.Details is not PcLevelEntityObservation entity ||
                entity.InstanceAddress is not { Length: 10 } instanceText ||
                !uint.TryParse(instanceText.AsSpan(2), System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out uint instanceAddress))
                return target.Message;
            bool npc = kind is PcPlacementKind.Explorer or PcPlacementKind.Shaman;
            if (npc && entity.LiveCharacterPosition is null)
                return "The live NPC transform could not be verified; no teleport was requested.";

            Guid id = Guid.NewGuid();
            string folder = Path.GetDirectoryName(Path.GetFullPath(executablePath))!;
            string stem = $"gizmo86-map-teleport-{processId}-{id:N}";
            request = Path.Combine(folder, stem + ".request");
            temporary = request + ".tmp";
            result = Path.Combine(folder, stem + ".result");
            foreach (string path in new[] { request, temporary, result, result + ".tmp" })
                OwnedDisplayPreparation.EnsureOrdinaryPath(path);

            long created = process.StartTime.ToUniversalTime().ToFileTimeUtc();
            long expires = DateTime.UtcNow.AddSeconds(6).ToFileTimeUtc();
            char kindCode = kind switch
            {
                PcPlacementKind.Explorer => 'E',
                PcPlacementKind.Shaman => 'S',
                PcPlacementKind.Idol => 'I',
                _ => 'G'
            };
            string[] fields =
            {
                npc ? "GIZMO86MAPTP1" : "GIZMO86MAPTP2", id.ToString("N"), created.ToString("X16"), expires.ToString("X16"),
                levelCrc.ToString("X8"), entityId.ToString("X8"), instanceAddress.ToString("X8"),
                kindCode.ToString()
            };
            if (!npc)
                fields = [.. fields,
                    BitConverter.SingleToUInt32Bits(mapPosition.X).ToString("X8"),
                    BitConverter.SingleToUInt32Bits(mapPosition.Y).ToString("X8"),
                    BitConverter.SingleToUInt32Bits(mapPosition.Z).ToString("X8")];
            string packet = string.Join("\n", fields) + "\n";
            byte[] bytes = System.Text.Encoding.ASCII.GetBytes(packet);
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await output.WriteAsync(bytes);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, request);

            DateTime deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline && !process.HasExited)
            {
                if (File.Exists(result))
                {
                    string[] lines = await File.ReadAllLinesAsync(result);
                    if (lines.Length != 5 || lines[0] != "GIZMO86MAPTP1" ||
                        !string.Equals(lines[1], id.ToString("N"), StringComparison.OrdinalIgnoreCase) ||
                        !uint.TryParse(lines[3], System.Globalization.NumberStyles.HexNumber,
                            System.Globalization.CultureInfo.InvariantCulture, out uint returnedLevel) ||
                        !uint.TryParse(lines[4], System.Globalization.NumberStyles.HexNumber,
                            System.Globalization.CultureInfo.InvariantCulture, out uint returnedId) ||
                        returnedLevel != levelCrc || returnedId != entityId)
                        return "Pitfall returned an invalid teleport result.";
                    return lines[2] switch
                    {
                        "TELEPORTED" => npc
                            ? $"Pitfall teleported Harry to the live {kind} position, raised 8 units. Check the landing in game."
                            : $"Pitfall teleported Harry near the selected {kind} map position, raised 8 units. Check the landing in game.",
                        "EXPIRED" => "The request expired before Pitfall could use it. Try again in active gameplay.",
                        "PROCESS_MISMATCH" => "The running Pitfall process changed. No teleport was applied.",
                        "PLAYER_NOT_READY" => "Harry is not ready in gameplay.",
                        "LEVEL_CHANGED" => "The level changed before the request ran.",
                        "TARGET_CHANGED" => $"That {kind} is no longer live at the selected location.",
                        "TELEPORT_SIGNATURE_MISMATCH" => "Pitfall's teleport function did not match the supported code. Nothing was changed.",
                        "READBACK_MISMATCH" => "Pitfall ran the teleport call, but Harry's new position did not verify. Check the scene before retrying.",
                        _ => $"Pitfall declined the teleport request ({lines[2]})."
                    };
                }
                await Task.Delay(100);
            }
            return "Pitfall did not process the request. It will expire without acting.";
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or
            Win32Exception or IOException or UnauthorizedAccessException or
            System.Security.SecurityException or NotSupportedException or OverflowException)
        {
            return $"Teleport request failed safely: {error.Message}";
        }
        finally
        {
            foreach (string? path in new[] { request, temporary, result, result is null ? null : result + ".tmp" })
                if (path is not null)
                    try { File.Delete(path); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }
}
