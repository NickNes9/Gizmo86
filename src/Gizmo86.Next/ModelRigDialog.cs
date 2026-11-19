using System.Diagnostics;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Textures.Encoding;

sealed class ModelRigDialog : Form
{
    readonly PictureBox preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Color.FromArgb(35, 38, 44), AccessibleName = "Animated model" };
    readonly TreeView hierarchy = new() { Dock = DockStyle.Fill, AccessibleName = "Skeleton hierarchy" };
    readonly TextBox filter = new() { Dock = DockStyle.Top, PlaceholderText = "Filter animations", AccessibleName = "Filter animations" };
    readonly ListBox animations = new() { Dock = DockStyle.Fill, IntegralHeight = false,
        DisplayMember = nameof(ArcEntry.Name), AccessibleName = "Animations" };
    readonly Label status = new() { Dock = DockStyle.Bottom, Height = 28, AutoEllipsis = true };
    readonly CheckBox skeleton = new() { Text = "Show skeleton", AutoSize = true };
    readonly TrackBar seek = new() { Minimum = 0, Maximum = 1000, TickStyle = TickStyle.None, Width = 166,
        AccessibleName = "Animation position" };
    readonly Button play = new() { Text = "Play", AutoSize = true, Enabled = false };
    readonly System.Windows.Forms.Timer pulse = new() { Interval = 66 };
    readonly Stopwatch playback = new();
    readonly CancellationTokenSource lifetime = new();
    readonly string animationArchive;
    ModelSurface? model;
    CharacterRig? targetRig;
    ArcEntry[] clips = [];
    AnimationClip? clip;
    AnimationClipChannelData? channels;
    double duration;
    double startPosition;
    bool rendering;
    bool seekPending;
    bool closing;

    public ModelRigDialog(string modelArchive, ArcEntry entry, string data)
    {
        Text = "Rig and animation - " + entry.Name;
        ClientSize = new(880, 600);
        MinimumSize = new(670, 420);
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        animationArchive = Path.Combine(data, "animatio.arc");
        var panes = new SplitContainer { Dock = DockStyle.Fill, Size = ClientSize, SplitterDistance = 240 };
        var side = new TabControl { Dock = DockStyle.Fill };
        var bones = new TabPage("Skeleton");
        bones.Controls.Add(hierarchy);
        var animationPage = new TabPage("Animations");
        animationPage.Controls.Add(animations);
        animationPage.Controls.Add(filter);
        var load = new Button { Text = "Load clip", AutoSize = true, Dock = DockStyle.Bottom };
        animationPage.Controls.Add(load);
        side.TabPages.AddRange([bones, animationPage]);
        panes.Panel1.Controls.Add(side);
        panes.Panel2.Controls.Add(preview);
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        bar.Controls.AddRange([skeleton, play, seek]);
        Controls.Add(panes);
        Controls.Add(bar);
        Controls.Add(status);
        Shown += async (_, _) => await LoadModelAsync(modelArchive, entry, data, lifetime.Token);
        FormClosed += (_, _) =>
        {
            closing = true;
            lifetime.Cancel();
            pulse.Dispose();
            lifetime.Dispose();
            preview.Image?.Dispose();
        };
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
            if (pulse.Enabled) { PausePlayback(); return; }
            if (seek.Value == seek.Maximum) seek.Value = 0;
            startPosition = seek.Value / (double)seek.Maximum;
            playback.Restart();
            pulse.Start();
            play.Text = "Pause";
        };
        pulse.Tick += async (_, _) =>
        {
            if (duration <= 0) { PausePlayback(); return; }
            double position = startPosition + playback.Elapsed.TotalSeconds / duration;
            seek.Value = Math.Clamp((int)(position * seek.Maximum), 0, seek.Maximum);
            if (seek.Value == seek.Maximum) PausePlayback();
            if (!rendering) await RenderAsync();
        };
    }

    async Task LoadModelAsync(string modelArchive, ArcEntry entry, string data, CancellationToken token)
    {
        status.Text = "Resolving the model's skeleton...";
        try
        {
            var decoded = await Task.Run(() =>
            {
                ModelSurface surface = ModelSurfaceReader.Load(ReadEntry(modelArchive, entry, token), data, token);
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
            if (targetRig is { } rig) ShowSkeleton(rig);
            ShowClips();
            status.Text = targetRig is null ? "No compatible skeleton was resolved for this model." :
                $"{targetRig.Name} | {targetRig.Bones.Count:N0} bones | {clips.Length:N0} candidate clips";
            await RenderAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (IsPreviewError(error)) { if (!closing) status.Text = error.Message; }
    }

    async Task LoadClipAsync(Button load)
    {
        if (!load.Enabled || targetRig is null || animations.SelectedItem is not ArcEntry entry || closing) return;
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
                return (animation, content, AnimationPoseSampler.GetDurationSeconds(animation, content));
            }, token);
            if (closing) return;
            (clip, channels, duration) = selected;
            seek.Value = 0;
            play.Enabled = true;
            status.Text = $"{entry.Name} | {duration:0.00} seconds";
            await RenderAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (IsPreviewError(error)) { if (!closing) status.Text = error.Message; }
        finally { if (!closing) load.Enabled = true; }
    }

    async Task RenderAsync()
    {
        if (closing || model is not { } mesh) return;
        if (rendering) { seekPending = true; return; }
        rendering = true;
        try
        {
            var currentClip = clip;
            var currentChannels = channels;
            var rig = targetRig;
            double position = seek.Value / (double)seek.Maximum;
            bool showSkeleton = skeleton.Checked;
            int edge = Math.Clamp(Math.Min(preview.ClientSize.Width, preview.ClientSize.Height), 192, 512);
            var token = lifetime.Token;
            byte[] png = await Task.Run(() =>
            {
                var pose = currentClip is not null && currentChannels is not null && rig is not null
                    ? AnimationPoseSampler.Sample(currentClip, currentChannels, rig, rig, rig, position)
                    : null;
                byte[] rgba = ModelSurfaceRasterizer.Render(mesh, edge, .65f, .2f, 0, 0, 1,
                    PreviewRenderMode.Textured, false, false, showSkeleton, token, pose?.SourceSkinningMatrices);
                return PngWriter.Encode(edge, edge, rgba);
            }, token);
            if (closing) return;
            using var bytes = new MemoryStream(png);
            using var image = Image.FromStream(bytes);
            preview.Image?.Dispose();
            preview.Image = new Bitmap(image);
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

    void ShowClips()
    {
        animations.BeginUpdate();
        animations.Items.Clear();
        string query = filter.Text.Trim();
        animations.Items.AddRange(clips.Where(entry => entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Cast<object>().ToArray());
        if (animations.Items.Count > 0) animations.SelectedIndex = 0;
        animations.EndUpdate();
    }

    void ShowSkeleton(CharacterRig rig)
    {
        var nodes = rig.Bones.ToDictionary(bone => bone.Index, bone =>
            new TreeNode($"{bone.Index}  {bone.Name}"));
        foreach (var bone in rig.Bones)
        {
            var child = nodes[bone.Index];
            if (bone.ParentIndex >= 0 && nodes.TryGetValue(bone.ParentIndex, out var parent) &&
                child != parent && !IsAncestor(child, parent))
                parent.Nodes.Add(child);
            else hierarchy.Nodes.Add(child);
        }
        if (hierarchy.Nodes.Count > 0) hierarchy.Nodes[0].Expand();
        static bool IsAncestor(TreeNode candidate, TreeNode node)
        {
            for (TreeNode? parent = node; parent is not null; parent = parent.Parent)
                if (parent == candidate) return true;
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

    static bool IsPreviewError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or
            ArcFormatException or OverflowException or Gizmo86.Core.Textures.TxflException;
}
