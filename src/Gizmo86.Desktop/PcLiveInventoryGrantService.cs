using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using Gizmo86.Core.Control;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Desktop.ViewModels;

internal sealed record PcLiveInventoryGrantResult(bool Success, string Message, GizmoInventoryResult? State = null);

/// <summary>Queues a game-owned inventory operation; it never writes ownership bytes itself.</summary>
internal static class PcLiveInventoryGrantService
{
    public static Task<PcLiveInventoryGrantResult> ApplyAsync(int processId, string expectedExecutablePath,
        string expectedShimPath, string itemId, bool grant, CancellationToken cancellationToken = default) =>
        Task.Run(() => Apply(processId, expectedExecutablePath, expectedShimPath, itemId, grant, cancellationToken), cancellationToken);

    public static Task<PcLiveInventoryGrantResult> SetItemSelectorAsync(int processId, string expectedExecutablePath,
        string expectedShimPath, bool unlockImmediately, CancellationToken cancellationToken = default) =>
        Task.Run(() => SetItemSelector(processId, expectedExecutablePath, expectedShimPath,
            unlockImmediately, cancellationToken), cancellationToken);

    private static PcLiveInventoryGrantResult Apply(int processId, string expectedExecutablePath,
        string expectedShimPath, string itemId, bool grant, CancellationToken cancellationToken)
    {
        GizmoInventoryItem? item = GizmoInventoryProtocol.FindItem(itemId);
        if (item is null) return new(false, "Choose one of the nine source-mapped PC inventory items.");
        if (!OperatingSystem.IsWindows()) return new(false, "Live item requests require Windows.");
        string? requestPath = null, temporaryPath = null, resultPath = null;
        try
        {
            using Process process = Process.GetProcessById(processId);
            ProcessModule? module = process.MainModule;
            if (module is null || !string.Equals(Path.GetFullPath(module.FileName),
                    Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase))
                return new(false, "The running game does not match the selected installation.");
            using (FileStream file = new(module.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                if (!PcLaunchCheatService.IsConfirmedExecutableHash(Convert.ToHexString(SHA256.HashData(file))))
                    return new(false, "This Pitfall executable has not been verified for live item requests.");
            if (!PcLaunchCheatService.TryVerifyLiveCharacterHelper(process, expectedExecutablePath, expectedShimPath, out string? error))
                return new(false, $"The item request was not sent: {error}");

            Guid id = Guid.NewGuid();
            string directory = Path.GetDirectoryName(Path.GetFullPath(expectedExecutablePath))!;
            string stem = $"gizmo86-live-inventory-{processId}-{id:N}";
            requestPath = Path.Combine(directory, stem + ".request");
            temporaryPath = requestPath + ".tmp";
            resultPath = Path.Combine(directory, stem + ".result");
            foreach (string path in new[] { requestPath, temporaryPath, resultPath, resultPath + ".tmp" })
                OwnedDisplayPreparation.EnsureOrdinaryPath(path);
            byte[] request = GizmoInventoryProtocol.EncodeRequest(id, process.StartTime.ToUniversalTime().ToFileTimeUtc(),
                DateTime.UtcNow.AddSeconds(6).ToFileTimeUtc(), item.Id, grant);
            cancellationToken.ThrowIfCancellationRequested();
            using (FileStream output = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(request);
                output.Flush(flushToDisk: true);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, requestPath);
            cancellationToken.ThrowIfCancellationRequested();
            DateTime deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline && !process.HasExited)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(resultPath) && GizmoInventoryProtocol.TryDecodeResult(File.ReadAllText(resultPath), id,
                        item.Hash, out GizmoInventoryResult? state) && state is not null)
                {
                    bool desired = state.Owned == grant;
                    if (state.Status == "APPLIED" && desired)
                        return new(true, $"Pitfall's inventory routine {(grant ? "granted" : "removed")} {item.Name}; readback owned={(state.Owned ? "yes" : "no")}, quick-slot mask=0x{state.QuickSlotMask:X2}. Gameplay use still needs acceptance.", state);
                    if (!grant && item.Id.Equals("stink-bomb", StringComparison.OrdinalIgnoreCase) && !state.Owned)
                        return new(true, state.QuickSlotMask == 0
                            ? "Pitfall confirms Stink Bomb is no longer owned."
                            : "Pitfall confirms Stink Bomb ownership is cleared; the helper is still reconciling stale wheel references.", state);
                    if (state.Status == "OWNED_NO_SLOT" && grant && state.Owned)
                        return new(true, $"Pitfall owns {item.Name}, but no quick slot is assigned. The four slots may be full, and item assignment may stay locked until Pitfall's item-switching progression is unlocked. Gameplay use still needs acceptance.", state);
                    if (state.Status == "STINK_CHEAT_REQUIRED")
                        return new(false, "The loaded helper still requires the old Stink Bomb toggle. Use the current Gizmo build; no item change was accepted.", state);
                    return new(false, $"Pitfall rejected the {item.Name} request ({state.Status}); no success was assumed.", state);
                }
                Thread.Sleep(100);
            }
            return new(false, "The item request did not answer before its expiry. It cannot apply after expiry; check that stable gameplay is active and the current helper is loaded.");
        }
        catch (OperationCanceledException) { return new(false, "Item request cancelled. Any queued request expires after six seconds; an operation already executed cannot be cancelled."); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or
                                      InvalidOperationException or ArgumentException or System.Security.SecurityException)
        { return new(false, $"Item request failed safely: {error.Message}"); }
        finally
        {
            foreach (string? path in new[] { requestPath, temporaryPath, resultPath, resultPath is null ? null : resultPath + ".tmp" })
                if (path is not null) try { File.Delete(path); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private static PcLiveInventoryGrantResult SetItemSelector(int processId, string expectedExecutablePath,
        string expectedShimPath, bool unlockImmediately, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows()) return new(false, "Live item-selector control requires Windows.");
        string? requestPath = null, temporaryPath = null, resultPath = null;
        try
        {
            using Process process = Process.GetProcessById(processId);
            ProcessModule? module = process.MainModule;
            if (module is null || !string.Equals(Path.GetFullPath(module.FileName),
                    Path.GetFullPath(expectedExecutablePath), StringComparison.OrdinalIgnoreCase))
                return new(false, "The running game does not match the selected installation.");
            using (FileStream file = new(module.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                if (!PcLaunchCheatService.IsConfirmedExecutableHash(Convert.ToHexString(SHA256.HashData(file))))
                    return new(false, "This Pitfall executable has not been verified for item-selector control.");
            if (!PcLaunchCheatService.TryVerifyLiveCharacterHelper(process, expectedExecutablePath, expectedShimPath, out string? error))
                return new(false, $"The selector request was not sent: {error}");

            Guid id = Guid.NewGuid();
            string directory = Path.GetDirectoryName(Path.GetFullPath(expectedExecutablePath))!;
            string stem = $"gizmo86-live-inventory-{processId}-{id:N}";
            requestPath = Path.Combine(directory, stem + ".request");
            temporaryPath = requestPath + ".tmp";
            resultPath = Path.Combine(directory, stem + ".result");
            foreach (string path in new[] { requestPath, temporaryPath, resultPath, resultPath + ".tmp" })
                OwnedDisplayPreparation.EnsureOrdinaryPath(path);
            byte[] request = GizmoInventoryProtocol.EncodeSelectorRequest(id,
                process.StartTime.ToUniversalTime().ToFileTimeUtc(), DateTime.UtcNow.AddSeconds(6).ToFileTimeUtc(),
                unlockImmediately);
            cancellationToken.ThrowIfCancellationRequested();
            using (FileStream output = new(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(request);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, requestPath);
            DateTime deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline && !process.HasExited)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(resultPath) && GizmoInventoryProtocol.TryDecodeResult(File.ReadAllText(resultPath), id,
                        0, out GizmoInventoryResult? state) && state is not null)
                {
                    bool? actual = state.ItemSelectorUnlocked;
                    if (state.Status == "APPLIED" && actual is bool)
                    {
                        string message = unlockImmediately
                            ? "Item selector unlocked for this Pitfall session; the verified gate was read back. Restarting Pitfall restores automatic progression."
                            : $"Automatic five-item progression restored; selector is {(actual.Value ? "unlocked" : "locked")} for the current inventory.";
                        return new(true, message, state);
                    }
                    return new(false, $"Pitfall did not verify the requested selector state ({state.Status}); no success was assumed.", state);
                }
                Thread.Sleep(100);
            }
            return new(false, "The selector request did not answer before expiry. It cannot apply after expiry; check stable gameplay and that the matching helper is loaded.");
        }
        catch (OperationCanceledException) { return new(false, "Selector request cancelled. Any queued request expires after six seconds."); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or
                                      InvalidOperationException or ArgumentException or System.Security.SecurityException)
        { return new(false, $"Selector request failed safely: {error.Message}"); }
        finally
        {
            foreach (string? path in new[] { requestPath, temporaryPath, resultPath, resultPath is null ? null : resultPath + ".tmp" })
                if (path is not null) try { File.Delete(path); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }
}
