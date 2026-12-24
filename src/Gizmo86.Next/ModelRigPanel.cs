using System.Diagnostics;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;
using Gizmo86.Next;
sealed class ModelRigPanel : UserControl
{
    static readonly double[] PlaybackRates = [0.25, 0.5, 1, 2, 4, 8, 12, 16];
    const int PreviewFramesPerSecond = 60;
    sealed record AnimationBrowserItem(ArcEntry Entry, long? FrameCount);
    internal readonly record struct BoneRow(int Index, string Name, int Depth, bool HasChildren, bool Expanded);
    internal IReadOnlyList<BoneRow> BoneRows { get; private set; } = [];
    internal int? SelectedBone { get; private set; }
    readonly Dictionary<int, TreeNode> boneNodes = [];
    readonly List<TreeNode> boneRoots = [];
    readonly TextBox filter = new() { Dock = DockStyle.Top, PlaceholderText = "Filter animations", AccessibleName = "Filter animations" };
    readonly ListView animations = new() { Dock = DockStyle.Fill, View = View.Details,
        FullRowSelect = true, MultiSelect = false, HideSelection = false,
        HeaderStyle = ColumnHeaderStyle.Nonclickable, AccessibleName = "Animations" };
    readonly Label status = new() { Dock = DockStyle.Bottom, Height = 28, AutoEllipsis = true };
    readonly CheckBox skeleton = new V3CheckBox { Text = "Show skeleton", AutoSize = true };
    readonly CheckBox loop = new V3CheckBox { Text = "Loop", AutoSize = true, Enabled = false };
    readonly ComboBox playbackRate = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 78,
        AccessibleName = "Animation playback speed", Enabled = false };
    readonly Label playbackRateLabel = new() { Text = "Speed", AutoSize = true, Margin = new(5, 8, 0, 0) };
    readonly NumericUpDown exactFrame = new() { Minimum = 1, Maximum = 1, Value = 1, Width = 62,
        AccessibleName = "Animation frame number", Enabled = false };
    readonly Label exactFrameLabel = new() { Text = "Frame", AutoSize = true, Margin = new(5, 8, 0, 0) };
    readonly V3Slider seek = new() { Minimum = 0, Maximum = 0, Width = 166, Enabled = false,
        AccessibleName = "Animation frame position" };
    readonly Label frameLabel = new() { Text = "No clip loaded", AutoSize = true, Margin = new(5, 8, 5, 0) };
    readonly Button play = new() { Text = "Play", AutoSize = true, Enabled = false };
    readonly Button loadClip = new() { Text = "Load clip", AutoSize = true, Dock = DockStyle.Bottom };
    readonly System.Windows.Forms.Timer pulse = new() { Interval = 16 };
    readonly ToolTip controlTips = new();
    readonly CancellationTokenSource lifetime = new();
    readonly AnimationPreviewSession<AnimationClip, AnimationClipChannelData> preview = new();
    readonly string animationArchive;
    readonly ModelViewport viewport;
    readonly string? preferredAnimationName;
    ModelSurface? model;
    CharacterRig? targetRig;
    ArcEntry[] clips = [];
    readonly Dictionary<ArcEntry, long> previewFrameCounts = [];
    double previewPosition;
    bool rendering;
    bool seekPending;
    bool changingExactFrame;
    bool closing;

    public ModelRigPanel(ModelViewport viewport, ModelSurface surface, ArcEntry entry, string data, Action close,
        string? preferredAnimationName = null)
    {
        this.viewport = viewport;
        this.preferredAnimationName = preferredAnimationName;
        animationArchive = Path.Combine(data, "animatio.arc");
        var animationPage = new Panel { Dock = DockStyle.Fill, BackColor = V3UiTheme.Panel };
        animations.Columns.Add("Animation", 300, HorizontalAlignment.Left);
        animations.Columns.Add("Frames", 72, HorizontalAlignment.Right);
        animations.SizeChanged += (_, _) => FitAnimationColumns();
        animationPage.Controls.Add(animations);
        animationPage.Controls.Add(filter);
        animationPage.Controls.Add(loadClip);
        var resizeGrip = new Panel
        {
            Dock = DockStyle.Top,
            Height = Math.Max(8, (int)Math.Ceiling(8 * DeviceDpi / 96d)),
            BackColor = V3UiTheme.Raised,
            Cursor = Cursors.SizeNS,
            TabStop = true,
            AccessibleName = "Resize animation and skeleton tray",
            AccessibleDescription = "Drag up or down to resize the animation list. Focus and use the arrow keys to adjust it by 16 DIPs."
        };
        resizeGrip.AccessibleRole = AccessibleRole.Grip;
        Point resizeStart = Point.Empty;
        int heightAtResizeStart = 0;
        bool resizing = false;
        resizeGrip.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            resizing = true;
            resizeStart = Cursor.Position;
            heightAtResizeStart = Height;
            resizeGrip.Capture = true;
        };
        resizeGrip.MouseMove += (_, e) =>
        {
            if (!resizing || (e.Button & MouseButtons.Left) == 0) return;
            int delta = Cursor.Position.Y - resizeStart.Y;
            viewport.SetRigToolsHeight(heightAtResizeStart - delta);
        };
        resizeGrip.MouseUp += (_, _) =>
        {
            resizing = false;
            resizeGrip.Capture = false;
        };
        resizeGrip.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.Up or Keys.Down)) return;
            int step = (int)Math.Ceiling(16 * DeviceDpi / 96d);
            viewport.SetRigToolsHeight(Height + (e.KeyCode == Keys.Up ? step : -step));
            e.Handled = true;
            e.SuppressKeyPress = true;
        };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        int doneHeight = V3UiTheme.Dips(this, 40);
        var done = new ContrastButton
        {
            Text = "Close rig tools", AutoSize = false, Width = V3UiTheme.Dips(this, 132), Height = doneHeight,
            MinimumSize = new(doneHeight, doneHeight), FlatStyle = FlatStyle.Flat,
            Padding = new(4, 0, 4, 0), ForeColor = V3UiTheme.Text, BackColor = V3UiTheme.Panel,
            TextAlign = ContentAlignment.MiddleCenter, UseVisualStyleBackColor = false
        };
        done.FlatAppearance.BorderColor = V3UiTheme.Border;
        done.FlatAppearance.BorderSize = 1;
        done.FlatAppearance.MouseOverBackColor = V3UiTheme.Hover;
        playbackRate.Items.AddRange(PlaybackRates.Select(rate => (object)
            (rate.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "×")).ToArray());
        playbackRate.SelectedIndex = Array.IndexOf(PlaybackRates, 1d);
        controlTips.SetToolTip(playbackRate, "Preview playback speed. This is not a measured native game animation rate.");
        controlTips.SetToolTip(exactFrame, "One-based frame number on Gizmo's decoded preview timeline.");
        controlTips.SetToolTip(seek, "Scrub the decoded preview timeline. Manual seeking pauses playback.");
        done.Click += (_, _) => close();
        bar.Controls.AddRange([done, skeleton, play, loop, playbackRateLabel, playbackRate,
            exactFrameLabel, exactFrame, seek, frameLabel]);
        Controls.Add(animationPage);
        Controls.Add(resizeGrip);
        Controls.Add(bar);
        V3UiTheme.ApplyPage(this);
        Controls.Add(status);
        _ = LoadModelAsync(surface, entry, data, lifetime.Token);
        filter.TextChanged += (_, _) => ShowClips();
        loadClip.Click += async (_, _) => await LoadClipAsync(loadClip);
        animations.DoubleClick += async (_, _) => await LoadClipAsync(loadClip);
        skeleton.CheckedChanged += (_, _) => _ = RenderAsync();
        seek.Scroll += (_, _) =>
        {
            SeekPreviewToTrackbar();
            SyncExactFrameToSeek();
            _ = RenderAsync();
        };
        exactFrame.ValueChanged += (_, _) =>
        {
            if (changingExactFrame || !exactFrame.Enabled) return;
            seek.Value = Math.Clamp(decimal.ToInt32(exactFrame.Value - 1), 0, seek.Maximum);
            SeekPreviewToTrackbar();
            _ = RenderAsync();
        };
        playbackRate.SelectionChangeCommitted += (_, _) =>
        {
            preview.PlaybackClock?.SetRate(PlaybackRate, Stopwatch.GetTimestamp());
        };
        loop.CheckedChanged += (_, _) => preview.PlaybackClock?.SetLoop(loop.Checked, Stopwatch.GetTimestamp());
        play.Click += (_, _) =>
        {
            if (pulse.Enabled) { PausePlayback(); _ = RenderAsync(); return; }
            var clock = preview.PlaybackClock;
            if (clock is null) return;
            clock.Play(Stopwatch.GetTimestamp());
            previewPosition = clock.SampleAt(Stopwatch.GetTimestamp()).NormalizedPosition;
            pulse.Start();
            play.Text = "Pause";
        };
        pulse.Tick += async (_, _) =>
        {
            var clock = preview.PlaybackClock;
            if (clock is null) { PausePlayback(); return; }
            AnimationPlaybackSample sample = clock.SampleAt(Stopwatch.GetTimestamp());
            previewPosition = sample.NormalizedPosition;
            SetDisplayedPosition(sample.NormalizedPosition);
            if (sample.Completed) PausePlayback();
            await RenderAsync();
        };
    }

    async Task LoadModelAsync(ModelSurface surface, ArcEntry entry, string data, CancellationToken token)
    {
        status.Text = "Resolving the model's skeleton...";
        try
        {
            var decoded = await Task.Run(() =>
            {
                var rigs = ReadRigs(Path.Combine(data, "characte.arc"), token);
                var palette = surface.Parts.SelectMany(part => part.Skinning?.BonePalette ?? []).Where(index => index >= 0).Distinct();
                var association = CharacterRigAssociationResolver.Resolve(entry.Name, rigs, palette);
                if (association is { } match)
                {
                    if (match.SkinPaletteOffset != 0)
                        surface = surface with { Parts = ModelSkinPaletteRemapper.Apply(surface.Parts, match.Rig, match.SkinPaletteOffset) };
                    surface = surface with { SourceSkeleton = match.Rig, Skeleton = match.Rig };
                }
                ArcEntry[] available = [];
                if (association is not null && File.Exists(animationArchive))
                {
                    using var file = File.OpenRead(animationArchive);
                    var animationReader = new ArcArchiveReader(file);
                    available = animationReader.Read().Entries
                        .Where(item => IsAnimationForRig(item, animationReader, rigs, association.Rig, token))
                        .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
                }
                return (surface, association?.Rig, available);
            }, token);
            if (closing) return;
            preview.BeginModelChange(Stopwatch.GetTimestamp());
            previewPosition = 0;
            (model, targetRig, clips) = decoded;
            viewport.SetModel(model);
            if (targetRig is { } rig)
            {
                ShowSkeleton(rig);
                viewport.RefreshRigHierarchy();
            }
            ShowClips();
            status.Text = targetRig is null ? "No compatible skeleton was resolved for this model." :
                $"{targetRig.Name} | {targetRig.Bones.Count:N0} bones | {clips.Length:N0} candidate clips";
            await RenderAsync();
            if (!string.IsNullOrWhiteSpace(preferredAnimationName))
            {
                ListViewItem? preferred = animations.Items.Cast<ListViewItem>()
                    .FirstOrDefault(row => row.Tag is AnimationBrowserItem item &&
                        string.Equals(item.Entry.Name, preferredAnimationName, StringComparison.OrdinalIgnoreCase));
                if (preferred is not null)
                {
                    preferred.Selected = true;
                    preferred.Focused = true;
                    preferred.EnsureVisible();
                    await LoadClipAsync(loadClip);
                }
                else if (!closing)
                    status.Text = $"{targetRig?.Name ?? "No compatible skeleton"} is resolved, but this clip is not in its verified preview set.";
            }
            if (targetRig is { } frameRig && clips.Length > 0)
                _ = IndexClipFrameCountsAsync(clips, frameRig, token);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (IsPreviewError(error)) { if (!closing) status.Text = error.Message; }
    }

    async Task LoadClipAsync(Button load)
    {
        if (!load.Enabled || targetRig is null || animations.SelectedItems.Count == 0 ||
            animations.SelectedItems[0].Tag is not AnimationBrowserItem item || closing) return;
        ArcEntry entry = item.Entry;
        PausePlayback();
        long loadRevision = preview.BeginClipLoad(Stopwatch.GetTimestamp());
        previewPosition = 0;
        seek.Value = 0;
        seek.Enabled = play.Enabled = loop.Enabled = playbackRate.Enabled = exactFrame.Enabled = false;
        frameLabel.Text = "Preparing frames…";
        status.Text = $"Loading {entry.Name}…";
        viewport.SetPose(null, skeleton.Checked, SelectedBone);
        load.Enabled = false;
        try
        {
            var rig = targetRig;
            var token = lifetime.Token;
            var selected = await Task.Run(() =>
            {
                var animation = AnimationClipReader.Read(ReadEntry(animationArchive, entry, token));
                if (animation.BoneChannels.Count != rig.Bones.Count)
                    throw new InvalidDataException("The clip's channel count differs from this model's skeleton.");
                var content = AnimationClipChannelDecoder.Decode(animation);
                double seconds = AnimationPoseSampler.GetPreviewDurationSeconds(animation, content);
                return (animation, content, seconds, GetPreviewFrameCount(seconds));
            }, token);
            if (closing || !preview.TryInstallClip(loadRevision, selected.animation, selected.content,
                selected.seconds, selected.Item4)) return;
            double duration = selected.seconds;
            long loadedFrameCount = selected.Item4;
            var clock = new AnimationPlaybackClock(duration, Stopwatch.Frequency);
            clock.SetRate(PlaybackRate, Stopwatch.GetTimestamp());
            clock.SetLoop(loop.Checked, Stopwatch.GetTimestamp());
            if (!preview.TrySetPlaybackClock(loadRevision, clock)) return;
            previewPosition = 0;
            previewFrameCounts[entry] = loadedFrameCount;
            ShowClips(entry);
            seek.Maximum = (int)Math.Clamp(loadedFrameCount - 1, 0, int.MaxValue);
            seek.Value = 0;
            changingExactFrame = true;
            exactFrame.Maximum = seek.Maximum + 1m;
            exactFrame.Value = 1;
            exactFrame.Enabled = loadedFrameCount > 0;
            changingExactFrame = false;
            seek.Enabled = play.Enabled = seek.Maximum > 0;
            loop.Enabled = playbackRate.Enabled = seek.Maximum > 0;
            frameLabel.Text = "Preparing frames…";
            skeleton.Checked = true;
            status.Text = $"{entry.Name} | {loadedFrameCount:N0} frames";
            await RenderAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (IsPreviewError(error)) { if (!closing) status.Text = error.Message; }
        finally { if (!closing) load.Enabled = true; }
    }

    async Task RenderAsync()
    {
        if (closing || model is null) return;
        if (rendering) { seekPending = true; return; }
        rendering = true;
        try
        {
            long currentRevision = preview.Revision;
            var currentClip = preview.Clip;
            var currentChannels = preview.Channels;
            var rig = targetRig;
            double position = previewPosition;
            long loadedFrameCount = preview.FrameCount;
            long visibleFrame = loadedFrameCount <= 1 ? 0 :
                (long)Math.Round(position * (loadedFrameCount - 1));
            bool showSkeleton = skeleton.Checked;
            int? selectedBone = SelectedBone;
            var token = lifetime.Token;
            AnimationPoseSample? pose = currentClip is not null && currentChannels is not null && rig is not null
                ? await Task.Run(() => AnimationPoseSampler.Sample(currentClip, currentChannels, rig, rig, rig, position), token)
                : null;
            if (preview.IsCurrent(currentRevision, currentClip))
                viewport.SetPose(pose, showSkeleton, selectedBone, () =>
                {
                    if (preview.IsCurrent(currentRevision, currentClip) && pose is not null)
                        frameLabel.Text = $"Frame {visibleFrame + 1:N0} of {loadedFrameCount:N0}";
                });
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (IsPreviewError(error))
        {
            if (!closing) { PausePlayback(); status.Text = error.Message; }
        }
        finally
        {
            rendering = false;
            if (seekPending && !closing)
            {
                seekPending = false;
                _ = RenderAsync();
            }
        }
    }

    void PausePlayback()
    {
        pulse.Stop();
        if (preview.PlaybackClock is { } clock)
        {
            AnimationPlaybackSample sample = clock.Pause(Stopwatch.GetTimestamp());
            previewPosition = sample.NormalizedPosition;
            SetDisplayedPosition(sample.NormalizedPosition);
        }
        play.Text = "Play";
    }

    void SeekPreviewToTrackbar()
    {
        pulse.Stop();
        if (preview.PlaybackClock is { } clock)
        {
            previewPosition = seek.Maximum <= 0 ? 0 : seek.Value / (double)seek.Maximum;
            long now = Stopwatch.GetTimestamp();
            clock.Seek(previewPosition * clock.DurationSeconds, now);
        }
        play.Text = "Play";
    }

    void SetDisplayedPosition(double normalized)
    {
        int next = Math.Clamp((int)Math.Round(Math.Clamp(normalized, 0, 1) * seek.Maximum), 0, seek.Maximum);
        if (seek.Value != next) seek.Value = next;
        SyncExactFrameToSeek();
    }

    void SyncExactFrameToSeek()
    {
        decimal frame = seek.Value + 1m;
        if (exactFrame.Value == frame) return;
        changingExactFrame = true;
        exactFrame.Value = frame;
        changingExactFrame = false;
    }

    double PlaybackRate => playbackRate.SelectedIndex >= 0 && playbackRate.SelectedIndex < PlaybackRates.Length
        ? PlaybackRates[playbackRate.SelectedIndex] : 1;

    void ShowClips(ArcEntry? preserveSelection = null)
    {
        animations.BeginUpdate();
        animations.Items.Clear();
        string query = filter.Text.Trim();
        ArcEntry[] visible = clips
            .Where(entry => entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        foreach (ArcEntry entry in visible)
        {
            long? count = previewFrameCounts.TryGetValue(entry, out long frames) ? frames : null;
            var row = new ListViewItem(entry.Name)
            {
                Tag = new AnimationBrowserItem(entry, count),
                ToolTipText = count is null
                    ? "Estimated preview frames are being calculated at 60 fps from the clip duration."
                    : $"About {count.Value:N0} preview frames at 60 fps, estimated from the clip duration. This is not a literal frame count stored in the file or a measured game render-frame rate."
            };
            row.SubItems.Add(count?.ToString("N0") ?? "…");
            animations.Items.Add(row);
        }
        FitAnimationColumns();
        int selected = preserveSelection is null ? -1 :
            Array.FindIndex(visible, entry => entry.Equals(preserveSelection));
        if (selected >= 0) animations.Items[selected].Selected = true;
        else if (animations.Items.Count > 0) animations.Items[0].Selected = true;
        animations.EndUpdate();
    }

    async Task IndexClipFrameCountsAsync(ArcEntry[] candidates, CharacterRig rig, CancellationToken token)
    {
        try
        {
            Dictionary<ArcEntry, long> counts = await Task.Run(() =>
            {
                var result = new Dictionary<ArcEntry, long>();
                foreach (ArcEntry entry in candidates)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        AnimationClip animation = AnimationClipReader.Read(ReadEntry(animationArchive, entry, token));
                        if (animation.BoneChannels.Count != rig.Bones.Count) continue;
                        AnimationClipChannelData decoded = AnimationClipChannelDecoder.Decode(animation);
                        result[entry] = GetPreviewFrameCount(AnimationPoseSampler.GetPreviewDurationSeconds(animation, decoded));
                    }
                    catch (Exception error) when (IsPreviewError(error))
                    {
                        // A malformed or unsupported candidate does not prevent the rest of the
                        // compatible animation set from receiving its own frame count.
                    }
                }
                return result;
            }, token);

            if (closing || token.IsCancellationRequested) return;
            foreach ((ArcEntry entry, long count) in counts)
                previewFrameCounts[entry] = count;
            ArcEntry? selected = animations.SelectedItems.Count > 0 &&
                animations.SelectedItems[0].Tag is AnimationBrowserItem selectedItem
                ? selectedItem.Entry : null;
            ShowClips(selected);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    static long GetPreviewFrameCount(double seconds) =>
        double.IsFinite(seconds) && seconds > 0
            ? (long)Math.Ceiling(seconds * PreviewFramesPerSecond) + 1
            : 1;

    void FitAnimationColumns()
    {
        if (animations.Columns.Count < 2) return;
        int contentWidth = animations.Items.Cast<ListViewItem>()
            .Select(item => item.SubItems.Count > 1 ? item.SubItems[1].Text : "")
            .Append("Frames")
            .Select(text => TextRenderer.MeasureText(text, animations.Font).Width)
            .DefaultIfEmpty(0)
            .Max();
        int padding = (int)Math.Ceiling(18 * animations.DeviceDpi / 96.0);
        int scrollbar = (int)Math.Ceiling(SystemInformation.VerticalScrollBarWidth * animations.DeviceDpi / 96.0);
        int usableWidth = Math.Max(0, animations.ClientSize.Width - scrollbar);
        if (usableWidth == 0) return;
        // Reserve the numeric column first. Long names take the available space.
        int framesWidth = Math.Min(contentWidth + padding, usableWidth);
        animations.Columns[1].Width = framesWidth;
        animations.Columns[0].Width = usableWidth - framesWidth;
    }

    void ShowSkeleton(CharacterRig rig)
    {
        var nodes = rig.Bones.ToDictionary(bone => bone.Index, bone =>
            new TreeNode(bone.Name) { Tag = bone.Index });
        boneNodes.Clear();
        foreach (var pair in nodes) boneNodes.Add(pair.Key, pair.Value);
        boneRoots.Clear();
        foreach (var bone in rig.Bones)
        {
            var child = nodes[bone.Index];
            if (bone.ParentIndex >= 0 && nodes.TryGetValue(bone.ParentIndex, out var parent) &&
                child != parent && !IsAncestor(child, parent))
                parent.Nodes.Add(child);
            else boneRoots.Add(child);
        }
        foreach (TreeNode root in boneRoots) root.ExpandAll();
        RefreshBoneRows();

        static bool IsAncestor(TreeNode candidate, TreeNode node)
        {
            for (TreeNode? parent = node; parent is not null; parent = parent.Parent)
                if (parent == candidate) return true;
            return false;
        }
    }

    void RefreshBoneRows()
    {
        var visible = new List<BoneRow>(boneNodes.Count);
        foreach (TreeNode root in boneRoots) AddRows(root, 0);
        BoneRows = visible;
        void AddRows(TreeNode node, int depth)
        {
            visible.Add(new((int)node.Tag!, node.Text, depth, node.Nodes.Count > 0, node.IsExpanded));
            if (node.IsExpanded)
                foreach (TreeNode child in node.Nodes) AddRows(child, depth + 1);
        }
    }

    internal void ToggleBone(int index)
    {
        if (!boneNodes.TryGetValue(index, out TreeNode? node) || node.Nodes.Count == 0) return;
        if (node.IsExpanded)
        {
            node.Collapse();
            RefreshBoneRows();
            if (SelectedBone is int selected && boneNodes.TryGetValue(selected, out var selectedNode) &&
                IsDescendantOf(selectedNode, node))
                SelectBone(index);
        }
        else
        {
            node.Expand();
            RefreshBoneRows();
        }
        viewport.RefreshRigHierarchy();
    }

    internal void CollapseBoneOrSelectParent(int index)
    {
        if (!boneNodes.TryGetValue(index, out TreeNode? node)) return;
        if (node.Nodes.Count > 0 && node.IsExpanded) ToggleBone(index);
        else if (node.Parent is { } parent) SelectBone((int)parent.Tag!);
    }

    internal void ExpandBoneOrSelectChild(int index)
    {
        if (!boneNodes.TryGetValue(index, out TreeNode? node) || node.Nodes.Count == 0) return;
        if (!node.IsExpanded) ToggleBone(index);
        else SelectBone((int)node.Nodes[0].Tag!);
    }

    static bool IsDescendantOf(TreeNode node, TreeNode ancestor)
    {
        for (TreeNode? parent = node.Parent; parent is not null; parent = parent.Parent)
            if (parent == ancestor) return true;
        return false;
    }

    internal void SelectBone(int index)
    {
        if (!boneNodes.TryGetValue(index, out TreeNode? node)) return;
        bool expanded = false;
        for (TreeNode? parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent.IsExpanded) continue;
            parent.Expand();
            expanded = true;
        }
        if (expanded)
        {
            RefreshBoneRows();
            viewport.RefreshRigHierarchy();
        }
        SelectedBone = index;
        if (!skeleton.Checked) skeleton.Checked = true;
        else _ = RenderAsync();
    }

    internal void ShowSkeletonOverlay() => skeleton.Checked = true;

    static bool IsAnimationForRig(ArcEntry entry, ArcArchiveReader archive, IReadOnlyList<CharacterRig> rigs,
        CharacterRig targetRig, CancellationToken token)
    {
        bool couldMatch = ReferenceEquals(AnimationRigAssociationResolver.Resolve(entry.Name, rigs), targetRig) ||
            AnimationRigAssociationResolver.MayResolveByBoneChannelCount(entry.Name, rigs);
        if (!couldMatch ||
            entry.Size is <= 0 or > 16 * 1024 * 1024)
            return false;
        token.ThrowIfCancellationRequested();
        try
        {
            AnimationClipSummary summary = AnimationClipReader.ReadSummary(ReadEntry(archive, entry, token));
            return ReferenceEquals(AnimationAssetModelResolver.ResolveClipRig(
                entry.Name, summary.BoneChannelCount, rigs), targetRig);
        }
        catch (Exception error) when (error is InvalidDataException or EndOfStreamException or IOException or
            ArgumentException or OverflowException)
        {
            return false;
        }
    }

    static List<CharacterRig> ReadRigs(string archive, CancellationToken token)
    {
        var result = new List<CharacterRig>();
        if (!File.Exists(archive)) return result;
        using var file = File.OpenRead(archive);
        var reader = new ArcArchiveReader(file);
        foreach (var entry in reader.Read().Entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Size is <= 0 or > 2 * 1024 * 1024) continue;
            try
            {
                using var stream = reader.OpenEntry(entry);
                byte[] bytes = new byte[(int)entry.Size];
                stream.ReadExactly(bytes);
                result.Add(CharacterRigReader.Read(bytes));
            }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException or ArgumentException) { }
        }
        return result;
    }

    static byte[] ReadEntry(string archive, ArcEntry entry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (entry.Size is <= 0 or > 32 * 1024 * 1024) throw new InvalidDataException("Asset exceeds the preview budget.");
        using var file = File.OpenRead(archive);
        using var stream = new ArcArchiveReader(file).OpenEntry(entry);
        byte[] bytes = new byte[(int)entry.Size];
        stream.ReadExactly(bytes);
        return bytes;
    }

    static byte[] ReadEntry(ArcArchiveReader archive, ArcEntry entry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (entry.Size is <= 0 or > 16 * 1024 * 1024)
            throw new InvalidDataException("Animation clip exceeds the 16 MiB preview budget.");
        using Stream stream = archive.OpenEntry(entry);
        byte[] bytes = new byte[checked((int)entry.Size)];
        stream.ReadExactly(bytes);
        return bytes;
    }

    public void Pause()
    {
        if (!pulse.Enabled) return;
        PausePlayback();
        _ = RenderAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !closing)
        {
            PausePlayback();
            closing = true;
            lifetime.Cancel();
            preview.LeavePreview(Stopwatch.GetTimestamp());
            if (!viewport.IsDisposed) viewport.SetPose(null, false, null, null);
            pulse.Dispose();
            controlTips.Dispose();
            lifetime.Dispose();
        }
        base.Dispose(disposing);
    }

    static bool IsPreviewError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or
            ArcFormatException or OverflowException or Gizmo86.Core.Textures.TxflException;
}
