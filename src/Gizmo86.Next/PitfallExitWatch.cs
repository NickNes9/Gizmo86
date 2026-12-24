using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

internal enum PitfallProcessState { Unknown, Running, Exited }
internal enum PitfallCloseProgress { Idle, Confirm, Queued, StillRunning }
internal enum PitfallExitAction { Confirm, Posted, AlreadyPosted, NoWindow, WindowNotResponding, ProcessUnavailable, PostFailed }

internal readonly record struct PitfallProcessObservation(PitfallProcessState State, uint? ExitCode);
internal readonly record struct PitfallExitReply(PitfallExitAction Action, int Error = 0);

internal sealed class PitfallCloseRequest
{
    static readonly TimeSpan ConfirmationLimit = TimeSpan.FromSeconds(20);
    static readonly TimeSpan WaitNotice = TimeSpan.FromSeconds(8);
    long? confirmAt;
    public long? QueuedAt { get; private set; }

    public PitfallCloseProgress GetProgress(long now) => QueuedAt is long queued
        ? Stopwatch.GetElapsedTime(queued, now) >= WaitNotice
            ? PitfallCloseProgress.StillRunning : PitfallCloseProgress.Queued
        : confirmAt is long asked && Stopwatch.GetElapsedTime(asked, now) < ConfirmationLimit
            ? PitfallCloseProgress.Confirm : PitfallCloseProgress.Idle;

    // Consumes a live confirmation, or starts one instead of posting. Never
    // permits another request once Windows has accepted one for this process.
    public bool CanPost(long now)
    {
        if (QueuedAt is not null) return false;
        if (GetProgress(now) == PitfallCloseProgress.Confirm)
        {
            confirmAt = null;
            return true;
        }
        confirmAt = now;
        return false;
    }

    public bool CancelConfirmation(long now)
    {
        if (GetProgress(now) != PitfallCloseProgress.Confirm) return false;
        confirmAt = null;
        return true;
    }

    public void MarkQueued(long now) => QueuedAt ??= now;
}

/// <summary>A path-verified and waitable process reference, held while Pitfall lives.</summary>
internal sealed class PitfallExitWatch : IDisposable
{
    const uint ObserveAccess = 0x00101000; // SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION
    const uint WaitSignaled = 0;
    const uint WaitTimeout = 258;
    const uint WmClose = 0x0010;

    readonly SafeProcessHandle handle;
    readonly PitfallCloseRequest close = new();
    public int ProcessId { get; }
    public string ExecutablePath { get; }
    public long? QueuedAt => close.QueuedAt;

    private PitfallExitWatch(int processId, string executablePath, SafeProcessHandle handle)
    {
        ProcessId = processId;
        ExecutablePath = executablePath;
        this.handle = handle;
    }

    public static PitfallExitWatch? TryOpen(int processId, string expectedPath)
    {
        SafeProcessHandle handle = OpenProcess(ObserveAccess, false, processId);
        try
        {
            if (handle.IsInvalid || WaitForSingleObject(handle, 0) != WaitTimeout)
                return null;
            var path = new StringBuilder(32768);
            uint length = (uint)path.Capacity;
            if (!QueryFullProcessImageName(handle, 0, path, ref length) || length == 0 ||
                !string.Equals(Path.GetFullPath(path.ToString()), Path.GetFullPath(expectedPath),
                    StringComparison.OrdinalIgnoreCase))
                return null;
            var watch = new PitfallExitWatch(processId, Path.GetFullPath(expectedPath), handle);
            handle = null!; // ownership transferred
            return watch;
        }
        finally { handle?.Dispose(); }
    }

    public bool Matches(string path) =>
        string.Equals(ExecutablePath, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase);

    public PitfallProcessObservation Observe()
    {
        uint state = WaitForSingleObject(handle, 0);
        return state switch
        {
            WaitTimeout => new(PitfallProcessState.Running, null),
            WaitSignaled => new(PitfallProcessState.Exited,
                GetExitCodeProcess(handle, out uint exitCode) ? exitCode : null),
            _ => new(PitfallProcessState.Unknown, null)
        };
    }

    public PitfallCloseProgress GetProgress(long now) => close.GetProgress(now);
    public bool CancelConfirmation(long now) => close.CancelConfirmation(now);

    // Windows window responsiveness and game process lifetime are independent.
    public bool IsWindowNotResponding(IntPtr window, Func<IntPtr, bool>? windowIsHung = null)
    {
        if (Observe().State != PitfallProcessState.Running || window == IntPtr.Zero ||
            GetWindowThreadProcessId(window, out uint owner) == 0 || owner != (uint)ProcessId)
            return false;
        return (windowIsHung ?? IsHungAppWindow)(window);
    }

    public PitfallExitReply RequestClose(long now, Func<IntPtr> getMainWindow, Func<IntPtr, bool>? windowIsHung = null)
    {
        if (Observe().State != PitfallProcessState.Running)
            return new(PitfallExitAction.ProcessUnavailable);
        if (QueuedAt is not null) return new(PitfallExitAction.AlreadyPosted);
        if (!close.CanPost(now)) return new(PitfallExitAction.Confirm);

        IntPtr window = getMainWindow();
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out uint owner) == 0 ||
            owner != (uint)ProcessId)
            return new(PitfallExitAction.NoWindow);
        if (Observe().State != PitfallProcessState.Running)
            return new(PitfallExitAction.ProcessUnavailable);
        // Don't leave a close queued behind a known stall: it could take effect
        // unexpectedly after recovery. This snapshot cannot predict a later hang.
        if ((windowIsHung ?? IsHungAppWindow)(window))
            return new(PitfallExitAction.WindowNotResponding);
        // Asynchronous; no SendMessage, wait for the window, or terminate backup.
        if (!PostMessage(window, WmClose, IntPtr.Zero, IntPtr.Zero))
            return new(PitfallExitAction.PostFailed, Marshal.GetLastWin32Error());
        close.MarkQueued(Stopwatch.GetTimestamp());
        return new(PitfallExitAction.Posted);
    }

    public void Dispose() => handle.Dispose();

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", ExactSpelling = true,
        CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll")]
    static extern bool IsHungAppWindow(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "PostMessageW", ExactSpelling = true, SetLastError = true)]
    static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
