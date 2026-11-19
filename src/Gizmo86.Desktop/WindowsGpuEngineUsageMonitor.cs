using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Gizmo86.Desktop;

/// <summary>Reads the busiest 3D engine for one process through Windows PDH counters.</summary>
internal sealed class WindowsGpuEngineUsageMonitor : IDisposable
{
    private const uint ErrorSuccess = 0;
    private const uint PdhMoreData = 0x800007D2;
    private const uint PdhFmtDouble = 0x00000200;
    private const uint PerfDetailWizard = 400;

    private readonly List<IntPtr> _counters = [];
    private IntPtr _query;
    private int? _processId;
    private long _refreshAt;
    private bool _disposed;

    public string Status { get; private set; } = "Not sampled";

    public void Reset()
    {
        CloseQuery();
        _processId = null;
        _refreshAt = 0;
        Status = "Not sampled";
    }

    public double? ReadMax3DEnginePercent(int processId)
    {
        if (_disposed || !OperatingSystem.IsWindows())
        {
            Status = "Unavailable";
            return null;
        }

        long now = Stopwatch.GetTimestamp();
        if (_processId != processId || _query == IntPtr.Zero || now >= _refreshAt)
            RefreshCounters(processId, now);

        if (_query == IntPtr.Zero || _counters.Count == 0)
            return null;

        if (PdhCollectQueryData(_query) != ErrorSuccess)
        {
            Status = "Unavailable";
            return null;
        }

        double? maximum = null;
        foreach (IntPtr counter in _counters)
        {
            if (PdhGetFormattedCounterValue(counter, PdhFmtDouble, IntPtr.Zero, out PdhCounterValue value) != ErrorSuccess ||
                value.CStatus > 1 || !double.IsFinite(value.Value))
                continue;

            double percent = Math.Clamp(value.Value, 0d, 100d);
            maximum = maximum is double current ? Math.Max(current, percent) : percent;
        }

        Status = maximum is null ? "Sampling…" : "Highest active 3D engine";
        return maximum;
    }

    private void RefreshCounters(int processId, long now)
    {
        CloseQuery();
        _processId = processId;
        _refreshAt = now + Stopwatch.Frequency * 10;
        Status = "Unavailable";

        uint objectChars = 0;
        _ = PdhEnumObjectsW(null, null, IntPtr.Zero, ref objectChars, PerfDetailWizard, true);

        uint counterChars = 0;
        uint instanceChars = 0;
        uint status = PdhEnumObjectItemsW(null, null, "GPU Engine", IntPtr.Zero,
            ref counterChars, IntPtr.Zero, ref instanceChars, PerfDetailWizard, 0);
        if (status != PdhMoreData || instanceChars < 2)
            return;

        IntPtr counterBuffer = IntPtr.Zero;
        IntPtr instanceBuffer = IntPtr.Zero;
        try
        {
            if (counterChars > 0) counterBuffer = Marshal.AllocHGlobal(checked((int)counterChars * sizeof(char)));
            instanceBuffer = Marshal.AllocHGlobal(checked((int)instanceChars * sizeof(char)));
            status = PdhEnumObjectItemsW(null, null, "GPU Engine", counterBuffer, ref counterChars,
                instanceBuffer, ref instanceChars, PerfDetailWizard, 0);
            if (status != ErrorSuccess)
                return;

            string instances = Marshal.PtrToStringUni(instanceBuffer, checked((int)instanceChars)) ?? string.Empty;
            string processPrefix = $"pid_{processId}_";
            string[] matchingInstances = instances.Split('\0', StringSplitOptions.RemoveEmptyEntries)
                .Where(name => name.StartsWith(processPrefix, StringComparison.OrdinalIgnoreCase) &&
                    name.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (matchingInstances.Length == 0 || PdhOpenQueryW(null, UIntPtr.Zero, out _query) != ErrorSuccess)
                return;

            foreach (string instance in matchingInstances)
            {
                string path = $"\\GPU Engine({instance})\\Utilization Percentage";
                if (PdhAddEnglishCounterW(_query, path, UIntPtr.Zero, out IntPtr counter) == ErrorSuccess)
                    _counters.Add(counter);
            }

            if (_counters.Count == 0)
                CloseQuery();
        }
        finally
        {
            if (counterBuffer != IntPtr.Zero) Marshal.FreeHGlobal(counterBuffer);
            if (instanceBuffer != IntPtr.Zero) Marshal.FreeHGlobal(instanceBuffer);
        }
    }

    private void CloseQuery()
    {
        _counters.Clear();
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Reset();
        GC.SuppressFinalize(this);
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct PdhCounterValue
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public double Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhEnumObjectsW(string? dataSource, string? machineName,
        IntPtr objectList, ref uint objectListLength, uint detailLevel, [MarshalAs(UnmanagedType.Bool)] bool refresh);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhEnumObjectItemsW(string? dataSource, string? machineName, string objectName,
        IntPtr counterList, ref uint counterListLength, IntPtr instanceList, ref uint instanceListLength,
        uint detailLevel, uint flags);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? dataSource, UIntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(IntPtr query, string fullCounterPath,
        UIntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format,
        IntPtr counterType, out PdhCounterValue value);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
}
