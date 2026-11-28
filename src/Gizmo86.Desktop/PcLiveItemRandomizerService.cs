using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Gizmo86.Core.Control;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Desktop.ViewModels;

internal sealed record PcLiveItemRandomizerResult(bool Success, bool Enabled, string Message);

/// <summary>
/// Sends a one-shot seeded item mapping to the fingerprinted PC helper.
/// The helper redirects only verified retail CollectItem calls and still invokes
/// Pitfall's original inventory operation.
/// </summary>
internal static class PcLiveItemRandomizerService
{
    private const string Header = "GIZMO86RANDO1";
    private const int CoreItemCount = 8;

    internal static Task<PcLiveItemRandomizerResult> SetAsync(int processId, string expectedExecutablePath,
        string expectedShimPath, IReadOnlyList<uint> mapping, bool enabled, bool grantItems,
        CancellationToken cancellationToken = default) =>
        Task.Run(() => Set(processId, expectedExecutablePath, expectedShimPath,
            mapping, enabled, grantItems, cancellationToken), cancellationToken);

    private static PcLiveItemRandomizerResult Set(int processId, string executablePath,
        string shimPath, IReadOnlyList<uint> mapping, bool enabled, bool grantItems, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows()) return new(false, false, "Live item policy requires Windows.");
        if (enabled && grantItems && !IsCorePermutation(mapping))
            return new(false, false, "The preview is not a complete one-to-one shuffle of the eight supported items.");
        if (enabled && !grantItems && mapping.Count != 0)
            return new(false, false, "The No Items policy must not include replacement mappings.");

        string? request = null, temporary = null, result = null;
        try
        {
            using Process process = Process.GetProcessById(processId);
            ProcessModule? module = process.MainModule;
            if (process.HasExited || module is null ||
                module.BaseAddress.ToInt64() != 0x00400000 ||
                !string.Equals(Path.GetFullPath(module.FileName), Path.GetFullPath(executablePath),
                    StringComparison.OrdinalIgnoreCase))
                return new(false, false, "The running game does not match the selected installation.");

            using (FileStream executable = new(module.FileName, FileMode.Open, FileAccess.Read,
                       FileShare.ReadWrite | FileShare.Delete))
            {
                string hash = Convert.ToHexString(SHA256.HashData(executable));
                if (!PcLaunchCheatService.IsConfirmedExecutableHash(hash))
                    return new(false, false, "This Pitfall executable is not approved for live item shuffling.");
            }
            if (!PcLaunchCheatService.TryVerifyLiveCharacterHelper(process, executablePath,
                    shimPath, out string? helperError))
                return new(false, false, $"The item shuffle was not sent: {helperError}");

            Guid id = Guid.NewGuid();
            string directory = Path.GetDirectoryName(Path.GetFullPath(executablePath))!;
            string stem = $"gizmo86-live-itemshuffle-{processId}-{id:N}";
            request = Path.Combine(directory, stem + ".request");
            temporary = request + ".tmp";
            result = Path.Combine(directory, stem + ".result");
            foreach (string path in new[] { request, temporary, result, result + ".tmp" })
                OwnedDisplayPreparation.EnsureOrdinaryPath(path);

            long created = process.StartTime.ToUniversalTime().ToFileTimeUtc();
            long expires = DateTime.UtcNow.AddSeconds(6).ToFileTimeUtc();
            string map = enabled && grantItems
                ? string.Concat(mapping.Select(hash => hash.ToString("X8", CultureInfo.InvariantCulture)))
                : new string('0', CoreItemCount * 8);
            char mode = !enabled ? 'D' : grantItems ? 'A' : 'N';
            string packet = string.Join("\n", new[]
            {
                Header, id.ToString("N"),
                created.ToString("X16", CultureInfo.InvariantCulture),
                expires.ToString("X16", CultureInfo.InvariantCulture),
                mode.ToString(), map
            }) + "\n";
            byte[] bytes = Encoding.ASCII.GetBytes(packet);
            if (bytes.Length != 148) return new(false, false, "The item shuffle request could not be encoded.");
            using (FileStream output = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                output.Write(bytes);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, request);

            DateTime deadline = DateTime.UtcNow.AddSeconds(8);
            while (DateTime.UtcNow < deadline && !process.HasExited)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(result))
                {
                    string[] lines = awaitReadLines(result);
                    if (lines.Length != 5 || lines[0] != Header ||
                        !string.Equals(lines[1], id.ToString("N"), StringComparison.OrdinalIgnoreCase) ||
                        lines[4] != "END" || lines[3] is not ("0" or "1"))
                        return new(false, false, "Pitfall returned an invalid item shuffle result.");
                    bool appliedEnabled = lines[3] == "1";
                    if (lines[2] == "APPLIED" && appliedEnabled == enabled)
                    {
                        string message = !enabled
                            ? "Live item policy disabled for this Pitfall session."
                            : grantItems
                                ? "Seeded item shuffle enabled for this Pitfall session. It changes granted items; pickup art stays vanilla and restart clears the session setting."
                                : "Vanilla / No Items enabled for this session: the nine recognized inventory rewards are suppressed; other rewards remain unchanged.";
                        return new(true, appliedEnabled, message);
                    }
                    return new(false, appliedEnabled, $"Pitfall rejected the item policy ({lines[2]}).");
                }
                Thread.Sleep(100);
            }
            return new(false, false, "Pitfall did not process the request before it expired. The shuffle was not assumed active.");
        }
        catch (OperationCanceledException)
        {
            return new(false, false, "The item shuffle request was cancelled. A queued request expires after six seconds.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            Win32Exception or InvalidOperationException or ArgumentException or
            System.Security.SecurityException or NotSupportedException or OverflowException)
        {
            return new(false, false, $"The item shuffle request failed safely: {error.Message}");
        }
        finally
        {
            foreach (string? path in new[] { request, temporary, result, result is null ? null : result + ".tmp" })
                if (path is not null)
                    try { File.Delete(path); }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    private static string[] awaitReadLines(string path) =>
        File.ReadAllLines(path, Encoding.ASCII);

    private static bool IsCorePermutation(IReadOnlyList<uint> mapping)
    {
        if (mapping.Count != CoreItemCount) return false;
        var expected = GizmoInventoryProtocol.Items
            .Where(item => item.TableIndex < CoreItemCount)
            .Select(item => item.Hash)
            .ToHashSet();
        return expected.Count == CoreItemCount &&
               mapping.All(expected.Contains) &&
               mapping.Distinct().Count() == CoreItemCount;
    }
}
