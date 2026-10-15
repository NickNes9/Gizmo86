using System.ComponentModel;
using System.Diagnostics;
using Gizmo86.Core.Memory;

internal static class MemoryWatchCommand
{
    public static int Run(string[] args)
    {
        string? executableFilter = null;
        string? tablePath = null;
        string? outputRoot = null;
        bool waitForProcess = false;
        bool showNoisy = false;
        int intervalMs = 1000;

        for (int i = 0; i < args.Length; i++)
        {
            string option = args[i];
            if (option.Equals("--wait", StringComparison.OrdinalIgnoreCase)) { waitForProcess = true; continue; }
            if (option.Equals("--show-noisy", StringComparison.OrdinalIgnoreCase)) { showNoisy = true; continue; }
            if (i + 1 >= args.Length)
                return Usage($"{option} needs a value.");
            string value = args[++i];
            switch (option.ToLowerInvariant())
            {
                case "--exe": executableFilter = value; break;
                case "--table": tablePath = value; break;
                case "--out": outputRoot = value; break;
                case "--interval-ms":
                    if (!int.TryParse(value, out intervalMs) || intervalMs is < 100 or > 10000)
                        return Usage("--interval-ms must be between 100 and 10000.");
                    break;
                default: return Usage($"Unknown option: {option}");
            }
        }

        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("The process memory observer currently supports Windows only.");
            return 3;
        }

        KnownMemoryTableResult? table = null;
        try
        {
            if (tablePath is not null)
                table = CheatEngineTableReader.Read(tablePath);
            if (table is not null)
                Console.WriteLine($"Loaded {table.Symbols.Count:N0} direct labels from {table.SourceName}; {table.SkippedPointerChains:N0} pointer chains are not resolved.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException or InvalidDataException)
        {
            Console.Error.WriteLine($"Could not read the Cheat Engine XML table: {error.Message}");
            return 2;
        }

        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };
        Console.CancelKeyPress += cancel;

        try
        {
            Process? target = FindTarget(executableFilter);
            while (target is null && waitForProcess && !cancellation.IsCancellationRequested)
            {
                Console.WriteLine("Waiting for Pitfall…");
                cancellation.Token.WaitHandle.WaitOne(TimeSpan.FromSeconds(1));
                target = FindTarget(executableFilter);
            }
            if (target is null)
            {
                Console.Error.WriteLine("No running Pitfall process matched. Launch the PC game or add --wait.");
                return 2;
            }

            using (target)
            {
                string root = outputRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Gizmo86", "MemoryWatch");
                Console.WriteLine($"Target: {target.ProcessName} PID {target.Id}");
                Console.WriteLine("Opening query/read access only. No process-memory write permission is requested.");
                using ReadOnlyMemoryWatchSession session = ReadOnlyMemoryWatchSession.Start(target.Id, root,
                    table?.Symbols, message => Console.WriteLine(message), cancellation.Token);
                Console.WriteLine($"Baseline captured: {session.Baseline.ReadableBytes:N0} bytes in {session.Baseline.ReadableRegions:N0} readable regions.");
                Console.WriteLine($"Session: {session.Baseline.SessionDirectory}");
                Console.WriteLine("Press Ctrl+C to stop. Each scan is recorded in events.jsonl.");

                var updateCounts = new Dictionary<ulong, int>();
                var alreadyReported = new HashSet<ulong>();
                while (!cancellation.IsCancellationRequested)
                {
                    MemoryWatchScan scan = session.CaptureChanges();
                    Console.WriteLine($"[{scan.CapturedAt:HH:mm:ss}] scanned {scan.BytesRead:N0} bytes in {scan.Duration.TotalMilliseconds:N0} ms; {scan.ChangedWords:N0} changed cells ({scan.OmittedChangeDetails:N0} details omitted)");
                    foreach (MemoryWatchChange change in scan.Changes)
                    {
                        int count = updateCounts.TryGetValue(change.Address, out int previous) ? previous + 1 : 1;
                        updateCounts[change.Address] = count;
                        bool first = alreadyReported.Add(change.Address);
                        bool becameFrequent = count == 4;
                        if (showNoisy || first || becameFrequent || change.KnownNames.Count > 0 || change.UserLabel is not null)
                        {
                            string label = change.UserLabel ?? string.Join(", ", change.KnownNames);
                            string suffix = label.Length == 0 ? string.Empty : $"  [{label}]";
                            string frequency = count >= 4 ? $"  frequent ({count})" : string.Empty;
                            Console.WriteLine($"  {change.AddressText()}  {change.BeforeHex} -> {change.AfterHex}{suffix}{frequency}");
                        }
                    }

                    cancellation.Token.WaitHandle.WaitOne(intervalMs);
                }
            }
            Console.WriteLine("Watch stopped. The baseline metadata and change journal are saved.");
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            Console.WriteLine("Baseline capture canceled. No process memory was changed.");
            return 0;
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception or UnauthorizedAccessException or IOException or PlatformNotSupportedException or InvalidDataException)
        {
            Console.Error.WriteLine($"Memory watch failed: {error.Message}");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
        }
    }

    private static Process? FindTarget(string? executableFilter)
    {
        foreach (Process candidate in Process.GetProcesses())
        {
            try
            {
                if (!candidate.ProcessName.Contains("pitfall", StringComparison.OrdinalIgnoreCase))
                {
                    candidate.Dispose();
                    continue;
                }

                string? path = candidate.MainModule?.FileName;
                if (path is null || (executableFilter is not null &&
                    !path.Equals(Path.GetFullPath(executableFilter), StringComparison.OrdinalIgnoreCase) &&
                    !Path.GetFileName(path).Equals(executableFilter, StringComparison.OrdinalIgnoreCase)))
                {
                    candidate.Dispose();
                    continue;
                }
                return candidate;
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or NotSupportedException or UnauthorizedAccessException)
            {
                candidate.Dispose();
            }
        }
        return null;
    }

    private static string AddressText(this MemoryWatchChange change) => change.ModuleRva is { } rva
        ? $"0x{change.Address:X8} (module+0x{rva:X})"
        : $"0x{change.Address:X8}";

    private static int Usage(string message)
    {
        Console.Error.WriteLine(message);
        Console.Error.WriteLine("Usage: gizmo86 memory watch [--exe <path-or-name>] [--wait] [--table <file.CT>] [--out <session-root>] [--interval-ms <100..10000>] [--show-noisy]");
        return 2;
    }
}
