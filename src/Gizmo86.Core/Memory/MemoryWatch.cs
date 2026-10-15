using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32.SafeHandles;

namespace Gizmo86.Core.Memory;

/// <summary>A direct, module-relative address from a Cheat Engine table. Pointer chains are kept out of this first pass.</summary>
public sealed record KnownMemorySymbol(string Name, string ModuleName, uint ModuleRva, int Width, string Source);

public sealed record KnownMemoryTableResult(
    IReadOnlyList<KnownMemorySymbol> Symbols,
    int SkippedPointerChains,
    string SourceName);

/// <summary>Reads Cheat Engine XML as data only; it never executes table scripts or hotkeys.</summary>
public static class CheatEngineTableReader
{
    private static readonly Regex ModuleAddress = new(
        @"(?<module>[^""']+\.exe)[""']?\s*\+\s*(?:0x)?(?<rva>[0-9a-f]{1,8})\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static KnownMemoryTableResult Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string fullPath = Path.GetFullPath(path);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using XmlReader reader = XmlReader.Create(fullPath, settings);
        XDocument document = XDocument.Load(reader, LoadOptions.None);
        var symbols = new List<KnownMemorySymbol>();
        int skippedPointers = 0;

        foreach (XElement entry in document.Descendants("CheatEntry"))
        {
            string name = (string?)entry.Element("Description") ?? string.Empty;
            name = name.Trim().Trim('"', '\'').Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Equals("No description", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("pointerscan result", StringComparison.OrdinalIgnoreCase))
                continue;

            string? address = (string?)entry.Element("Address");
            if (address is null || !address.Contains(".exe", StringComparison.OrdinalIgnoreCase))
                continue;

            bool hasOffsets = entry.Element("Offsets")?.Elements("Offset").Any() == true;
            if (hasOffsets)
            {
                skippedPointers++;
                continue;
            }

            Match match = ModuleAddress.Match(address.Trim());
            if (!match.Success || !uint.TryParse(match.Groups["rva"].Value,
                    System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out uint rva))
                continue;

            int width = WidthOf((string?)entry.Element("VariableType"));
            if (width == 0)
                continue;

            symbols.Add(new KnownMemorySymbol(name, match.Groups["module"].Value.Trim(), rva, width, Path.GetFileName(fullPath)));
        }

        var distinct = symbols
            .GroupBy(symbol => (symbol.ModuleRva, symbol.Name), EqualityComparer<(uint, string)>.Default)
            .Select(group => group.First())
            .OrderBy(symbol => symbol.ModuleRva)
            .ThenBy(symbol => symbol.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return new KnownMemoryTableResult(distinct, skippedPointers, Path.GetFileName(fullPath));
    }

    private static int WidthOf(string? variableType) => variableType?.Trim().ToLowerInvariant() switch
    {
        "byte" => 1,
        "2 bytes" => 2,
        "4 bytes" => 4,
        "8 bytes" => 8,
        "float" => 4,
        "double" => 8,
        _ => 0
    };
}

public sealed record MemoryWatchProcessInfo(
    int ProcessId,
    string ProcessName,
    string ExecutablePath,
    string ExecutableSha256,
    ulong ModuleBaseAddress,
    uint ModuleSizeBytes);

public sealed record MemoryWatchBaseline(
    DateTimeOffset CapturedAt,
    long ReadableBytes,
    int ReadableRegions,
    long UnreadableBytes,
    int UnreadableBlocks,
    bool AddressSpaceWalkCompleted,
    ulong AddressSpaceWalkStoppedAt,
    string SessionDirectory,
    string SnapshotFile);

public sealed record MemoryWatchSnapshot(
    string Name,
    DateTimeOffset CapturedAt,
    int ProcessId,
    string ProcessName,
    string ExecutablePath,
    string ExecutableSha256,
    ulong ModuleBaseAddress,
    uint ModuleSizeBytes,
    long ReadableBytes,
    int ReadableRegions,
    long UnreadableBytes,
    int UnreadableBlocks,
    string SessionDirectory,
    string SnapshotFile,
    string MetadataFile)
{
    public string DisplayName => $"{CapturedAt.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff} · {Name} · PID {ProcessId}";
}

public sealed record MemoryWatchChange(
    ulong Address,
    uint? ModuleRva,
    string BeforeHex,
    string AfterHex,
    IReadOnlyList<string> KnownNames,
    string? UserLabel);

public sealed record MemoryWatchScan(
    DateTimeOffset CapturedAt,
    long BytesRead,
    int BlocksScanned,
    int ChangedWords,
    int OmittedChangeDetails,
    long UnreadableBytes,
    TimeSpan Duration,
    IReadOnlyList<MemoryWatchChange> Changes);

/// <summary>An app-side action recorded in the active game memory session.</summary>
public sealed record MemoryWatchGizmoAction(
    string Action,
    string Stage,
    string Outcome,
    string CorrelationId,
    DateTimeOffset At,
    int? TargetProcessId,
    string? TargetPath,
    object? Details = null);

internal static class MemoryWatchActionEventWriter
{
    internal static void Write(TextWriter writer, int watchedProcessId, MemoryWatchGizmoAction action)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(action);
        writer.WriteLine(JsonSerializer.Serialize(new
        {
            kind = "gizmo_action",
            at = action.At,
            source = "Gizmo86",
            action = action.Action,
            stage = action.Stage,
            outcome = action.Outcome,
            correlationId = action.CorrelationId,
            targetProcessId = action.TargetProcessId,
            targetPath = action.TargetPath,
            watchedProcessId,
            details = action.Details
        }));
    }
}

/// <summary>
/// Read-only observer for a 32-bit Windows game process. It requests query/read rights only,
/// snapshots all committed readable regions, then records changed 4-byte cells as JSONL events.
/// </summary>
public sealed class ReadOnlyMemoryWatchSession : IDisposable
{
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint MemCommit = 0x1000;
    private const uint PageNoAccess = 0x01;
    private const uint PageGuard = 0x100;
    private const int ScanChunkSize = 64 * 1024;
    private const int MaxChangeDetailsPerScan = 5000;
    private const ulong X86AddressLimit = 0x1_0000_0000UL;

    private readonly Process _process;
    private readonly SafeProcessHandle _handle;
    private readonly Dictionary<ulong, SnapshotChunk> _snapshotByAddress;
    private readonly Dictionary<ulong, string[]> _knownNamesByCell;
    private readonly Dictionary<ulong, string> _userLabels = [];
    private readonly StreamWriter _eventWriter;
    private readonly IReadOnlyList<string> _ignoredSymbolModules;
    private readonly object _logLock = new();
    private bool _disposed;

    public MemoryWatchProcessInfo ProcessInfo { get; }
    public MemoryWatchBaseline Baseline { get; }
    public MemoryWatchSnapshot BaselineSnapshot { get; }
    public IReadOnlyList<KnownMemorySymbol> KnownSymbols { get; }
    public IReadOnlyList<string> IgnoredSymbolModules => _ignoredSymbolModules;
    public bool IsTargetAlive
    {
        get
        {
            try { return !_process.HasExited; }
            catch (InvalidOperationException) { return false; }
        }
    }

    private ReadOnlyMemoryWatchSession(
        Process process,
        SafeProcessHandle handle,
        MemoryWatchProcessInfo processInfo,
        MemoryWatchBaseline baseline,
        IReadOnlyList<KnownMemorySymbol> symbols,
        IReadOnlyList<string> ignoredSymbolModules,
        List<SnapshotChunk> snapshot,
        StreamWriter eventWriter,
        string baselineName)
    {
        _process = process;
        _handle = handle;
        ProcessInfo = processInfo;
        Baseline = baseline;
        KnownSymbols = symbols;
        _ignoredSymbolModules = ignoredSymbolModules;
        _snapshotByAddress = snapshot.ToDictionary(block => block.Address);
        _eventWriter = eventWriter;
        _knownNamesByCell = BuildKnownAddressMap(processInfo.ModuleBaseAddress, symbols);
        string metadataPath = Path.Combine(baseline.SessionDirectory, "baseline.snapshot.json");
        BaselineSnapshot = new MemoryWatchSnapshot(baselineName, baseline.CapturedAt, processInfo.ProcessId,
            processInfo.ProcessName, processInfo.ExecutablePath, processInfo.ExecutableSha256,
            processInfo.ModuleBaseAddress, processInfo.ModuleSizeBytes, baseline.ReadableBytes,
            baseline.ReadableRegions, baseline.UnreadableBytes, baseline.UnreadableBlocks,
            baseline.SessionDirectory, baseline.SnapshotFile, metadataPath);
    }

    public static ReadOnlyMemoryWatchSession Start(
        int processId,
        string outputRoot,
        IReadOnlyList<KnownMemorySymbol>? knownSymbols = null,
        Action<string>? progress = null,
        CancellationToken cancellationToken = default,
        string baselineName = "Launch snapshot")
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("The process memory observer currently supports Windows only.");
        if (!Environment.Is64BitProcess)
            throw new PlatformNotSupportedException("Run the 64-bit Gizmo 86 build to inspect the 32-bit game process.");

        Process process = Process.GetProcessById(processId);
        SafeProcessHandle handle = OpenProcess(ProcessQueryInformation | ProcessVmRead, false, checked((uint)processId));
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            process.Dispose();
            throw new InvalidOperationException($"Windows denied read-only access to process {processId} (error {error}).");
        }

        string? executablePath = null;
        StreamWriter? eventWriter = null;
        ReadOnlyMemoryWatchSession? createdSession = null;
        try
        {
            executablePath = process.MainModule?.FileName;
            if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
                throw new InvalidOperationException("Could not identify the running game's executable file.");
            if (ReadPeMachine(executablePath) != 0x014c)
                throw new InvalidOperationException("This observer stage expects Pitfall's 32-bit PC executable.");

            ProcessModule mainModule = process.MainModule!;
            ulong moduleBase = unchecked((ulong)mainModule.BaseAddress.ToInt64());
            uint moduleSize = checked((uint)Math.Max(0, mainModule.ModuleMemorySize));
            string sha256;
            using (FileStream executable = File.OpenRead(executablePath))
                sha256 = Convert.ToHexString(SHA256.HashData(executable));
            var processInfo = new MemoryWatchProcessInfo(processId, process.ProcessName, executablePath, sha256, moduleBase, moduleSize);
            IReadOnlyList<KnownMemorySymbol> suppliedSymbols = knownSymbols ?? [];
            string executableName = Path.GetFileName(executablePath);
            KnownMemorySymbol[] matchingSymbols = suppliedSymbols
                .Where(symbol => Path.GetFileName(symbol.ModuleName).Equals(executableName, StringComparison.OrdinalIgnoreCase) &&
                                 (ulong)symbol.ModuleRva + (uint)symbol.Width <= moduleSize)
                .ToArray();
            string[] ignoredModules = suppliedSymbols
                .Where(symbol => !Path.GetFileName(symbol.ModuleName).Equals(executableName, StringComparison.OrdinalIgnoreCase) ||
                                 (ulong)symbol.ModuleRva + (uint)symbol.Width > moduleSize)
                .Select(symbol => symbol.ModuleName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            string root = Path.GetFullPath(outputRoot);
            Directory.CreateDirectory(root);
            string sessionDirectory = Path.Combine(root,
                $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{processId}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(sessionDirectory);
            string eventsPath = Path.Combine(sessionDirectory, "events.jsonl");
            eventWriter = new StreamWriter(new FileStream(eventsPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(false));
            var chunks = new List<SnapshotChunk>();
            long readableBytes = 0;
            long unreadableBytes = 0;
            int readableRegions = 0;
            int unreadableBlocks = 0;
            long lastProgressBytes = 0;

            progress?.Invoke("Capturing read-only baseline across committed readable memory…");
            ulong address = 0;
            string snapshotPath = Path.Combine(sessionDirectory, "baseline.memory.gz");
            using (var snapshotFile = new FileStream(snapshotPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var compressed = new GZipStream(snapshotFile, CompressionLevel.Fastest))
            using (var baselineWriter = new BinaryWriter(compressed, Encoding.UTF8, leaveOpen: true))
            {
                while (address < X86AddressLimit)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    UIntPtr queried = VirtualQueryEx(handle, ToIntPtr(address), out MemoryBasicInformation info,
                        new UIntPtr((uint)Marshal.SizeOf<MemoryBasicInformation>()));
                    if (queried == UIntPtr.Zero)
                        break;

                    ulong regionBase = unchecked((ulong)info.BaseAddress.ToInt64());
                    ulong regionSize = info.RegionSize.ToUInt64();
                    if (regionSize == 0 || regionBase + regionSize <= address)
                        break;

                    if (info.State == MemCommit && IsReadable(info.Protect))
                    {
                        readableRegions++;
                        ulong end = Math.Min(regionBase + regionSize, X86AddressLimit);
                        for (ulong chunkAddress = regionBase; chunkAddress < end;)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            int requested = (int)Math.Min((ulong)ScanChunkSize, end - chunkAddress);
                            byte[] bytes = new byte[requested];
                            bool success = ReadProcessMemory(handle, ToIntPtr(chunkAddress), bytes,
                                new UIntPtr((uint)requested), out UIntPtr read);
                            int count = (int)Math.Min((ulong)requested, read.ToUInt64());
                            if (success && count == requested)
                            {
                                chunks.Add(new SnapshotChunk(chunkAddress, bytes));
                                readableBytes += count;
                                WriteSnapshotChunk(baselineWriter, chunkAddress, bytes, count);
                            }
                            else if (count > 0)
                            {
                                Array.Resize(ref bytes, count);
                                chunks.Add(new SnapshotChunk(chunkAddress, bytes));
                                readableBytes += count;
                                unreadableBytes += requested - count;
                                unreadableBlocks++;
                                WriteSnapshotChunk(baselineWriter, chunkAddress, bytes, count);
                            }
                            else
                            {
                                unreadableBytes += requested;
                                unreadableBlocks++;
                            }
                            chunkAddress += (ulong)requested;
                        }
                        if (readableBytes - lastProgressBytes >= 64L * 1024 * 1024)
                        {
                            progress?.Invoke($"Baseline: {readableBytes:N0} readable bytes across {readableRegions:N0} regions…");
                            lastProgressBytes = readableBytes;
                        }
                    }

                    address = regionBase + regionSize;
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            bool addressSpaceWalkCompleted = address >= X86AddressLimit;
            var baseline = new MemoryWatchBaseline(DateTimeOffset.UtcNow, readableBytes, readableRegions,
                unreadableBytes, unreadableBlocks, addressSpaceWalkCompleted, address, sessionDirectory, snapshotPath);
            createdSession = new ReadOnlyMemoryWatchSession(process, handle, processInfo, baseline,
                matchingSymbols, ignoredModules, chunks, eventWriter, baselineName);
            eventWriter = null;
            createdSession.WriteManifest();
            WriteSnapshotMetadata(createdSession.BaselineSnapshot);
            createdSession.WriteEvent(new { kind = "baseline", at = baseline.CapturedAt, process = processInfo,
                readableBytes, readableRegions, unreadableBytes, unreadableBlocks,
                snapshotFile = Path.GetFileName(baseline.SnapshotFile),
                snapshotEncoding = "gzip stream of repeated little-endian u64 address, u32 length, followed by length bytes",
                note = "Process memory was opened with query and read rights only. Only committed readable regions were captured; skipped byte counts are recorded." });
            return createdSession;
        }
        catch
        {
            createdSession?.Dispose();
            eventWriter?.Dispose();
            handle.Dispose();
            process.Dispose();
            throw;
        }
    }

    public MemoryWatchScan CaptureChanges()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_process.HasExited)
            throw new InvalidOperationException("Pitfall has exited. Stop this watch and start a new session after launching the game.");

        var timer = Stopwatch.StartNew();
        var changes = new List<MemoryWatchChange>();
        long bytesRead = 0;
        long unreadableBytes = 0;
        int changedWords = 0;
        int omitted = 0;
        byte[] currentBuffer = new byte[ScanChunkSize];

        int blocksScanned = 0;
        ulong address = 0;
        while (address < X86AddressLimit)
        {
            UIntPtr queried = VirtualQueryEx(_handle, ToIntPtr(address), out MemoryBasicInformation info,
                new UIntPtr((uint)Marshal.SizeOf<MemoryBasicInformation>()));
            if (queried == UIntPtr.Zero)
                break;

            ulong regionBase = unchecked((ulong)info.BaseAddress.ToInt64());
            ulong regionSize = info.RegionSize.ToUInt64();
            if (regionSize == 0 || regionBase + regionSize <= address)
                break;

            if (info.State == MemCommit && IsReadable(info.Protect))
            {
                ulong end = Math.Min(regionBase + regionSize, X86AddressLimit);
                for (ulong chunkAddress = regionBase; chunkAddress < end;)
                {
                    int requested = (int)Math.Min((ulong)ScanChunkSize, end - chunkAddress);
                    bool success = ReadProcessMemory(_handle, ToIntPtr(chunkAddress), currentBuffer,
                        new UIntPtr((uint)requested), out UIntPtr read);
                    int count = (int)Math.Min((ulong)requested, read.ToUInt64());
                    blocksScanned++;
                    if (!success && count == 0)
                    {
                        unreadableBytes += requested;
                        chunkAddress += (ulong)requested;
                        continue;
                    }

                    bytesRead += count;
                    if (count < requested)
                        unreadableBytes += requested - count;

                    if (!_snapshotByAddress.TryGetValue(chunkAddress, out SnapshotChunk? block) || block.Previous.Length != count)
                    {
                        byte[] currentBytes = currentBuffer.AsSpan(0, count).ToArray();
                        _snapshotByAddress[chunkAddress] = new SnapshotChunk(chunkAddress, currentBytes);
                        for (int offset = 0; offset < count; offset += sizeof(uint))
                        {
                            int width = Math.Min(sizeof(uint), count - offset);
                            changedWords++;
                            AddChange(chunkAddress + (uint)offset, "NEW", currentBytes.AsSpan(offset, width),
                                changes, ref omitted);
                        }
                        chunkAddress += (ulong)requested;
                        continue;
                    }

                    for (int offset = 0; offset < count; offset += sizeof(uint))
                    {
                        int width = Math.Min(sizeof(uint), count - offset);
                        ReadOnlySpan<byte> before = block.Previous.AsSpan(offset, width);
                        ReadOnlySpan<byte> after = currentBuffer.AsSpan(offset, width);
                        if (before.SequenceEqual(after))
                            continue;

                        changedWords++;
                        AddChange(chunkAddress + (uint)offset, Convert.ToHexString(before), after, changes, ref omitted);
                    }

                    currentBuffer.AsSpan(0, count).CopyTo(block.Previous);
                    chunkAddress += (ulong)requested;
                }
            }

            address = regionBase + regionSize;
        }

        timer.Stop();
        var scan = new MemoryWatchScan(DateTimeOffset.UtcNow, bytesRead, blocksScanned, changedWords,
            omitted, unreadableBytes, timer.Elapsed, changes);
        lock (_logLock)
        {
            WriteEvent(new { kind = "scan", at = scan.CapturedAt, scan.BytesRead, scan.BlocksScanned,
                scan.ChangedWords, scan.OmittedChangeDetails, scan.UnreadableBytes, elapsedMs = scan.Duration.TotalMilliseconds });
            foreach (MemoryWatchChange change in changes)
                WriteEvent(new { kind = "change", at = scan.CapturedAt, change.Address, change.ModuleRva,
                    change.BeforeHex, change.AfterHex, change.KnownNames, change.UserLabel });
            _eventWriter.Flush();
        }
        return scan;
    }

    public bool TryRecordGizmoAction(MemoryWatchGizmoAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        lock (_logLock)
        {
            if (_disposed)
                return false;
            MemoryWatchActionEventWriter.Write(_eventWriter, ProcessInfo.ProcessId, action);
            _eventWriter.Flush();
            return true;
        }
    }

    private void AddChange(ulong address, string beforeHex, ReadOnlySpan<byte> after, List<MemoryWatchChange> changes,
        ref int omitted)
    {
        uint? rva = address >= ProcessInfo.ModuleBaseAddress && address - ProcessInfo.ModuleBaseAddress < ProcessInfo.ModuleSizeBytes
            ? (uint)(address - ProcessInfo.ModuleBaseAddress)
            : null;
        _knownNamesByCell.TryGetValue(address, out string[]? names);
        string? userLabel;
        lock (_logLock)
            _userLabels.TryGetValue(address, out userLabel);

        if (changes.Count < MaxChangeDetailsPerScan || names is { Length: > 0 } || userLabel is not null)
            changes.Add(new MemoryWatchChange(address, rva, beforeHex, Convert.ToHexString(after), names ?? [], userLabel));
        else
            omitted++;
    }

    public MemoryWatchSnapshot CaptureSnapshot(
        string? name = null,
        Action<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (_process.HasExited)
            throw new InvalidOperationException("Pitfall has exited. Launch it again to capture another snapshot.");

        DateTimeOffset capturedAt = DateTimeOffset.UtcNow;
        string cleanName = string.IsNullOrWhiteSpace(name)
            ? $"Snapshot {capturedAt.ToLocalTime():HH:mm:ss}"
            : name.Trim();
        if (cleanName.Length > 100)
            throw new ArgumentException("Snapshot names must be 100 characters or fewer.", nameof(name));

        string fileStem = $"snapshot-{capturedAt:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}";
        string snapshotPath = Path.Combine(Baseline.SessionDirectory, fileStem + ".memory.gz");
        string metadataPath = Path.Combine(Baseline.SessionDirectory, fileStem + ".snapshot.json");
        long readableBytes = 0;
        long unreadableBytes = 0;
        int readableRegions = 0;
        int unreadableBlocks = 0;
        long lastProgressBytes = 0;
        ulong address = 0;
        bool completed = false;

        try
        {
            using (var snapshotFile = new FileStream(snapshotPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var compressed = new GZipStream(snapshotFile, CompressionLevel.Fastest))
            using (var writer = new BinaryWriter(compressed, Encoding.UTF8, leaveOpen: true))
            {
                progress?.Invoke("Capturing a full read-only memory snapshot…");
                while (address < X86AddressLimit)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    UIntPtr queried = VirtualQueryEx(_handle, ToIntPtr(address), out MemoryBasicInformation info,
                        new UIntPtr((uint)Marshal.SizeOf<MemoryBasicInformation>()));
                    if (queried == UIntPtr.Zero)
                        break;

                    ulong regionBase = unchecked((ulong)info.BaseAddress.ToInt64());
                    ulong regionSize = info.RegionSize.ToUInt64();
                    if (regionSize == 0 || regionBase + regionSize <= address)
                        break;

                    if (info.State == MemCommit && IsReadable(info.Protect))
                    {
                        readableRegions++;
                        ulong end = Math.Min(regionBase + regionSize, X86AddressLimit);
                        for (ulong chunkAddress = regionBase; chunkAddress < end;)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            int requested = (int)Math.Min((ulong)ScanChunkSize, end - chunkAddress);
                            byte[] bytes = new byte[requested];
                            bool success = ReadProcessMemory(_handle, ToIntPtr(chunkAddress), bytes,
                                new UIntPtr((uint)requested), out UIntPtr read);
                            int count = (int)Math.Min((ulong)requested, read.ToUInt64());
                            if (success && count == requested)
                            {
                                WriteSnapshotChunk(writer, chunkAddress, bytes, count);
                                readableBytes += count;
                            }
                            else if (count > 0)
                            {
                                WriteSnapshotChunk(writer, chunkAddress, bytes, count);
                                readableBytes += count;
                                unreadableBytes += requested - count;
                                unreadableBlocks++;
                            }
                            else
                            {
                                unreadableBytes += requested;
                                unreadableBlocks++;
                            }
                            chunkAddress += (ulong)requested;
                        }

                        if (readableBytes - lastProgressBytes >= 64L * 1024 * 1024)
                        {
                            progress?.Invoke($"Snapshot: {readableBytes:N0} readable bytes across {readableRegions:N0} regions…");
                            lastProgressBytes = readableBytes;
                        }
                    }

                    address = regionBase + regionSize;
                }
            }

            var snapshot = new MemoryWatchSnapshot(cleanName, capturedAt, ProcessInfo.ProcessId,
                ProcessInfo.ProcessName, ProcessInfo.ExecutablePath, ProcessInfo.ExecutableSha256,
                ProcessInfo.ModuleBaseAddress, ProcessInfo.ModuleSizeBytes, readableBytes, readableRegions,
                unreadableBytes, unreadableBlocks, Baseline.SessionDirectory, snapshotPath, metadataPath);
            WriteSnapshotMetadata(snapshot);
            lock (_logLock)
            {
                WriteEvent(new { kind = "snapshot", snapshot.Name, snapshot.CapturedAt, snapshot.ReadableBytes,
                    snapshot.ReadableRegions, snapshot.UnreadableBytes, snapshot.UnreadableBlocks,
                    snapshotFile = Path.GetFileName(snapshot.SnapshotFile), snapshot.MetadataFile });
                _eventWriter.Flush();
            }
            completed = true;
            return snapshot;
        }
        finally
        {
            if (!completed)
            {
                TryDelete(snapshotPath);
                TryDelete(metadataPath);
            }
        }
    }

    public void SetUserLabel(ulong address, string label)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        string cleanLabel = label.Trim();
        if (cleanLabel.Length == 0)
            throw new ArgumentException("Enter a name for this memory address.", nameof(label));
        lock (_logLock)
        {
            _userLabels[address] = cleanLabel;
            WriteEvent(new { kind = "label", at = DateTimeOffset.UtcNow, address,
                moduleRva = address >= ProcessInfo.ModuleBaseAddress && address - ProcessInfo.ModuleBaseAddress < ProcessInfo.ModuleSizeBytes
                    ? (uint?)(address - ProcessInfo.ModuleBaseAddress) : null,
                label = cleanLabel });
            _eventWriter.Flush();
        }
    }

    private void WriteManifest()
    {
        var manifest = new
        {
            format = "Gizmo86.MemoryWatch.v1",
            process = ProcessInfo,
            baseline = Baseline,
            rights = new[] { "PROCESS_QUERY_INFORMATION", "PROCESS_VM_READ" },
            writeAccessRequested = false,
            knownAddressSources = KnownSymbols.Select(symbol => new
            {
                symbol.Name, symbol.ModuleRva, symbol.Width, symbol.Source,
                confidence = "unverified community table entry; executable fingerprint was not supplied"
            }),
            ignoredSymbolModules = _ignoredSymbolModules,
            platformAddressPolicy = "Only direct module-relative PC table entries are matched. Dolphin/GameCube absolute addresses are not PC process addresses. Pointer-chain entries are not resolved in this version."
        };
        File.WriteAllText(Path.Combine(Baseline.SessionDirectory, "session.json"),
            JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
    }

    private static void WriteSnapshotMetadata(MemoryWatchSnapshot snapshot) =>
        File.WriteAllText(snapshot.MetadataFile,
            JsonSerializer.Serialize(snapshot, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void WriteEvent<T>(T item) => _eventWriter.WriteLine(JsonSerializer.Serialize(item));

    private static void WriteSnapshotChunk(BinaryWriter writer, ulong address, byte[] bytes, int count)
    {
        writer.Write(address);
        writer.Write((uint)count);
        writer.Write(bytes, 0, count);
    }

    private static Dictionary<ulong, string[]> BuildKnownAddressMap(ulong moduleBase, IReadOnlyList<KnownMemorySymbol> symbols)
    {
        var grouped = new Dictionary<ulong, List<string>>();
        foreach (KnownMemorySymbol symbol in symbols)
        {
            ulong firstCell = (moduleBase + symbol.ModuleRva) & ~3UL;
            ulong lastCell = (moduleBase + symbol.ModuleRva + (uint)Math.Max(1, symbol.Width) - 1) & ~3UL;
            for (ulong cell = firstCell; cell <= lastCell; cell += sizeof(uint))
            {
                if (!grouped.TryGetValue(cell, out List<string>? names))
                    grouped[cell] = names = [];
                names.Add(symbol.Name);
            }
        }
        return grouped.ToDictionary(pair => pair.Key, pair => pair.Value.Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
    }

    private static bool IsReadable(uint protect)
    {
        if ((protect & PageGuard) != 0 || (protect & 0xff) == PageNoAccess)
            return false;
        return (protect & 0xff) is 0x02 or 0x04 or 0x08 or 0x20 or 0x40 or 0x80;
    }

    private static ushort ReadPeMachine(string path)
    {
        using var file = new BinaryReader(File.OpenRead(path));
        file.BaseStream.Position = 0x3c;
        int peOffset = file.ReadInt32();
        if (peOffset < 0 || peOffset > file.BaseStream.Length - 6)
            throw new InvalidDataException("The running executable does not have a valid PE header.");
        file.BaseStream.Position = peOffset;
        if (file.ReadUInt32() != 0x00004550)
            throw new InvalidDataException("The running executable does not have a valid PE signature.");
        return file.ReadUInt16();
    }

    private static IntPtr ToIntPtr(ulong address) => new(unchecked((long)address));

    public void Dispose()
    {
        lock (_logLock)
        {
            if (_disposed)
                return;
            _disposed = true;
            _eventWriter.Flush();
            _eventWriter.Dispose();
        }
        _handle.Dispose();
        _process.Dispose();
    }

    private sealed record SnapshotChunk(ulong Address, byte[] Previous);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public UIntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", EntryPoint = "VirtualQueryEx", SetLastError = true)]
    private static extern UIntPtr VirtualQueryEx(SafeProcessHandle process, IntPtr address,
        out MemoryBasicInformation information, UIntPtr length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(SafeProcessHandle process, IntPtr address,
        [Out] byte[] buffer, UIntPtr size, out UIntPtr bytesRead);
}
