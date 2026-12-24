using System.Diagnostics;
using System.Runtime.InteropServices;
using Gizmo86.Core.GameSettings;

sealed partial class Workspace
{
    readonly HintOverlay messageOverlay = new();

    void AddMessageInput(TableLayoutPanel table)
    {
        var message = new V3TextBox
        {
            MaxLength = 240,
            Width = Dips(320),
            AccessibleName = "Tutorial message",
            AccessibleDescription = "Message text using characters supported by Pitfall's hint font."
        };
        var actions = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = true,
            Dock = DockStyle.Top,
            Margin = new Padding(0)
        };
        actions.Controls.Add(message);
        actions.Controls.Add(ButtonFor("Send message", () =>
        {
            if (install?.IsPlausible != true || processId is not int pid)
            {
                Set("Message status", "Launch Pitfall first.");
                return;
            }
            string text = message.Text.Trim();
            if (text.Length == 0) return;
            if (!PitfallHintArt.Supports(text)) { Set("Message status", "Use characters supported by Pitfall's hint font."); return; }

            try
            {
                messageOverlay.Queue(pid, PitfallExecutablePath, text);
                message.Clear();
                Set("Message status", "Queued. Switch to Pitfall to see the hint.");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or
                Gizmo86.Core.Archives.ArcFormatException or Gizmo86.Core.Textures.TxflException)
            { Set("Message status", error.Message); }
        }, Dips(125)));
        actions.Controls.Add(ButtonFor("Clear", messageOverlay.Clear, Dips(80)));
        int row = table.RowCount++;
        table.Controls.Add(new Label
        {
            Text = "Message",
            AutoSize = true,
            ForeColor = Muted,
            Margin = new Padding(0, Dips(8), Dips(12), Dips(8))
        }, 0, row);
        table.Controls.Add(actions, 1, row);
    }
}

sealed class HintOverlay : Form
{
    readonly System.Windows.Forms.Timer clock = new() { Interval = 100 };
    PitfallHintArt? art;
    string? source;
    string message = "";
    Bitmap? bitmap;
    Size lastSize;
    int pid;
    long previousTick;
    TimeSpan shown;

    public HintOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        clock.Tick += (_, _) => UpdateHint();
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x080800A0; // layered, transparent, tool window, no activation
            return parameters;
        }
    }

    public void Queue(int processId, string path, string text)
    {
        if (source != path || art is null)
        {
            var next = PitfallHintArt.Load(path);
            art?.Dispose();
            art = next;
            source = path;
        }
        Clear();
        pid = processId;
        message = text;
        clock.Start();
    }

    public void Clear()
    {
        clock.Stop();
        previousTick = 0;
        shown = TimeSpan.Zero;
        if (Visible) Hide();
        bitmap?.Dispose();
        bitmap = null;
    }

    void UpdateHint()
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited) { Clear(); return; }
            IntPtr foreground = GetForegroundWindow();
            GetWindowThreadProcessId(foreground, out uint focused);
            var origin = new NativePoint();
            if (focused != pid || !GetClientRect(foreground, out var rect) ||
                !ClientToScreen(foreground, ref origin) || rect.Right < 64 || rect.Bottom < 64)
            {
                previousTick = 0;
                if (Visible) Hide();
                return;
            }
            long now = Stopwatch.GetTimestamp();
            if (previousTick != 0) shown += Stopwatch.GetElapsedTime(previousTick, now);
            previousTick = now;
            if (shown >= TimeSpan.FromSeconds(6)) { Clear(); return; }
            var size = new Size(rect.Right, rect.Bottom);
            if (bitmap is null || lastSize != size)
            {
                bitmap?.Dispose();
                bitmap = art!.Draw(message, size);
                lastSize = size;
            }
            int left = origin.X + (size.Width - bitmap.Width) / 2;
            int top = origin.Y + (int)(size.Height * .925) - bitmap.Height;
            double fade = Math.Clamp(Math.Min(shown.TotalSeconds, 6 - shown.TotalSeconds) / .25, 0, 1);
            PlaceBitmap(bitmap, left, top, (byte)(fade * 255));
            if (!Visible) Show();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { Clear(); }
    }

    void PlaceBitmap(Bitmap image, int x, int y, byte opacity)
    {
        IntPtr memory = CreateCompatibleDC(IntPtr.Zero);
        IntPtr raster = image.GetHbitmap(Color.FromArgb(0));
        IntPtr original = SelectObject(memory, raster);
        try
        {
            var dst = new NativePoint { X = x, Y = y };
            var size = new NativePoint { X = image.Width, Y = image.Height };
            var src = new NativePoint();
            uint blend = ((uint)opacity << 16) | 0x01000000u;
            _ = UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, memory, ref src, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(memory, original);
            DeleteObject(raster);
            DeleteDC(memory);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            clock.Dispose();
            bitmap?.Dispose();
            art?.Dispose();
        }
        base.Dispose(disposing);
    }

    internal static bool IsForeground(int target)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint foregroundPid);
        return foregroundPid == target;
    }

    [StructLayout(LayoutKind.Sequential)] struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr handle, out NativeRect rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr handle, ref NativePoint point);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr handle, IntPtr destinationDc,
        ref NativePoint destination, ref NativePoint size, IntPtr sourceDc, ref NativePoint source,
        uint colorKey, ref uint blend, uint flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr source);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
}
