using System.Diagnostics;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;
sealed class ModelRigPanel : UserControl
{
    const int PreviewFrameRate = AnimationPoseSampler.PreviewTicksPerSecond;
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
    readonly CheckBox skeleton = new() { Text = "Show skeleton", AutoSize = true };
    readonly TrackBar seek = new() { Minimum = 0, Maximum = 0, TickStyle = TickStyle.None, Width = 166, Enabled = false,
        AccessibleName = "Animation position" };
    readonly Label frameLabel = new() { Text = "No clip loaded", AutoSize = true, Margin = new(5, 8, 5, 0) };
    readonly Button play = new() { Text = "Play", AutoSize = true, Enabled = false };
    readonly System.Windows.Forms.Timer pulse = new() { Interval = 16 };
    readonly Stopwatch playback = new();
    readonly CancellationTokenSource lifetime = new();
    readonly string animationArchive;
    readonly ModelViewport viewport;
    ModelSurface? model;
    CharacterRig? targetRig;
    ArcEntry[] clips = [];
    readonly Dictionary<ArcEntry, long> previewFrameCounts = [];
    AnimationClip? clip;
    AnimationClipChannelData? channels;
    double duration;
    long loadedFrameCount;
    double startPosition;
    bool rendering;
    bool seekPending;
    bool closing;

    public ModelRigPanel(ModelViewport viewport, ModelSurface surface, ArcEntry entry, string data, Action close)
    {
        this.viewport = viewport;
        animationArchive = Path.Combine(data, "animatio.arc");
        var animationPage = new TabPage("Animations");
        animations.Columns.Add("Animation", 300, HorizontalAlignment.Left);
        animations.Columns.Add("Frames", 72, HorizontalAlignment.Right);
        animations.SizeChanged += (_, _) => FitAnimationColumns();
        animationPage.Controls.Add(animations);
        animationPage.Controls.Add(filter);
        var load = new Button { Text = "Load clip", AutoSize = true, Dock = DockStyle.Bottom };
        animationPage.Controls.Add(load);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(animationPage);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        var done = new Button { Text = "Close rig tools", AutoSize = true };
        done.Click += (_, _) => close();
        bar.Controls.AddRange([done, skeleton, play, seek, frameLabel]);
        Controls.Add(tabs);
        Controls.Add(bar);
        Controls.Add(status);
        _ = LoadModelAsync(surface, entry, data, lifetime.Token);
        filter.TextChanged += (_, _) => ShowClips();
        load.Click += async (_, _) => await LoadClipAsync(load);
        animations.DoubleClick += async (_, _) => await LoadClipAsync(load);
        skeleton.CheckedChanged += (_, _) => _ = RenderAsync();
        seek.Scroll += (_, _) =>
        {
            if (pulse.Enabled) PausePlayback();
            _ = RenderAsync();
        };
        play.Click += (_, _) =>
        {
            if (pulse.Enabled) { PausePlayback(); _ = RenderAsync(); return; }
            if (seek.Value == seek.Maximum) seek.Value = 0;
            startPosition = seek.Maximum == 0 ? 0 : seek.Value / (double)seek.Maximum;
            playback.Restart();
            pulse.Start();
            play.Text = "Pause";
        };
        pulse.Tick += async (_, _) =>
        {
            if (duration <= 0) { PausePlayback(); return; }
            double position = startPosition + playback.Elapsed.TotalSeconds / duration;
            int next = Math.Clamp((int)(position * seek.Maximum), 0, seek.Maximum);
            if (next == seek.Value && position < 1) return;
            seek.Value = next;
            if (seek.Value == seek.Maximum) PausePlayback();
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
                    available = new ArcArchiveReader(file).Read().Entries
                        .Where(item => AnimationRigAssociationResolver.Resolve(item.Name, rigs) == association.Rig)
                        .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
                }
                return (surface, association?.Rig, available);
            }, token);
            if (closing) return;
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
                long frameCount = Math.Max(1, AnimationPoseSampler.GetTickSpan(content) + 1);
                return (animation, content, AnimationPoseSampler.GetPreviewDurationSeconds(content), frameCount);
            }, token);
            if (closing) return;
            (clip, channels, duration, loadedFrameCount) = selected;
            previewFrameCounts[entry] = loadedFrameCount;
            ShowClips(entry);
            seek.Maximum = Math.Max(0, (int)Math.Round(duration * PreviewFrameRate));
            seek.Value = 0;
            seek.Enabled = play.Enabled = seek.Maximum > 0;
            frameLabel.Text = "Preparing frame…";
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
            var currentClip = clip;
            var currentChannels = channels;
            var rig = targetRig;
            int frame = seek.Value, total = seek.Maximum + 1;
            double position = total <= 1 ? 0 : frame / (double)(total - 1);
            long visibleFrame = total <= 1 || loadedFrameCount <= 1 ? 0 :
                (long)Math.Round((frame / (double)(total - 1)) * (loadedFrameCount - 1));
            bool showSkeleton = skeleton.Checked;
            int? selectedBone = SelectedBone;
            var token = lifetime.Token;
            AnimationPoseSample? pose = currentClip is not null && currentChannels is not null && rig is not null
                ? await Task.Run(() => AnimationPoseSampler.Sample(currentClip, currentChannels, rig, rig, rig, position), token)
                : null;
            if (!closing && ReferenceEquals(clip, currentClip))
                viewport.SetPose(pose, showSkeleton, selectedBone, () =>
                {
                    if (!closing && pose is not null && ReferenceEquals(clip, currentClip))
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
        playback.Reset();
        play.Text = "Play";
    }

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
                    ? "Frame count is being read from this clip's animation timeline."
                    : $"{count.Value:N0} frames from the decoded animation timeline."
            };
            row.SubItems.Add(count?.ToString("N0") ?? "…");
            animations.Items.Add(row);
        }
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
                        result[entry] = Math.Max(1, AnimationPoseSampler.GetTickSpan(decoded) + 1);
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

    void FitAnimationColumns()
    {
        if (animations.Columns.Count < 2) return;
        int framesWidth = 72;
        animations.Columns[1].Width = framesWidth;
        animations.Columns[0].Width = Math.Max(120, animations.ClientSize.Width - framesWidth - 6);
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
            closing = true;
            lifetime.Cancel();
            pulse.Dispose();
            lifetime.Dispose();
        }
        base.Dispose(disposing);
    }

    static bool IsPreviewError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or
            ArcFormatException or OverflowException or Gizmo86.Core.Textures.TxflException;
}
