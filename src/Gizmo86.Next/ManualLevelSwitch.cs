using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop.ViewModels;

sealed record ManualLevelRoute(uint Source, uint Destination, uint Selector, bool Experimental, string Label)
{
    internal static readonly ManualLevelRoute[] All = ReadRoutes();
    internal static readonly IReadOnlyDictionary<string, ManualLevelRoute> Defaults = All.Where(route => route.IsDefault)
        .ToDictionary(route => route.Label, StringComparer.OrdinalIgnoreCase);
    internal bool IsDefault => Source == 0;
    internal string From => PcLevelNames.Resolve(Source);
    internal bool CanUseFrom(uint current) =>
        current != 0 && current != Destination && (IsDefault || current == Source);

    static ManualLevelRoute[] ReadRoutes()
    {
        using var stream = typeof(ManualLevelRoute).Assembly.GetManifestResourceStream("Gizmo86.Map.ManualRoutes")
            ?? throw new InvalidDataException("Missing Map route table.");
        using var reader = new StreamReader(stream);
        var rows = new List<ManualLevelRoute>();
        var pattern = new Regex("^LEVEL_ROUTE\\(0x([A-F0-9]{8}), 0x([A-F0-9]{8}), 0x([A-F0-9]{8}), ([01]), \"([^\"]*)\"\\)$");
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith("/*", StringComparison.Ordinal)) continue;
            var match = pattern.Match(line);
            if (!match.Success) throw new InvalidDataException("Invalid Map route table row.");
            uint Crc(int index) => uint.Parse(match.Groups[index].ValueSpan, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            rows.Add(new(Crc(1), Crc(2), Crc(3), match.Groups[4].Value == "1", match.Groups[5].Value));
        }
        return rows.ToArray();
    }

    public override string ToString()
    {
        if (IsDefault) return "Default entrance";
        string arrival = Label.Length > 0 ? $" · {Label}" : "";
        return $"From {From}{arrival}{(Experimental ? " (experimental)" : "")}";
    }
}

sealed partial class Workspace
{
    async Task<string> RequestManualLevelAsync(int pid, string path, uint source, ManualLevelRoute arrival,
        string destinationName, bool newGame = false)
    {
        string directory = Path.GetDirectoryName(path)!;
        string requestPath = Path.Combine(directory, $"gizmo86-live-level-{pid}.{(newGame ? "new-game" : "request")}");
        string temporaryPath = $"{requestPath}.{Guid.NewGuid():N}.tmp";
        bool published = false;
        try
        {
            using var process = Process.GetProcessById(pid);
            string? error = await Task.Run(() =>
            {
                if (process.HasExited || !IsExpectedProcess(pid, path))
                    return "Pitfall closed or the selected installation changed.";
                if (!PcLaunchCheatService.TryVerifyLiveCharacterHelper(process, path, ShimSource, out string? helperError))
                    return helperError ?? "Could not verify the Gizmo helper.";
                OwnedDisplayPreparation.EnsureOrdinaryPath(requestPath);
                OwnedDisplayPreparation.EnsureOrdinaryPath(temporaryPath);
                byte[] request = new byte[32];
                BinaryPrimitives.WriteInt64LittleEndian(request, process.StartTime.ToUniversalTime().ToFileTimeUtc());
                BinaryPrimitives.WriteInt64LittleEndian(request.AsSpan(8), DateTime.UtcNow.AddSeconds(newGame ? 60 : 6).ToFileTimeUtc());
                BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(16), source);
                BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(20), arrival.Destination);
                BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(24), arrival.Selector);
                BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(28), 2);
                using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.Write(request);
                File.Move(temporaryPath, requestPath, overwrite: newGame);
                published = true;
                return null;
            });
            if (error is not null) return error;
            if (newGame) return $"Start set to {destinationName}. Choose New Game in Pitfall within 60 seconds.";
            long start = Stopwatch.GetTimestamp();
            while (!IsDisposed && !process.HasExited && Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(20))
            {
                await Task.Delay(200);
                if (processId == pid && telemetrySnapshot is { } current && current.CurrentLevelCrc == arrival.Destination)
                    return $"Arrived in {destinationName} · X {current.HarryX:0.##}, Y {current.HarryY:0.##}, Z {current.HarryZ:0.##}";
                if (processId == pid && mapWorldCrc == arrival.Destination)
                    return $"Reached {destinationName}. Waiting for player coordinates.";
            }
            return "Arrival wasn't confirmed. Check Memory → Game Log for the manual level request.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException or Win32Exception or System.Security.SecurityException)
        {
            return $"Could not switch level. {error.Message}";
        }
        finally
        {
            TryClean(temporaryPath);
            if (published && !newGame) TryClean(requestPath);
        }

        static void TryClean(string path)
        {
            try { File.Delete(path); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
    }
}
