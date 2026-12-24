using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Gizmo86.Core.Control;

namespace Gizmo86.Desktop;

internal sealed class GameMessageOverlayController : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan ChooserPagePollInterval = TimeSpan.FromMilliseconds(250);
    private const int MaximumMessageLength = 240;
    private const int DefaultDurationSeconds = 6;

    private readonly DispatcherTimer _timer = new() { Interval = PollInterval };
    private readonly DispatcherTimer _chooserPageTimer = new() { Interval = ChooserPagePollInterval };
    private Func<string>? _chooserExecutablePathProvider;
    private GameMessageOverlayWindow? _window;
    private string? _message;
    private DateTime? _expiresAtUtc;
    private TimeSpan _remainingDuration;
    private int _shownProcessId;
    private int _messageProcessId;
    private TimeSpan _messageDuration;
    private PitfallHintArt? _hintArt;
    private string? _hintArtExecutable;

    public GameMessageOverlayController()
    {
        _timer.Tick += (_, _) => UpdateOverlay();
        _chooserPageTimer.Tick += (_, _) => PollItemChooserPageNotice();
    }

    public void WatchItemChooserPages(Func<string> executablePathProvider)
    {
        _chooserExecutablePathProvider = executablePathProvider;
        if (!_chooserPageTimer.IsEnabled) _chooserPageTimer.Start();
    }

    public GizmoControlResponse Show(string? message, int? durationSeconds, string executablePath)
        => ShowCore(message, durationSeconds, executablePath, requirePitfallStyle: false);

    private GizmoControlResponse ShowPitfallStyle(string? message, int? durationSeconds, string executablePath)
        => ShowCore(message, durationSeconds, executablePath, requirePitfallStyle: true);

    private GizmoControlResponse ShowCore(string? message, int? durationSeconds, string executablePath,
        bool requirePitfallStyle)
    {
        if (!OperatingSystem.IsWindows())
            return new(false, "The gameplay message overlay is available on Windows.");
        if (string.IsNullOrWhiteSpace(message))
            return new(false, "Enter a message to display.");
        string normalized = message.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        if (normalized.Length is 0 or > MaximumMessageLength ||
            normalized.Any(character => char.IsControl(character) && character is not '\n' and not '\t'))
            return new(false, $"Message text must be 1 to {MaximumMessageLength} readable characters.");

        int duration = durationSeconds ?? DefaultDurationSeconds;
        if (duration is < 1 or > 30)
            return new(false, "Message duration must be from 1 to 30 seconds.");
        if (!TryFindGameWindow(executablePath, out int processId, out _))
            return new(false, "Pitfall is not running from the selected installation.");

        PitfallHintArt? art = GetHintArt(executablePath, normalized);
        if (requirePitfallStyle && art is null)
            return new(false, "Pitfall's message font and plaque could not be loaded; the page hint was not shown in the wrong style.");
        _message = normalized;
        _messageProcessId = processId;
        _messageDuration = _remainingDuration = TimeSpan.FromSeconds(duration);
        _expiresAtUtc = null;
        _shownProcessId = 0;
        EnsureWindow();
        _window!.SetMessage(normalized, art);
        if (!_timer.IsEnabled) _timer.Start();
        UpdateOverlay();
        string style = art is null ? " standard notice" : " Pitfall style hint";
        return new(true, $"Queued a{style} for {duration} seconds of game focus.");
    }

    private PitfallHintArt? GetHintArt(string executablePath, string text)
    {
        if (!PitfallHintArt.Supports(text)) return null;
        if (string.Equals(_hintArtExecutable, executablePath, StringComparison.OrdinalIgnoreCase))
            return _hintArt;
        try
        {
            PitfallHintArt loaded = PitfallHintArt.Load(executablePath);
            _hintArt?.Dispose();
            _hintArt = loaded;
            _hintArtExecutable = executablePath;
            return loaded;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            Gizmo86.Core.Archives.ArcFormatException or Gizmo86.Core.Textures.TxflException)
        {
            return null;
        }
    }

    public GizmoControlResponse Clear()
    {
        _message = null;
        _expiresAtUtc = null;
        _remainingDuration = TimeSpan.Zero;
        _shownProcessId = 0;
        _timer.Stop();
        if (_window?.IsVisible == true) _window.Hide();
        return new(true, "The gameplay message was cleared.");
    }
    private void EnsureWindow()
    {
        if (_window is not null) return;
        _window = new GameMessageOverlayWindow();
        _window.Closed += (_, _) => _window = null;
    }

    private void PollItemChooserPageNotice()
    {
        if (!OperatingSystem.IsWindows()) return;
        string executablePath = _chooserExecutablePathProvider?.Invoke() ?? "";
        if (!TryFindGameWindow(executablePath, out int processId, out _)) return;

        string? gameDirectory = Path.GetDirectoryName(executablePath);
        if (string.IsNullOrWhiteSpace(gameDirectory)) return;
        string noticePath = Path.Combine(gameDirectory, $"gizmo86-item-page-{processId}.notice");
        string processingPath = noticePath + ".processing";
        if (!File.Exists(noticePath)) return;

        try
        {
            if (File.Exists(processingPath)) File.Delete(processingPath);
            File.Move(noticePath, processingPath);
            DateTime noticeTime = File.GetLastWriteTimeUtc(processingPath);
            string[] fields = File.ReadAllLines(processingPath);
            File.Delete(processingPath);
            if (DateTime.UtcNow - noticeTime > TimeSpan.FromSeconds(5) || fields.Length < 3 ||
                fields[0] is not ("GIZMO86_ITEM_PAGE1" or "GIZMO86_ITEM_PAGE2") ||
                !int.TryParse(fields[1], out int page) || !int.TryParse(fields[2], out int pages) ||
                pages < 2 || page < 1 || page > pages)
                return;

            string message = $"Item page {page} of {pages}";
            _ = ShowPitfallStyle(message, 3, executablePath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // The shim writes this small notice atomically. If it is mid-write or
            // the game folder is temporarily unavailable, the next page change retries.
        }
    }

    private void UpdateOverlay()
    {
        if (_message is null)
        {
            if (_window?.IsVisible == true) _window.Hide();
            _timer.Stop();
            return;
        }

        DateTime now = DateTime.UtcNow;
        if (_expiresAtUtc is DateTime expiry && now >= expiry)
        {
            _message = null;
            _expiresAtUtc = null;
            _remainingDuration = TimeSpan.Zero;
            _shownProcessId = 0;
            if (_window?.IsVisible == true) _window.Hide();
            _timer.Stop();
            return;
        }

        bool hasWindow = TryFindGameWindow(_gameExecutablePath, out int processId, out IntPtr gameWindow);
        if (hasWindow && processId != _messageProcessId)
        {
            Clear();
            return;
        }
        if (!hasWindow || !IsGameForeground(processId) ||
            !TryGetClientArea(gameWindow, out PixelPoint origin, out int width, out int height, out uint dpi))
        {
            PauseCountdown(now);
            _window?.Hide();
            _shownProcessId = 0;
            return;
        }

        if (_remainingDuration <= TimeSpan.Zero)
        {
            _message = null;
            _expiresAtUtc = null;
            _shownProcessId = 0;
            if (_window?.IsVisible == true) _window.Hide();
            _timer.Stop();
            return;
        }

        if (_expiresAtUtc is null || _shownProcessId != processId)
        {
            _expiresAtUtc = now.Add(_remainingDuration);
            _shownProcessId = processId;
        }

        EnsureWindow();
        TimeSpan remaining = _expiresAtUtc.GetValueOrDefault(now) - now;
        double fade = Math.Clamp(Math.Min(remaining.TotalSeconds,
            (_messageDuration - remaining).TotalSeconds) / .25, 0, 1);
        _window!.SetHintOpacity(fade);
        _window.Place(origin, width, height, dpi);
        if (!_window.IsVisible) _window.Show();
    }

    private void PauseCountdown(DateTime now)
    {
        if (_expiresAtUtc is not DateTime activeExpiry) return;
        _remainingDuration = activeExpiry - now;
        if (_remainingDuration < TimeSpan.Zero) _remainingDuration = TimeSpan.Zero;
        _expiresAtUtc = null;
    }
    private string _gameExecutablePath = "";

    private bool TryFindGameWindow(string executablePath, out int processId, out IntPtr window)
    {
        _gameExecutablePath = executablePath;
        processId = 0;
        window = IntPtr.Zero;
        if (string.IsNullOrWhiteSpace(executablePath) || !Path.IsPathRooted(executablePath) ||
            !File.Exists(executablePath))
            return false;

        string expected = Path.GetFullPath(executablePath);
        foreach (Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(expected)))
        {
            using (process)
            {
                try
                {
                    process.Refresh();
                    string actual = Path.GetFullPath(process.MainModule?.FileName ?? "");
                    if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase) ||
                        process.HasExited || process.MainWindowHandle == IntPtr.Zero)
                        continue;
                    processId = process.Id;
                    window = process.MainWindowHandle;
                    return true;
                }
                catch (Exception error) when (error is InvalidOperationException or
                                              System.ComponentModel.Win32Exception or
                                              NotSupportedException)
                {
                    // An inaccessible or exiting process cannot receive an overlay.
                }
            }
        }
        return false;
    }

    private static bool IsGameForeground(int expectedProcessId)
    {
        IntPtr foreground = MessageOverlayNativeMethods.GetForegroundWindow();
        if (foreground == IntPtr.Zero) return false;
        _ = MessageOverlayNativeMethods.GetWindowThreadProcessId(foreground, out uint processId);
        return processId == (uint)expectedProcessId;
    }

    private static bool TryGetClientArea(IntPtr window, out PixelPoint origin, out int width,
        out int height, out uint dpi)
    {
        origin = default;
        width = height = 0;
        dpi = 96;
        if (!MessageOverlayNativeMethods.GetClientRect(window, out MessageOverlayNativeMethods.NativeRect rect)) return false;
        var topLeft = new MessageOverlayNativeMethods.NativePoint { X = rect.Left, Y = rect.Top };
        if (!MessageOverlayNativeMethods.ClientToScreen(window, ref topLeft)) return false;
        width = rect.Right - rect.Left;
        height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0) return false;
        origin = new PixelPoint(topLeft.X, topLeft.Y);
        uint measuredDpi = MessageOverlayNativeMethods.GetDpiForWindow(window);
        if (measuredDpi != 0) dpi = measuredDpi;
        return true;
    }

    public void Dispose()
    {
        _timer.Stop();
        _chooserPageTimer.Stop();
        if (_window is not null)
        {
            _window.Hide();
            _window.Close();
            _window = null;
        }
        _hintArt?.Dispose();
        _hintArt = null;
    }
}

internal sealed class GameMessageOverlayWindow : Window
{
    private const int GwlExStyle = -20;
    private const long WsExTransparent = 0x00000020;
    private const long WsExToolWindow = 0x00000080;
    private const long WsExNoActivate = 0x08000000;
    private readonly TextBlock _text;
    private readonly Border _notice;
    private readonly PitfallHintView _hint = new() { IsVisible = false };

    public GameMessageOverlayWindow()
    {
        _text = new TextBlock
        {
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 24,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            MaxWidth = 900
        };
        _notice = new Border
        {
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Margin = new Thickness(24, 42, 24, 0),
            Padding = new Thickness(26, 16),
            MaxWidth = 980,
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(224, 11, 14, 12)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(230, 205, 167, 91)),
            BorderThickness = new Thickness(1),
            Child = _text
        };
        Content = new Grid
        {
            Background = Brushes.Transparent,
            Children = { _notice, _hint }
        };
        Width = 1280;
        Height = 720;
        WindowStartupLocation = WindowStartupLocation.Manual;
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Opened += (_, _) => ApplyClickThroughStyles();
    }

    public void SetMessage(string message, PitfallHintArt? art)
    {
        _text.Text = message;
        _notice.IsVisible = art is null;
        _hint.IsVisible = art is not null;
        _hint.SetMessage(art, message);
    }

    public void SetHintOpacity(double opacity)
    {
        if (_hint.IsVisible) _hint.Opacity = opacity;
    }

    public void Place(PixelPoint origin, int pixelWidth, int pixelHeight, uint dpi)
    {
        double scale = 96.0 / dpi;
        Position = origin;
        Width = pixelWidth * scale;
        Height = pixelHeight * scale;
    }

    private void ApplyClickThroughStyles()
    {
        if (!OperatingSystem.IsWindows() || TryGetPlatformHandle()?.Handle is not IntPtr handle ||
            handle == IntPtr.Zero) return;

        IntPtr style = IntPtr.Size == 8
            ? MessageOverlayNativeMethods.GetWindowLongPtr(handle, GwlExStyle)
            : new IntPtr(MessageOverlayNativeMethods.GetWindowLong(handle, GwlExStyle));
        long updated = style.ToInt64() | WsExTransparent | WsExToolWindow | WsExNoActivate;
        if (IntPtr.Size == 8)
            _ = MessageOverlayNativeMethods.SetWindowLongPtr(handle, GwlExStyle, new IntPtr(updated));
        else
            _ = MessageOverlayNativeMethods.SetWindowLong(handle, GwlExStyle, unchecked((int)updated));
    }
}

internal static class MessageOverlayNativeMethods
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeRect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativePoint { public int X, Y; }

    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetClientRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll", EntryPoint = "ClientToScreen", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ClientToScreen(IntPtr window, ref NativePoint point);
    [DllImport("user32.dll", ExactSpelling = true)]
    internal static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", ExactSpelling = true, SetLastError = true)]
    internal static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", ExactSpelling = true, SetLastError = true)]
    internal static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", ExactSpelling = true, SetLastError = true)]
    internal static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", ExactSpelling = true, SetLastError = true)]
    internal static extern int SetWindowLong(IntPtr window, int index, int value);
}
