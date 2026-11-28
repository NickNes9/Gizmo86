using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

sealed class ModelViewport : Control
{
    readonly GpuModelPreviewControl gpu = new() { Dock = DockStyle.Fill };
    readonly Button bonesButton = new()
    {
        Text = "Bones ▾", AccessibleName = "Bone hierarchy", Visible = false,
        FlatStyle = FlatStyle.Flat, ForeColor = Color.White, BackColor = Color.FromArgb(35, 38, 44)
    };
    readonly System.Windows.Forms.Timer frames = new() { Interval = 16 };
    ModelSurface? model;
    ModelSurface? posedModel;
    AnimationPoseSample? animationPose;
    bool skeletonVisible;
    int? highlightedBone;
    Action? posePresented;
    ModelSurfaceRasterizer.PreparedModel? softwareGeometry;
    GpuModelPreviewControl.Mesh? mesh;
    CancellationTokenSource? lifetime;
    Bitmap? softwareFrame;
    Vector3[]? displayedJoints;
    CharacterRig? displayedRig;
    ModelRigPanel? rigTools;
    bool hierarchyOpen;
    int firstBoneRow;
    bool preparing, rendering, dirty, softwareOnly, useBounds, helpers, lighting = true;
    string backend = "";
    PreviewRenderMode mode;
    float yaw, pitch, zoom, panX, panY;
    Point pointer;
    Point gestureStart;
    bool moved;
    MouseButtons drag;

    public ModelViewport()
    {
        BackColor = Color.FromArgb(35, 38, 44);
        AccessibleName = "3D model viewport";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Controls.Add(gpu);
        Controls.Add(bonesButton);
        bonesButton.BringToFront();
        bonesButton.Click += (_, _) => SetHierarchyOpen(!hierarchyOpen);
        ResetCamera();
        frames.Tick += (_, _) => RenderPending();
        gpu.RenderingFailed += () =>
        {
            softwareOnly = true;
            gpu.Hide();
            RequestFrame();
        };
        gpu.FramePresented += () => Report("GPU · " + gpu.RendererName);
        BindPointer(this);
        BindPointer(gpu);
    }

    int CanvasHeight => Math.Max(0, ClientSize.Height - (rigTools?.Height ?? 0));

    public void SetRigTools(ModelRigPanel? panel)
    {
        SuspendLayout();
        try
        {
            if (rigTools is not null)
            {
                Controls.Remove(rigTools);
            }
            rigTools = panel;
            SetHierarchyOpen(false);
            if (panel is not null)
            {
                panel.Dock = DockStyle.Bottom;
                Controls.Add(panel);
                // WinForms lays out docked controls from the back of the collection.
                // Reserve the tray before the existing GPU canvas fills the remainder.
                Controls.SetChildIndex(panel, Controls.Count - 1);
                SizeRigTools();
            }
        }
        finally { ResumeLayout(performLayout: true); }
        RefreshRigHierarchy();
        RequestFrame();
    }

    int Scale(int pixels) => (int)Math.Ceiling(pixels * DeviceDpi / 96d);

    void SizeRigTools()
    {
        if (rigTools is not { } panel) return;
        panel.Height = Math.Min(Scale(205), ClientSize.Height * 45 / 100);
        bonesButton.Bounds = new Rectangle(Scale(8), Scale(8), Scale(83), Scale(28));
    }

    internal void RefreshRigHierarchy()
    {
        bonesButton.Visible = rigTools?.BoneRows.Count > 0;
        firstBoneRow = Math.Clamp(firstBoneRow, 0,
            Math.Max(0, (rigTools?.BoneRows.Count ?? 0) - VisibleBoneRows));
        Invalidate();
    }

    void SetHierarchyOpen(bool value)
    {
        hierarchyOpen = value;
        bonesButton.Text = value ? "Bones ▴" : "Bones ▾";
        firstBoneRow = 0;
        if (value)
        {
            rigTools?.ShowSkeletonOverlay();
            Focus();
        }
        if (NeedsSoftware) gpu.Hide();
        RequestFrame();
        Invalidate();
    }

    Rectangle BoneListArea => new(Scale(10), bonesButton.Bottom + Scale(4),
        Math.Min(Scale(252), ClientSize.Width * 55 / 100),
        Math.Max(0, CanvasHeight - bonesButton.Bottom - Scale(8)));
    int BoneRowHeight => Scale(21);
    int BoneIndent => Scale(14);
    int VisibleBoneRows => BoneListArea.Height / BoneRowHeight;

    bool IsOverBoneList(Point point) => hierarchyOpen && BoneListArea.Contains(point);

    public event Action<string>? BackendChanged;

    public void SetModel(ModelSurface? value)
    {
        if (ReferenceEquals(model, value)) return;
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = value is null ? null : new();
        model = value;
        posedModel = null;
        animationPose = null;
        skeletonVisible = false;
        highlightedBone = null;
        posePresented = null;
        mesh = null;
        softwareGeometry = null;
        softwareOnly = preparing = false;
        gpu.Hide();
        gpu.ClearModel();
        softwareFrame?.Dispose();
        softwareFrame = null;
        displayedJoints = null;
        displayedRig = null;
        Report("");
        RequestFrame();
    }

    public void SetOptions(PreviewRenderMode style, bool showHelpers, bool useLighting, bool showBounds)
    {
        (mode, helpers, lighting, useBounds) = (style, showHelpers, useLighting, showBounds);
        if (useBounds) gpu.Hide();
        RequestFrame();
    }

    public void SetPose(AnimationPoseSample? pose, bool showSkeleton, int? selectedBone = null, Action? presented = null)
    {
        if (!ReferenceEquals(animationPose, pose))
        {
            animationPose = pose;
            posedModel = model is not null && pose is not null
                ? model with { PoseSkinningMatrices = pose.SourceSkinningMatrices } : null;
            softwareGeometry = null;
        }
        skeletonVisible = showSkeleton;
        highlightedBone = selectedBone;
        posePresented = presented;
        if (NeedsSoftware) gpu.Hide();
        RequestFrame();
    }

    bool NeedsSoftware => softwareOnly || useBounds || hierarchyOpen || skeletonVisible || posedModel is not null;

    public void ResetCamera()
    {
        (yaw, pitch, zoom, panX, panY) = (.65f, .2f, 1f, 0f, 0f);
        RequestFrame();
    }

    void BindPointer(Control source)
    {
        source.MouseEnter += (_, _) => source.Focus();
        source.MouseDown += (_, e) =>
        {
            if (e.Button is not (MouseButtons.Left or MouseButtons.Middle or MouseButtons.Right)) return;
            if (source == this && IsOverBoneList(e.Location))
            {
                int row = firstBoneRow + (e.Y - BoneListArea.Top) / BoneRowHeight;
                if (e.Button == MouseButtons.Left && rigTools is { } tools &&
                    (uint)row < (uint)tools.BoneRows.Count)
                {
                    var bone = tools.BoneRows[row];
                    int indent = Math.Min(BoneListArea.Width / 2, BoneIndent * bone.Depth);
                    int glyphRight = BoneListArea.Left + indent + Scale(14);
                    if (bone.HasChildren && e.X < glyphRight) tools.ToggleBone(bone.Index);
                    else tools.SelectBone(bone.Index);
                }
                return;
            }
            source.Focus();
            source.Capture = true;
            pointer = gestureStart = e.Location;
            moved = false;
            drag = e.Button;
        };
        source.MouseMove += (_, e) =>
        {
            if (drag == MouseButtons.None || !source.Capture) return;
            if (!moved && Math.Abs(e.X - gestureStart.X) + Math.Abs(e.Y - gestureStart.Y) < Scale(4)) return;
            moved = true;
            int dx = e.X - pointer.X, dy = e.Y - pointer.Y;
            pointer = e.Location;
            if (dx == 0 && dy == 0) return;
            if (drag == MouseButtons.Left)
            {
                yaw = MathF.IEEERemainder(yaw + dx * .01f, MathF.Tau);
                pitch = Math.Clamp(pitch + dy * .01f, -1.55f, 1.55f);
            }
            else
            {
                int edge = Math.Max(1, Math.Min(ClientSize.Width, CanvasHeight));
                panX += 2f * dx / (edge * zoom);
                panY -= 2f * dy / (edge * zoom);
            }
            RequestFrame();
        };
        source.MouseUp += (_, e) =>
        {
            bool pick = source == this && drag == MouseButtons.Left && !moved &&
                Math.Abs(e.X - gestureStart.X) + Math.Abs(e.Y - gestureStart.Y) < Scale(4);
            drag = MouseButtons.None;
            source.Capture = false;
            if (pick) PickBone(e.Location);
            RequestFrame();
        };
        source.MouseCaptureChanged += (_, _) =>
        {
            if (source.Capture || drag == MouseButtons.None) return;
            drag = MouseButtons.None;
            RequestFrame();
        };
        source.MouseWheel += (_, e) =>
        {
            if (source == this && IsOverBoneList(e.Location))
            {
                firstBoneRow = Math.Clamp(firstBoneRow - e.Delta / 120 * 3, 0,
                    Math.Max(0, (rigTools?.BoneRows.Count ?? 0) - VisibleBoneRows));
                Invalidate();
                return;
            }
            zoom = Math.Clamp(zoom * MathF.Pow(1.16f, e.Delta / 120f), .15f, 12f);
            RequestFrame();
        };
    }

    void PickBone(Point click)
    {
        if (rigTools is not { } tools || displayedJoints is not { } joints ||
            displayedRig is not { } rig || softwareFrame is not { } bitmap) return;
        int edge = Math.Min(ClientSize.Width, CanvasHeight);
        if (edge <= 0) return;
        Vector2 origin = new((ClientSize.Width - edge) / 2, (CanvasHeight - edge) / 2);
        Vector2 cursor = new(click.X, click.Y);
        float scale = (float)edge / bitmap.Width;
        float limit = Scale(9), bestScore = limit * limit, bestDepth = float.NegativeInfinity;
        int nearest = -1;
        foreach (var bone in rig.Bones)
        {
            if ((uint)bone.Index >= (uint)joints.Length) continue;
            Vector3 tip = joints[bone.Index];
            Vector2 b = origin + new Vector2(tip.X, tip.Y) * scale;
            Consider(Vector2.DistanceSquared(cursor, b), tip.Z, bone.Index);
            if ((uint)bone.ParentIndex >= (uint)joints.Length) continue;
            Vector3 root = joints[bone.ParentIndex];
            Vector2 a = origin + new Vector2(root.X, root.Y) * scale;
            Vector2 ab = b - a;
            float span = ab.LengthSquared();
            if (span < 1) continue;
            float along = Math.Clamp(Vector2.Dot(cursor - a, ab) / span, 0, 1);
            Consider(Vector2.DistanceSquared(cursor, a + ab * along) + Scale(3),
                root.Z + (tip.Z - root.Z) * along, bone.Index);
        }
        if (nearest >= 0)
        {
            tools.SelectBone(nearest);
            if (hierarchyOpen)
            {
                for (int row = 0; row < tools.BoneRows.Count; row++)
                {
                    if (tools.BoneRows[row].Index != nearest) continue;
                    if (row < firstBoneRow || row >= firstBoneRow + VisibleBoneRows)
                        firstBoneRow = Math.Max(0, row - Math.Max(0, VisibleBoneRows - 1) / 2);
                    break;
                }
            }
            Invalidate();
        }

        void Consider(float score, float depth, int index)
        {
            if (!float.IsFinite(score) || score > bestScore || score == bestScore && depth <= bestDepth) return;
            bestScore = score;
            bestDepth = depth;
            nearest = index;
        }
    }

    void RequestFrame()
    {
        dirty = true;
        if (Visible && mesh is not null && !NeedsSoftware) RenderPending();
        else if (model is not null && Visible) frames.Start();
        else Invalidate();
    }

    void RenderPending()
    {
        if (!Visible || model is not { } value || lifetime is not { } owner)
        {
            frames.Stop();
            return;
        }
        if (!dirty)
        {
            frames.Stop();
            return;
        }
        if (!NeedsSoftware)
        {
            if (mesh is null)
            {
                if (!preparing) _ = PrepareMeshAsync(value, owner);
                return;
            }
            dirty = false;
            float radius = helpers ? mesh.RadiusWithHelpers : mesh.Radius;
            gpu.SetFrame(mesh, yaw, pitch, panX * radius, panY * radius, zoom, mode, helpers, lighting);
            gpu.Show();
            return;
        }
        if (rendering) return;
        dirty = false;
        _ = RenderSoftwareAsync(posedModel ?? value, owner);
    }

    async Task PrepareMeshAsync(ModelSurface value, CancellationTokenSource owner)
    {
        preparing = true;
        var token = owner.Token;
        try
        {
            var prepared = await Task.Run(() => GpuModelPreviewControl.PrepareMesh(value, token), token);
            if (ReferenceEquals(lifetime, owner)) mesh = prepared;
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException or OutOfMemoryException)
        {
            if (ReferenceEquals(lifetime, owner)) softwareOnly = true;
        }
        finally
        {
            if (ReferenceEquals(lifetime, owner))
            {
                preparing = false;
                dirty = true;
                if (Visible) frames.Start();
            }
        }
    }

    async Task RenderSoftwareAsync(ModelSurface value, CancellationTokenSource owner)
    {
        rendering = true;
        int edge = Math.Clamp(Math.Min(ClientSize.Width, CanvasHeight), 16, ModelSurfaceRasterizer.MaximumEdge);
        var token = owner.Token;
        var camera = (yaw, pitch, zoom, panX, panY, mode, helpers, lighting, useBounds);
        var geometry = softwareGeometry;
        bool showSkeleton = skeletonVisible;
        var bones = animationPose?.TargetBoneTransforms;
        int? selectedBone = highlightedBone;
        Action? onPresented = posePresented;
        bool animated = posedModel is not null;
        try
        {
            var (next, prepared, joints) = await Task.Run(() =>
            {
                var prepared = ReferenceEquals(geometry?.SourceModel, value) ? geometry! : ModelSurfaceRasterizer.Prepare(value, token);
                float radius = prepared.Radius(camera.helpers);
                Vector3[]? joints = null;
                byte[] pixels = ModelSurfaceRasterizer.Render(value, edge, camera.yaw, camera.pitch,
                    camera.panX * radius, camera.panY * radius, camera.zoom, camera.mode, camera.helpers,
                    false, showSkeleton, camera.lighting, token, showPartBounds: camera.useBounds,
                    prepared: prepared, previewBoneTransforms: bones, highlightedBone: selectedBone,
                    skeletonProjected: projected => joints = projected);
                return (Workspace.BitmapFromRgba(pixels, edge, edge), prepared, joints);
            }, token);
            if (!ReferenceEquals(lifetime, owner) || IsDisposed)
            {
                next.Dispose();
                return;
            }
            softwareFrame?.Dispose();
            softwareFrame = next;
            displayedJoints = joints;
            displayedRig = joints is null ? null : value.Skeleton;
            softwareGeometry = prepared;
            Report(animated ? "CPU · animation" : showSkeleton ? "CPU · skeleton" :
                useBounds ? "CPU · mesh bounds" : "CPU preview");
            Invalidate();
            onPresented?.Invoke();
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or OverflowException or OutOfMemoryException)
        {
            if (ReferenceEquals(lifetime, owner)) Report("Model could not be rendered: " + error.Message);
        }
        finally { rendering = false; }
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible) RequestFrame();
        else frames?.Stop();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int edge = Math.Min(ClientSize.Width, CanvasHeight);
        if (edge <= 0) return;
        if (softwareFrame is { } image)
        {
            int x = (ClientSize.Width - edge) / 2, y = (CanvasHeight - edge) / 2;
            if (image.Width == edge) e.Graphics.DrawImageUnscaled(image, x, y);
            else
            {
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                e.Graphics.DrawImage(image, x, y, edge, edge);
            }
        }
        if (hierarchyOpen && rigTools is { } tools)
        {
            Rectangle area = BoneListArea;
            int count = Math.Min(VisibleBoneRows, tools.BoneRows.Count - firstBoneRow);
            using var strong = new Font(Font, FontStyle.Bold);
            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            for (int i = 0; i < count; i++)
            {
                var bone = tools.BoneRows[firstBoneRow + i];
                int indent = Math.Min(area.Width / 2, BoneIndent * bone.Depth);
                int rowTop = area.Y + i * BoneRowHeight;
                var marker = new Rectangle(area.X + indent, rowTop, Scale(14), BoneRowHeight);
                var row = new Rectangle(marker.Right, rowTop, Math.Max(0, area.Right - marker.Right), BoneRowHeight);
                bool selected = tools.SelectedBone == bone.Index;
                Font font = selected ? strong : Font;
                if (bone.HasChildren)
                {
                    var markerShadow = marker;
                    markerShadow.Offset(1, 1);
                    const TextFormatFlags markerFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding;
                    TextRenderer.DrawText(e.Graphics, bone.Expanded ? "−" : "+", font, markerShadow, Color.Black, markerFlags);
                    TextRenderer.DrawText(e.Graphics, bone.Expanded ? "−" : "+", font, marker,
                        selected ? Color.White : Color.LightSteelBlue, markerFlags);
                }
                var shadow = row;
                shadow.Offset(1, 1);
                TextRenderer.DrawText(e.Graphics, bone.Name, font, shadow, Color.Black, flags);
                TextRenderer.DrawText(e.Graphics, bone.Name, font, row, selected ? Color.White : Color.Gainsboro, flags);
            }
        }
    }

    protected override bool IsInputKey(Keys keyData) =>
        hierarchyOpen && (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or
            Keys.Home or Keys.End or Keys.Escape
        || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!hierarchyOpen || rigTools is not { } tools || tools.BoneRows.Count == 0) return;
        if (e.KeyCode == Keys.Escape)
        {
            SetHierarchyOpen(false);
            bonesButton.Focus();
            e.Handled = true;
            return;
        }
        if (e.KeyCode is Keys.Left or Keys.Right)
        {
            if (tools.SelectedBone is int selectedBone)
            {
                if (e.KeyCode == Keys.Left) tools.CollapseBoneOrSelectParent(selectedBone);
                else tools.ExpandBoneOrSelectChild(selectedBone);
                for (int row = 0; row < tools.BoneRows.Count; row++)
                {
                    if (tools.BoneRows[row].Index != tools.SelectedBone) continue;
                    if (row < firstBoneRow) firstBoneRow = row;
                    else if (row >= firstBoneRow + VisibleBoneRows)
                        firstBoneRow = Math.Max(0, row - VisibleBoneRows + 1);
                    break;
                }
                Invalidate();
            }
            e.Handled = true;
            return;
        }
        if (e.KeyCode is not (Keys.Up or Keys.Down or Keys.Home or Keys.End)) return;
        int selected = 0;
        for (int i = 0; i < tools.BoneRows.Count; i++)
            if (tools.BoneRows[i].Index == tools.SelectedBone) { selected = i; break; }
        int next = e.KeyCode switch
        {
            Keys.Up => Math.Max(0, selected - 1),
            Keys.Down => Math.Min(tools.BoneRows.Count - 1, selected + 1),
            Keys.End => tools.BoneRows.Count - 1,
            _ => 0
        };
        tools.SelectBone(tools.BoneRows[next].Index);
        if (next < firstBoneRow) firstBoneRow = next;
        else if (next >= firstBoneRow + VisibleBoneRows) firstBoneRow = Math.Max(0, next - VisibleBoneRows + 1);
        Invalidate();
        e.Handled = true;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        SizeRigTools();
        firstBoneRow = Math.Clamp(firstBoneRow, 0, Math.Max(0, (rigTools?.BoneRows.Count ?? 0) - VisibleBoneRows));
        if (model is not null && NeedsSoftware) RequestFrame();
    }

    void Report(string value)
    {
        if (value == backend) return;
        backend = value;
        BackendChanged?.Invoke(value);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lifetime?.Cancel();
            lifetime?.Dispose();
            lifetime = null;
            frames.Dispose();
            softwareFrame?.Dispose();
            softwareFrame = null;
        }
        base.Dispose(disposing);
    }
}
