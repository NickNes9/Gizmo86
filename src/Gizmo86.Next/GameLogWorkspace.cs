using System.Text;
using Gizmo86.Core.GameSettings;

sealed partial class Workspace
{
    const int GameLogByteLimit = 512 * 1024;
    TextBox gameLogText = null!;
    Label gameLogStatus = null!;
    Button copyGameLog = null!;
    Button saveGameLog = null!;
    int gameLogRequest;
    readonly Queue<string> pitfallEvents = new();
    readonly string pitfallEventPath = GizmoUserDataPaths.NextFile("pitfall-events.log");
    string? pitfallEventWriteError;

    void LogPitfallEvent(string message)
    {
        // The native helper reports GetTickCount timestamps. Include the same
        // wrapping Windows tick so the two logs can be correlated.
        uint windowsTick = unchecked((uint)Environment.TickCount);
        string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}  [tick={windowsTick}] {message.ReplaceLineEndings(" ")}";
        pitfallEvents.Enqueue(line);
        if (pitfallEvents.Count > 500) pitfallEvents.Dequeue();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(pitfallEventPath)!);
            if (new FileInfo(pitfallEventPath) is { Exists: true, Length: >= GameLogByteLimit })
                File.Move(pitfallEventPath, pitfallEventPath + ".previous", overwrite: true);
            File.AppendAllText(pitfallEventPath, line + Environment.NewLine);
            pitfallEventWriteError = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            pitfallEventWriteError = error.Message;
        }
        if (route == "Session log") _ = RefreshGameLogAsync();
    }

    void OpenGameLog(TableLayoutPanel table)
    {
        pageHost.AutoScroll = false;
        table.SuspendLayout();
        table.AutoSize = false;
        table.Dock = DockStyle.Fill;
        table.RowStyles.Clear();
        gameLogStatus = new Label { AutoSize = true, ForeColor = Muted,
            Margin = new(3, 8, 3, 8), UseMnemonic = false };
        int statusRow = table.RowCount++;
        table.Controls.Add(gameLogStatus, 0, statusRow);
        table.SetColumnSpan(gameLogStatus, 2);
        gameLogText = new V3TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            MinimumSize = Size.Empty, ScrollBars = ScrollBars.Both, WordWrap = false, BackColor = PanelColor, ForeColor = Ink,
            Font = new("Consolas", 10), AccessibleName = "Pitfall game log" };
        int logRow = table.RowCount++;
        table.Controls.Add(gameLogText, 0, logRow);
        table.SetColumnSpan(gameLogText, 2);
        copyGameLog = ButtonFor("Copy log", () =>
        {
            try { Clipboard.SetText(gameLogText.Text); }
            catch (System.Runtime.InteropServices.ExternalException)
            { gameLogStatus.Text = "The clipboard is busy. Try again in a moment."; }
        });
        copyGameLog.Enabled = false;
        saveGameLog = ButtonFor("Save log…", SaveGameLog);
        saveGameLog.Enabled = false;
        var logActions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
        logActions.Controls.Add(copyGameLog);
        logActions.Controls.Add(saveGameLog);
        int actionRow = table.RowCount++;
        table.Controls.Add(logActions, 0, actionRow);
        table.SetColumnSpan(logActions, 2);
        for (int row = 0; row < table.RowCount; row++)
            table.RowStyles.Add(new RowStyle(row == logRow ? SizeType.Percent : SizeType.AutoSize,
                row == logRow ? 100 : 0));
        table.ResumeLayout(true);
        var refresh = new System.Windows.Forms.Timer { Interval = 2000 };
        refresh.Tick += (_, _) => { if (route == "Session log") _ = RefreshGameLogAsync(); };
        table.Disposed += (_, _) => refresh.Dispose();
        refresh.Start();
    }

    void SaveGameLog()
    {
        string snapshot = gameLogText.Text;
        if (snapshot.Length == 0) return;
        using var dialog = new SaveFileDialog
        {
            Filter = "Text log (*.txt)|*.txt",
            DefaultExt = "txt",
            FileName = $"Gizmo86-playtest-{DateTime.Now:yyyyMMdd-HHmmss}.txt"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            string version = System.Reflection.CustomAttributeExtensions
                .GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(
                    typeof(Workspace).Assembly)?.InformationalVersion ?? Application.ProductVersion;
            File.WriteAllText(dialog.FileName,
                $"Gizmo86 {version}{Environment.NewLine}Exported {DateTimeOffset.Now:O}{Environment.NewLine}{Environment.NewLine}{snapshot}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            gameLogStatus.Text = $"Could not save the log. {error.Message}";
        }
    }

    async Task RefreshGameLogAsync()
    {
        int request = ++gameLogRequest;
        string events = await Task.Run(ReadPitfallEvents);
        if (IsDisposed || route != "Session log" || request != gameLogRequest) return;
        if (events.Length == 0 || pitfallEventWriteError is not null)
            events = string.Join("\r\n", pitfallEvents);
        if (pitfallEventWriteError is { } errorMessage)
            events += $"\r\nCould not save the event log: {errorMessage}";
        if (install?.IsPlausible != true)
        {
            ShowLog(events, "Choose a Windows Pitfall installation to include the native log.");
            return;
        }

        string path = DisplayShim.LogPath(install.GameDirectory);
        try
        {
            var (contents, truncated) = await Task.Run(() => ReadGameLog(path));
            if (IsDisposed || route != "Session log" || request != gameLogRequest ||
                install is null || path != DisplayShim.LogPath(install.GameDirectory)) return;
            ShowLog($"Gizmo session events · {pitfallEventPath}\r\n{events}\r\n\r\nPitfall helper log\r\n{contents}",
                truncated ? $"Showing the latest 512 KB of the helper log · {path}" : path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (IsDisposed || route != "Session log" || request != gameLogRequest ||
                install is null || path != DisplayShim.LogPath(install.GameDirectory)) return;
            ShowLog(events, error is FileNotFoundException or DirectoryNotFoundException
                ? $"No log yet. Launch Pitfall from Gizmo; new session events will appear here automatically.\r\n{path}"
                : $"Could not read the log. {error.Message}");
        }
    }

    string ReadPitfallEvents()
    {
        try { return ReadGameLog(pitfallEventPath).Contents; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return ""; }
    }

    void ShowLog(string contents, string status)
    {
        gameLogStatus.Text = status;
        if (gameLogText.Text != contents)
        {
            gameLogText.Text = contents;
            gameLogText.SelectionStart = gameLogText.TextLength;
            gameLogText.ScrollToCaret();
        }
        copyGameLog.Enabled = contents.Length > 0;
        saveGameLog.Enabled = copyGameLog.Enabled;
    }

    static (string Contents, bool Truncated) ReadGameLog(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        long length = stream.Length;
        bool truncated = length > GameLogByteLimit;
        stream.Position = Math.Max(0, length - GameLogByteLimit);
        byte[] bytes = new byte[(int)Math.Min(length, GameLogByteLimit)];
        int read = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        int start = truncated ? Array.IndexOf(bytes, (byte)'\n', 0, read) + 1 : 0;
        if (truncated && start == 0) start = read;
        string contents = Encoding.UTF8.GetString(bytes, start, read - start).TrimStart('\uFEFF');
        return (contents.ReplaceLineEndings("\r\n"), truncated);
    }
}
