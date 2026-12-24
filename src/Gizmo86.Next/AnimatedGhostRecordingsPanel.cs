using System.Globalization;
using Gizmo86.Core.Gameplay;
using Gizmo86.Desktop.ViewModels;

/// <summary>Inline inspection and practice editing of portable recordings, without arming the game renderer.</summary>
internal sealed class AnimatedGhostRecordingsPanel : TableLayoutPanel
{
    private const int TimelineSteps = 100_000;
    private const string FileFilter = "Gizmo86 animated ghost (*.gzg)|*.gzg|All files (*.*)|*.*";
    private readonly ComboBox _visits = VisitPicker("Recorded level visit");
    private readonly ComboBox _takeVisits = VisitPicker("Retake level visit");
    private readonly V3Slider _seek = new()
    {
        Minimum = 0, Maximum = TimelineSteps, SmallChange = 100,
        LargeChange = 1000, Height = 28, AutoSize = false, Dock = DockStyle.Fill,
        AccessibleName = "Scrub the selected level visit"
    };
    private readonly Label _elapsed = StatusLabel("00:00");
    private readonly Label _duration = StatusLabel("00:00");
    private readonly TableLayoutPanel _transport = CreateTransportRow();
    private readonly Label _source = StatusLabel("No animated recording open.");
    private readonly Label _frame = StatusLabel();
    private readonly Label _retakeName = StatusLabel("Choose a recording with the visit you want to use.");
    private readonly Label _status = StatusLabel();
    private readonly Button _open = ActionButton("Open recording");
    private readonly Button _practiceToggle = ActionButton("Practice edits");
    private readonly Button _pickRetake = ActionButton("Open retake");
    private readonly Button _replace = ActionButton("Replace selected visit");
    private readonly Button _append = ActionButton("Append retake visit");
    private readonly Button _export = ActionButton("Save copy");
    private readonly Button _discardAndOpen = ActionButton("Discard edits and open");
    private readonly Button _keepEditing = ActionButton("Keep editing");
    private readonly TableLayoutPanel _details = CreateColumn();
    private readonly TableLayoutPanel _practice = CreateColumn();
    private readonly TableLayoutPanel _discardPrompt = CreateColumn();
    private readonly Font _headingFont;
    private readonly Color _error = V3UiTheme.Error;
    private AnimatedGhostFileTimeline? _timeline;
    private AnimatedGhostFileTimeline? _retake;
    private string _baseName = "";
    private bool _unsaved;
    private bool _busy;
    private bool _practiceOpen;
    private bool _discardPromptOpen;

    internal AnimatedGhostRecordingsPanel()
    {
        AccessibleName = "Animated recordings";
        TabStop = false;
        BackColor = V3UiTheme.Surface;
        ForeColor = V3UiTheme.Text;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Dock = DockStyle.Top;
        Margin = new Padding(0, 0, 0, V3UiTheme.Dips(this, 12));
        Padding = new Padding(V3UiTheme.Dips(this, 12));

        _headingFont = V3UiTheme.CreateFont(12, FontStyle.Bold);
        Label heading = StatusLabel("Animated recordings");
        heading.Font = _headingFont;
        Label guidance = StatusLabel("Inspect or edit a saved .gzg file. Live animated recording and playback are not available yet.");
        guidance.ForeColor = V3UiTheme.Muted;
        Label discardNote = StatusLabel("This practice copy has not been exported. Discard its edits before opening another file?");
        discardNote.ForeColor = V3UiTheme.Muted;
        Label practiceHint = StatusLabel("Make a separate practice copy. The original and retake are not changed.");
        practiceHint.ForeColor = V3UiTheme.Muted;

        Add(this, heading);
        Add(this, guidance);
        Add(this, Actions(_open, _practiceToggle, _export));
        Add(this, _discardPrompt);
        Add(_discardPrompt, discardNote);
        Add(_discardPrompt, Actions(_discardAndOpen, _keepEditing));
        Add(this, _source);
        Add(this, _details);
        Add(_details, StatusLabel("Level visit"));
        Add(_details, _visits);
        Add(_details, _transport);
        _transport.Controls.Add(_elapsed, 0, 0);
        _transport.Controls.Add(_seek, 1, 0);
        _transport.Controls.Add(_duration, 2, 0);
        Add(_details, _frame);
        Add(this, _practice);
        Add(_practice, practiceHint);
        Add(_practice, Actions(_pickRetake));
        Add(_practice, _retakeName);
        Add(_practice, _takeVisits);
        Add(_practice, Actions(_replace, _append));
        _status.ForeColor = V3UiTheme.Muted;
        Add(this, _status);

        SizeChanged += (_, _) => WrapLongLabels(guidance, discardNote, practiceHint, _source, _retakeName, _frame, _status);
        _open.Click += async (_, _) => await PickFileAsync(isRetake: false);
        _discardAndOpen.Click += async (_, _) => await PickFileAsync(isRetake: false, discardEdits: true);
        _keepEditing.Click += (_, _) => { HideDiscardPrompt(); _open.Focus(); };
        _practiceToggle.Click += (_, _) =>
        {
            _practiceOpen = !_practiceOpen;
            RefreshButtons();
        };
        _pickRetake.Click += async (_, _) => await PickFileAsync(isRetake: true);
        _replace.Click += async (_, _) => await EditAsync(append: false);
        _append.Click += async (_, _) => await EditAsync(append: true);
        _export.Click += async (_, _) => await ExportAsync();
        V3UiTheme.ApplyPage(this);
        _visits.SelectedIndexChanged += (_, _) =>
        {
            _seek.Value = 0;
            RefreshPreview();
            RefreshButtons();
        };
        _takeVisits.SelectedIndexChanged += (_, _) => RefreshButtons();
        _seek.ValueChanged += (_, _) => RefreshPreview();
        RefreshButtons();
        RefreshPreview();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _timeline = _retake = null;
            _headingFont.Dispose();
        }
    }

    private async Task PickFileAsync(bool isRetake, bool discardEdits = false)
    {
        if (_busy || IsDisposed) return;
        if (!isRetake && _unsaved && !discardEdits)
        {
            _discardPromptOpen = true;
            RefreshButtons();
            _keepEditing.Focus();
            return;
        }

        using var picker = new OpenFileDialog
        {
            Filter = FileFilter,
            CheckFileExists = true,
            Title = isRetake ? "Choose a compatible animated take" : "Open an animated ghost recording"
        };
        if (picker.ShowDialog((IWin32Window?)FindForm() ?? this) != DialogResult.OK) return;
        await LoadRecordingAsync(picker.FileName, isRetake);
    }

    internal Task LoadRecordingAsync(string path, bool isRetake = false) =>
        RunFileOperationAsync(async () =>
        {
            AnimatedGhostFileTimeline opened = await Task.Run(() => AnimatedGhostFileWorkflow.Open(path));
            if (IsDisposed) return;
            if (isRetake)
            {
                _retake = opened;
                _retakeName.Text = Path.GetFileName(path);
                SetVisitChoices(_takeVisits, opened, 0);
                SetStatus("Choose a visit from the retake, then replace or append it.");
                return;
            }

            _baseName = Path.GetFileName(path);
            _unsaved = false;
            _practiceOpen = false;
            _discardPromptOpen = false;
            _retake = null;
            _takeVisits.Items.Clear();
            _retakeName.Text = "Choose a recording with the visit you want to use.";
            LoadTimeline(opened, 0);
            SetStatus("");
        });

    internal async Task EditAsync(bool append)
    {
        if (_timeline is not { } timeline || _retake is not { } take ||
            _visits.SelectedIndex < 0 || _takeVisits.SelectedIndex < 0) return;

        int targetIndex = _visits.SelectedIndex;
        int visitNumber = timeline.Run.Visits[targetIndex].VisitNumber;
        int takeVisitNumber = take.Run.Visits[_takeVisits.SelectedIndex].VisitNumber;
        await RunFileOperationAsync(async () =>
        {
            AnimatedGhostFileTimeline edited = await Task.Run(() => append
                ? timeline.AppendVisit(take, takeVisitNumber)
                : timeline.ReplaceVisit(visitNumber, take, takeVisitNumber));
            if (IsDisposed) return;
            _unsaved = true;
            LoadTimeline(edited, append ? edited.Run.Visits.Length - 1 : targetIndex);
            SetStatus("Practice copy edited. Export to a new file to keep it.");
        });
    }

    private async Task ExportAsync()
    {
        if (_busy || _timeline is not { } timeline) return;
        using var picker = new SaveFileDialog
        {
            Filter = "Gizmo86 animated ghost (*.gzg)|*.gzg",
            DefaultExt = "gzg", AddExtension = true, CheckPathExists = true, OverwritePrompt = false,
            FileName = timeline.Run.IsPracticeCopy ? "edited-practice-ghost.gzg" : "animated-ghost-copy.gzg",
            Title = "Export an animated ghost to a new file"
        };
        if (picker.ShowDialog((IWin32Window?)FindForm() ?? this) != DialogResult.OK) return;
        string path = picker.FileName;
        await RunFileOperationAsync(async () =>
        {
            await Task.Run(() => AnimatedGhostFileWorkflow.ExportNew(path, timeline.Run));
            if (IsDisposed) return;
            _unsaved = false;
            HideDiscardPrompt();
            RefreshOverview();
            SetStatus($"Exported {Path.GetFileName(path)}. The source files were not modified.");
        });
    }

    private async Task RunFileOperationAsync(Func<Task> action)
    {
        if (_busy || IsDisposed) return;
        _busy = true;
        SetStatus("Working.");
        RefreshButtons();
        try { await action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException or NotSupportedException)
        {
            if (!IsDisposed) SetStatus(error.Message, isError: true);
        }
        finally
        {
            _busy = false;
            if (!IsDisposed) RefreshButtons();
        }
    }

    private void LoadTimeline(AnimatedGhostFileTimeline timeline, int selected)
    {
        _timeline = timeline;
        RefreshOverview();
        SetVisitChoices(_visits, timeline, selected);
        RefreshPreview();
    }

    private void RefreshOverview()
    {
        if (_timeline is not { } timeline) return;
        string label = timeline.Run.IsPracticeCopy ? "Edited practice ghost" : "Captured performance";
        int count = timeline.Run.Visits.Length;
        _source.Text = $"{_baseName}  |  {label}  |  {count} {(count == 1 ? "visit" : "visits")}  |  " +
            $"{FormatTime(timeline.Run.DurationTicks)}{(_unsaved ? "  |  Not exported" : "")}";
    }

    private void RefreshButtons()
    {
        bool loaded = _timeline is not null;
        bool ready = !_busy && loaded;
        bool hasVisit = ready && _visits.SelectedIndex >= 0;
        bool hasTake = _retake is not null;
        _details.Visible = loaded;
        _practiceToggle.Visible = _export.Visible = loaded;
        _practice.Visible = loaded && _practiceOpen;
        _practiceToggle.Text = _practiceOpen ? "Hide practice edits" : "Practice edits";
        _discardPrompt.Visible = _discardPromptOpen;
        _takeVisits.Visible = _replace.Visible = _append.Visible = hasTake;
        _visits.Enabled = ready;
        _seek.Enabled = hasVisit;
        _open.Enabled = _discardAndOpen.Enabled = _keepEditing.Enabled = !_busy;
        _practiceToggle.Enabled = _export.Enabled = _pickRetake.Enabled = ready;
        _takeVisits.Enabled = ready && hasTake;
        _replace.Enabled = _append.Enabled = hasVisit && hasTake && _takeVisits.SelectedIndex >= 0;
    }

    private void HideDiscardPrompt()
    {
        _discardPromptOpen = false;
        RefreshButtons();
    }

    private void SetStatus(string message, bool isError = false)
    {
        _status.Text = message;
        _status.Visible = message.Length != 0;
        _status.ForeColor = isError ? _error : V3UiTheme.Muted;
    }

    private void RefreshPreview()
    {
        if (_timeline is not { } timeline || _visits.SelectedIndex < 0)
        {
            _elapsed.Text = _duration.Text = "—";
            _transport.AccessibleDescription = "Open a recording and select a level visit to inspect its timeline.";
            _frame.Text = "";
            return;
        }
        int index = _visits.SelectedIndex;
        AnimatedGhostVisit visit = timeline.Run.Visits[index];
        long elapsed = visit.DurationTicks * _seek.Value / TimelineSteps;
        _elapsed.Text = FormatTransportTime(elapsed);
        _duration.Text = FormatTransportTime(visit.DurationTicks);
        _transport.AccessibleDescription = $"{_elapsed.Text} elapsed of {_duration.Text}. Scrub to inspect a captured pose.";
        if (!timeline.TryPreview(index, elapsed, out var frame))
        {
            _frame.Text = "No captured pose at this time.";
            return;
        }
        var root = frame.RootTransform.Translation;
        _frame.Text = $"Captured at {FormatTime(frame.ElapsedTicks)}  |  {frame.Rig.BoneCount} bones\n" +
            $"Character {frame.Rig.CharacterKey:X8}  |  Model {frame.Rig.ModelKey:X8}  |  Rig {frame.Rig.RigKey:X8}\n" +
            $"Recorded root X {root.X:0.00}   Y {root.Y:0.00}   Z {root.Z:0.00}";
    }

    private void WrapLongLabels(params Label[] labels)
    {
        int maxWidth = Math.Max(160, ClientSize.Width - Padding.Horizontal - 10);
        foreach (Label label in labels)
            if (label.MaximumSize.Width != maxWidth) label.MaximumSize = new Size(maxWidth, 0);
    }

    private static void SetVisitChoices(ComboBox picker, AnimatedGhostFileTimeline timeline, int selected)
    {
        picker.BeginUpdate();
        try
        {
            picker.Items.Clear();
            picker.Items.AddRange(timeline.Run.Visits.Select(visit =>
                (object)$"{visit.VisitNumber}. {PcLevelNames.Resolve(visit.LevelCrc)}  |  {FormatTime(visit.DurationTicks)}").ToArray());
            if (picker.Items.Count != 0) picker.SelectedIndex = selected;
        }
        finally { picker.EndUpdate(); }
    }

    private static string FormatTime(long ticks)
    {
        if (ticks is > 0 and < TimeSpan.TicksPerMillisecond)
            return string.Create(CultureInfo.InvariantCulture, $"{ticks / 10d:0.#} us");
        TimeSpan time = TimeSpan.FromTicks(ticks);
        return string.Create(CultureInfo.InvariantCulture,
            $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds:000}");
    }

    private static string FormatTransportTime(long ticks)
    {
        TimeSpan time = TimeSpan.FromTicks(ticks);
        return time.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalMinutes:00}:{time.Seconds:00}");
    }

    private static ComboBox VisitPicker(string title) => new V3ComboBox
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, AccessibleName = title
    };

    private static Button ActionButton(string title) => new()
    {
        Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(6, 4, 6, 4), UseMnemonic = false
    };

    private static Label StatusLabel(string text = "") => new()
    {
        Text = text, AutoSize = true, MaximumSize = new Size(500, 0), Padding = new Padding(0, 3, 0, 3)
    };

    private static TableLayoutPanel CreateColumn()
    {
        var column = new TableLayoutPanel
        {
            ColumnCount = 1, Dock = DockStyle.Top, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty
        };
        column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return column;
    }

    private static TableLayoutPanel CreateTransportRow()
    {
        var row = new TableLayoutPanel
        {
            ColumnCount = 3, RowCount = 1, Dock = DockStyle.Top,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0, 3, 0, 3)
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return row;
    }

    private static void Add(TableLayoutPanel container, Control control)
    {
        int row = container.RowCount++;
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.Controls.Add(control, 0, row);
    }

    private static FlowLayoutPanel Actions(params Button[] buttons)
    {
        var panel = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top,
            WrapContents = true, Margin = Padding.Empty
        };
        panel.Controls.AddRange(buttons);
        return panel;
    }
}
