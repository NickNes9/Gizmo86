using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

sealed class ModelViewport : Control
{
    readonly GpuModelPreviewControl gpu = new() { Dock = DockStyle.Fill };
    readonly Button bonesButton = new()
    {
        Text = "Skeleton ▾", AccessibleName = "Skeleton hierarchy", Visible = false,
        FlatStyle = FlatStyle.Flat, ForeColor = V3UiTheme.Text, BackColor = V3UiTheme.Raised
    };
    readonly System.Windows.Forms.Timer frames = new() { Interval = 16 };
    readonly LevelPlacementPoints placementPoints = new();
    readonly LevelPlacementMarker placementMarker = new();
    bool markerVisible;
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
    int? preferredRigToolsHeight;
    bool preparing, rendering, dirty, softwareOnly, useBounds, helpers, lighting = true;
    string backend = "";
    PreviewRenderMode mode;
    float yaw, pitch, zoom, panX, panY;
    Point pointer;
    Point gestureStart;
    bool moved;
    MouseButtons drag;
    Vector3? placement;
    Vector3? framePivot;
    IReadOnlyDictionary<uint, Vector3> placements = new Dictionary<uint, Vector3>();
    IReadOnlyDictionary<uint, Matrix4x4> placementTransforms = new Dictionary<uint, Matrix4x4>();
    uint? activePlacementId;
    HashSet<uint> renderedPlacementIds = [];
    bool HasRenderedPlacement(uint id) => renderedPlacementIds.Contains(id);
    LevelPlacementTransform? dragStartPlacement;
    Vector2 dragTangent;
    Matrix4x4 dragStartTransform = Matrix4x4.Identity;
    IReadOnlySet<int>? selectedParts;
    Vector3? selectionCenter;
    float selectionRadius;
    LevelSceneTool placementTool;
    bool draggingPlacement;
    int placementAxis = -1;
    Quaternion? placementRotation;
    Vector3? placementScale;
    bool uniformPlacementScale;

    public ModelViewport()
    {
        BackColor = V3UiTheme.Input;
        AccessibleName = "3D model viewport";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        Controls.Add(gpu);
        Controls.Add(bonesButton);
        V3UiTheme.ApplyPage(this);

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
        int maximum = Math.Max(Scale(110), ClientSize.Height * 75 / 100);
        int minimum = Math.Min(Scale(140), maximum);
        int requested = preferredRigToolsHeight ?? Math.Min(Scale(205), ClientSize.Height * 45 / 100);
        panel.Height = Math.Clamp(requested, minimum, maximum);
        bonesButton.Bounds = new Rectangle(Scale(8), Scale(8), Scale(112), Scale(40));
    }

    internal void SetRigToolsHeight(int height)
    {
        if (rigTools is null) return;
        preferredRigToolsHeight = height;
        SizeRigTools();
        RequestFrame();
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
        bonesButton.Text = value ? "Skeleton ▴" : "Skeleton ▾";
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
    public event Action<Keys>? PlacementShortcut;
    public event Action<LevelPlacementTransform>? PlacementEdited;
    public event Action<uint?, int?>? ScenePicked;

    public void SetPlacements(IReadOnlyDictionary<uint, Vector3> values)
    {
        placements = values;
        UpdatePlacementMarker();
    }

    public void SetPlacementTransforms(IReadOnlyDictionary<uint, Matrix4x4> transforms)
    {
        placementTransforms = transforms;
        RefreshSelectionBounds();
        RequestFrame();
    }

    Matrix4x4 TransformFor(SurfacePart part) => part.PlacementId is uint id
        ? placementTransforms.GetValueOrDefault(id, Matrix4x4.Identity) : Matrix4x4.Identity;

    public void SelectParts(IReadOnlySet<int>? parts)
    {
        selectedParts = parts;
        RefreshSelectionBounds();
        RequestFrame();
    }

    void RefreshSelectionBounds()
    {
        var parts = selectedParts;
        selectionCenter = null;
        selectionRadius = 0;
        if (model is not null && parts is { Count: > 0 })
        {
            Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
            foreach (int index in parts)
            {
                if ((uint)index >= (uint)model.Parts.Length) continue;
                var part = model.Parts[index];
                if (!ModelSurfacePreviewVisibility.TryGetPartBounds(part, part.Positions, out var low, out var high)) continue;
                var transform = TransformFor(part);
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 point = new((corner&1)==0 ? low.X : high.X, (corner&2)==0 ? low.Y : high.Y, (corner&4)==0 ? low.Z : high.Z);
                    point = Vector3.Transform(point,transform);
                    min = Vector3.Min(min,point);
                    max = Vector3.Max(max,point);
                }
            }
            if (float.IsFinite(min.X))
            {
                selectionCenter = (min + max) * .5f;
                selectionRadius = Math.Max(.1f, (max - min).Length() * .5f);
            }
        }
    }

    public void TopView()
    {
        yaw = 0;
        pitch = MathF.PI / 2;
        RecenterPivot();
        RequestFrame();
    }

    public void FrameSelection()
    {
        if (!TryPlacementFrame(out _, out float radius, out _)) return;
        if (selectionCenter is Vector3 center)
        {
            framePivot = center;
            zoom = Math.Clamp(radius / Math.Max(.1f, selectionRadius * 1.25f), .15f, 150f);
        }
        else if (placement is Vector3 point)
        {
            framePivot = point;
            zoom = Math.Clamp(radius / 5f, .15f, 150f);
        }
        else return;
        RecenterPivot();
        RequestFrame();
    }

    void RecenterPivot()
    {
        if (framePivot is not Vector3 point || !TryPlacementFrame(out var center, out var radius, out _)) return;
        Vector3 local = Vector3.Transform(PreviewAxes(point) - center, CameraRotation);
        panX = -local.X / radius;
        panY = -local.Y / radius;
    }

    public void SelectPlacement(LevelPlacementTransform? value, uint? id = null)
    {
        activePlacementId = id;
        placement = value?.Position;
        placementRotation = value?.Rotation;
        placementScale = value?.Scale;
        uniformPlacementScale = value?.UniformScaleOnly == true;
        UpdatePlacementMarker();
    }

    LevelSceneTool ActiveTool => !placement.HasValue ||
        (placementTool == LevelSceneTool.Rotate && !placementRotation.HasValue) ||
        (placementTool == LevelSceneTool.Scale && !placementScale.HasValue)
        ? LevelSceneTool.Select : placementTool;

    public void SetPlacementTool(LevelSceneTool tool)
    {
        placementTool = tool;
        UpdatePlacementMarker();
    }

    public void SetModel(ModelSurface? value)
    {
        if (ReferenceEquals(model, value)) return;
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = value is null ? null : new();
        model = value;
        renderedPlacementIds = value?.Parts.Where(p=>p.PlacementId.HasValue).Select(p=>p.PlacementId!.Value).ToHashSet() ?? [];
        placementTransforms = new Dictionary<uint, Matrix4x4>();
        selectedParts = null;
        selectionCenter = null;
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
        markerVisible = false;
        Report("");
        RequestFrame();
    }

    public void SetOptions(PreviewRenderMode style, bool showHelpers, bool useLighting, bool showBounds)
    {
        (mode, helpers, lighting, useBounds) = (style, showHelpers, useLighting, showBounds);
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

    bool NeedsSoftware => softwareOnly || hierarchyOpen || skeletonVisible || posedModel is not null;

    public void ResetCamera()
    {
        framePivot = null;
        (yaw, pitch, zoom, panX, panY) = (.65f, .2f, 1f, 0f, 0f);
        RequestFrame();
    }

    void BindPointer(Control source)
    {
        Point Location(MouseEventArgs e) => source == this ? e.Location : PointToClient(source.PointToScreen(e.Location));
        source.MouseEnter += (_, _) => source.Focus();
        source.KeyDown += (_, e) =>
        {
            if (e.Modifiers != Keys.None || e.KeyCode is not (Keys.Q or Keys.W or Keys.E or Keys.R or Keys.F or Keys.Decimal or Keys.NumPad7) ||
                PlacementShortcut is null) return;
            PlacementShortcut(e.KeyCode);
            e.SuppressKeyPress = true;
        };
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
            pointer = gestureStart = Location(e);
            moved = false;
            drag = e.Button;
            Point gizmoPoint = new(pointer.X-placementMarker.Left,pointer.Y-placementMarker.Top);
            placementAxis = markerVisible && ActiveTool != LevelSceneTool.Select &&
                drag == MouseButtons.Left && placementMarker.ClientRectangle.Contains(gizmoPoint)
                ? placementMarker.HitAxis(gizmoPoint) : -1;
            dragTangent = placementMarker.DragTangent;
            dragStartPlacement = placement is Vector3 p ? new(p,placementRotation,placementScale,uniformPlacementScale) : null;
            dragStartTransform = activePlacementId is uint id ? placementTransforms.GetValueOrDefault(id,Matrix4x4.Identity) : Matrix4x4.Identity;
            draggingPlacement = placement.HasValue && drag == MouseButtons.Left &&
                ActiveTool != LevelSceneTool.Select && placementAxis >= 0;
        };
        source.MouseMove += (_, e) =>
        {
            if (drag == MouseButtons.None || !source.Capture) return;
            Point location = Location(e);
            if (!moved && Math.Abs(location.X - gestureStart.X) + Math.Abs(location.Y - gestureStart.Y) < Scale(4)) return;
            moved = true;
            int dx = location.X - pointer.X, dy = location.Y - pointer.Y;
            pointer = location;
            if (dx == 0 && dy == 0) return;
            if (draggingPlacement)
            {
                MovePlacementMarker(dx, dy);
                return;
            }
            if (drag == MouseButtons.Left)
            {
                yaw = MathF.IEEERemainder(yaw + dx * .01f, MathF.Tau);
                pitch = Math.Clamp(pitch + dy * .01f, -MathF.PI / 2, MathF.PI / 2);
                RecenterPivot();
            }
            else
            {
                framePivot = null;
                int edge = Math.Max(1, Math.Min(ClientSize.Width, CanvasHeight));
                panX += 2f * dx / (edge * zoom);
                panY -= 2f * dy / (edge * zoom);
            }
            RequestFrame();
        };
        source.MouseUp += (_, e) =>
        {
            bool pick = drag == MouseButtons.Left && !moved;
            bool placementMoved = draggingPlacement && moved;
            draggingPlacement = false;
            drag = MouseButtons.None;
            source.Capture = false;
            if (pick && ScenePicked is not null) PickScene(Location(e));
            else if (pick && source == this) PickBone(e.Location);
            if (placementMoved && placement is Vector3 position) PlacementEdited?.Invoke(new(position,placementRotation,placementScale,uniformPlacementScale));
            RequestFrame();
        };
        source.MouseCaptureChanged += (_, _) =>
        {
            if (source.Capture || drag == MouseButtons.None) return;
            bool placementMoved = draggingPlacement && moved;
            draggingPlacement = false;
            drag = MouseButtons.None;
            if (placementMoved && placement is Vector3 position) PlacementEdited?.Invoke(new(position,placementRotation,placementScale,uniformPlacementScale));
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
            zoom = Math.Clamp(zoom * MathF.Pow(1.16f, e.Delta / 120f), .15f, ScenePicked is null ? 10f : 150f);
            RequestFrame();
        };
    }

    bool TryPlacementFrame(out Vector3 center, out float radius, out float pixelsPerUnit)
    {
        center = default;
        radius = pixelsPerUnit = 0;
        if (mesh is not null && !NeedsSoftware)
        {
            // The GPU mesh stores the renderer's Y-up coordinates.
            center = helpers ? mesh.CenterWithHelpers : mesh.Center;
            radius = helpers ? mesh.RadiusWithHelpers : mesh.Radius;
        }
        else if (softwareGeometry is not null)
        {
            center = PreviewAxes(softwareGeometry.Center(helpers));
            radius = softwareGeometry.Radius(helpers);
        }
        if (!(radius > 0) || ClientSize.Width <= 0 || CanvasHeight <= 0) return false;
        pixelsPerUnit = Math.Max(1, Math.Min(ClientSize.Width, CanvasHeight) - 8) /
            (2 * radius) * Math.Clamp(zoom, .1f, 150f);
        return float.IsFinite(pixelsPerUnit) && pixelsPerUnit > 0;
    }

    static Vector3 PreviewAxes(Vector3 value) => new(value.X, value.Z, -value.Y);
    Matrix4x4 CameraRotation => Matrix4x4.CreateRotationY(yaw) * Matrix4x4.CreateRotationX(pitch);

    Vector3 ProjectScene(Vector3 point, Vector3 center, float radius, float scale)
    {
        Vector3 v = Vector3.Transform(PreviewAxes(point) - center, CameraRotation);
        return new(ClientSize.Width / 2f + (v.X + panX * radius) * scale,
            CanvasHeight / 2f - (v.Y + panY * radius) * scale, v.Z);
    }

    void PickScene(Point click)
    {
        if (!TryPlacementFrame(out var center, out var radius, out var scale)) return;
        var hit = placements.Where(pair => !HasRenderedPlacement(pair.Key)).Select(pair => (pair.Key, P: ProjectScene(pair.Value, center, radius, scale)))
            .Where(p => Vector2.DistanceSquared(new(p.P.X, p.P.Y), new(click.X, click.Y)) <= Scale(10)*Scale(10))
            .OrderBy(p => Vector2.DistanceSquared(new(p.P.X, p.P.Y), new(click.X, click.Y))).ThenByDescending(p => p.P.Z)
            .Select(p => (uint?)p.Key).FirstOrDefault();
        if (hit.HasValue) { ScenePicked?.Invoke(hit, null); return; }
        int? selected = null;
        float depth = float.NegativeInfinity;
        if (model is not null)
        for (int partIndex = 0; partIndex < model.Parts.Length; partIndex++)
        {
            var part = model.Parts[partIndex];
            if (!ModelSurfacePreviewVisibility.IsPartVisible(model, part.MaterialId, helpers, false)) continue;
            var transform = TransformFor(part);
            for (int i = 0; i + 2 < part.Triangles.Length; i += 3)
            {
                if ((uint)part.Triangles[i] >= (uint)part.Positions.Length || (uint)part.Triangles[i+1] >= (uint)part.Positions.Length || (uint)part.Triangles[i+2] >= (uint)part.Positions.Length) continue;
                Vector3 a = ProjectScene(Vector3.Transform(part.Positions[part.Triangles[i]],transform), center, radius, scale);
                Vector3 b = ProjectScene(Vector3.Transform(part.Positions[part.Triangles[i+1]],transform), center, radius, scale);
                Vector3 c = ProjectScene(Vector3.Transform(part.Positions[part.Triangles[i+2]],transform), center, radius, scale);
                float cross(float x, float y, float u, float v) => x*v-y*u;
                float area = cross(b.X-a.X,b.Y-a.Y,c.X-a.X,c.Y-a.Y);
                if (Math.Abs(area) < .0001f) continue;
                float u = cross(click.X-a.X,click.Y-a.Y,c.X-a.X,c.Y-a.Y)/area;
                float v = cross(b.X-a.X,b.Y-a.Y,click.X-a.X,click.Y-a.Y)/area;
                if (u < 0 || v < 0 || u+v > 1) continue;
                float z = a.Z*(1-u-v)+b.Z*u+c.Z*v;
                if (z > depth) { depth=z; selected=partIndex; }
            }
        }
        ScenePicked?.Invoke(selected is int index ? model?.Parts[index].PlacementId : null, selected);
    }

    void UpdatePlacementMarker()
    {
        gpu.SceneOverlay = ScenePicked is null ? null : DrawSceneOverlay;
        if (ScenePicked is not null)
        {
            gpu.Invalidate();
            if (NeedsSoftware) Invalidate();
        }
        if (ScenePicked is not null && placements.Count > 0 && TryPlacementFrame(out var origin, out var extent, out var pixels))
        {
            placementPoints.SetPoints(placements.Where(pair => !HasRenderedPlacement(pair.Key)).Select(pair => ProjectScene(pair.Key == activePlacementId && placement.HasValue ? placement.Value : pair.Value, origin, extent, pixels))
                .Where(p => p.X >= 0 && p.Y >= 0 && p.X < ClientSize.Width && p.Y < CanvasHeight)
                .Select(p => new PointF(p.X,p.Y)).ToArray());

        }
        else placementPoints.SetPoints([]);
        if ((placement ?? selectionCenter) is not Vector3 position || !TryPlacementFrame(out var center, out var radius, out var scale))
        {
            markerVisible = false;
            return;
        }
        Vector3 view = Vector3.Transform(PreviewAxes(position) - center, CameraRotation);
        float x = ClientSize.Width / 2f + (view.X + panX * radius) * scale;
        float y = CanvasHeight / 2f - (view.Y + panY * radius) * scale;
        if (!float.IsFinite(x) || !float.IsFinite(y) || x < 0 || x >= ClientSize.Width || y < 0 || y >= CanvasHeight)
        {
            // Keep an active drag captured even when the marker leaves the viewport.
            if (!draggingPlacement) markerVisible = false;
            return;
        }
        int size = Scale(176);
        placementMarker.Bounds = new Rectangle((int)x - size / 2, (int)y - size / 2, size, size);
        placementMarker.SetPose(CameraRotation, placementRotation ?? Quaternion.Identity, placementTool, uniformPlacementScale, ActiveTool != LevelSceneTool.Select);
        markerVisible = true;
    }

    void DrawSceneOverlay(Graphics graphics)
    {
        if (ScenePicked is null) return;
        var saved = graphics.Save();
        try
        {
            graphics.SetClip(new Rectangle(0, 0, ClientSize.Width, CanvasHeight));
            placementPoints.DrawOverlay(graphics);
            if (markerVisible) placementMarker.DrawOverlay(graphics);
        }
        finally { graphics.Restore(saved); }
    }

    void MovePlacementMarker(int dx, int dy)
    {
        if (placement is not Vector3 position || dragStartPlacement is not LevelPlacementTransform start || placementAxis < 0) return;
        Vector2 delta = new(dx,dy);
        Vector3 axis = placementAxis switch { 0 => Vector3.UnitX, 1 => Vector3.UnitY, _ => Vector3.UnitZ };
        if (ActiveTool == LevelSceneTool.Move && TryPlacementFrame(out _, out _, out float pixelsPerUnit))
        {
            Vector3 motion;
            if (placementAxis == 3)
            {
                Vector3 local = Vector3.TransformNormal(new(dx/pixelsPerUnit,-dy/pixelsPerUnit,0),Matrix4x4.Transpose(CameraRotation));
                motion = new(local.X,-local.Z,local.Y);
            }
            else
            {
                var projectedAxis = placementMarker.AxisDirection(placementAxis);
                float length = projectedAxis.LengthSquared();
                if (length < .02f) return;
                motion = axis * (Vector2.Dot(delta, projectedAxis) / (pixelsPerUnit * length));
            }
            placement = Vector3.Clamp(position + motion, new Vector3(-100000), new Vector3(100000));
        }
        else if (ActiveTool == LevelSceneTool.Rotate && placementRotation is Quaternion rotation && placementAxis < 3)
        {
            float angle = Vector2.Dot(delta,dragTangent) * .018f;
            placementRotation = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis,angle) * rotation);
        }
        else if (ActiveTool == LevelSceneTool.Scale && placementScale is Vector3 scale)
        {
            float amount = placementAxis == 3 || uniformPlacementScale ? (dx-dy)*.01f : Vector2.Dot(delta,dragTangent)*.015f;
            float factor = MathF.Exp(Math.Clamp(amount,-2f,2f));
            Vector3 multiplier = placementAxis == 3 || uniformPlacementScale ? new(factor) : Vector3.One + axis*(factor-1);
            placementScale = Vector3.Clamp(scale*multiplier,new(.0001f),new(100000f));
        }
        var current = new LevelPlacementTransform(placement.Value,placementRotation,placementScale,uniformPlacementScale);
        if (activePlacementId is uint id && Matrix4x4.Invert(start.Matrix,out var inverse))
        {
            var updated = new Dictionary<uint,Matrix4x4>(placementTransforms);
            updated[id] = dragStartTransform * inverse * current.Matrix;
            placementTransforms = updated;
            RefreshSelectionBounds();
        }
        RequestFrame();
    }

    void PickBone(Point click)
    {
        if (rigTools is not { } tools || displayedJoints is not { } joints ||
            displayedRig is not { } rig || softwareFrame is not { } bitmap) return;
        if (ClientSize.Width <= 0 || CanvasHeight <= 0) return;
        Vector2 cursor = new(click.X, click.Y);
        Vector2 displayScale = new(ClientSize.Width / (float)bitmap.Width, CanvasHeight / (float)bitmap.Height);
        float limit = Scale(9), bestScore = limit * limit, bestDepth = float.NegativeInfinity;
        int nearest = -1;
        foreach (var bone in rig.Bones)
        {
            if ((uint)bone.Index >= (uint)joints.Length) continue;
            Vector3 tip = joints[bone.Index];
            Vector2 b = new(tip.X * displayScale.X, tip.Y * displayScale.Y);
            Consider(Vector2.DistanceSquared(cursor, b), tip.Z, bone.Index);
            if ((uint)bone.ParentIndex >= (uint)joints.Length) continue;
            Vector3 root = joints[bone.ParentIndex];
            Vector2 a = new(root.X * displayScale.X, root.Y * displayScale.Y);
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
        UpdatePlacementMarker();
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
            gpu.SetFrame(mesh, yaw, pitch, panX * radius, panY * radius, zoom, mode, helpers, lighting,
                selectedParts, placementTransforms, useBounds);
            gpu.Show();
            UpdatePlacementMarker();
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
        int viewportWidth = Math.Max(16, ClientSize.Width);
        int viewportHeight = Math.Max(16, CanvasHeight);
        int edge = Math.Clamp(Math.Min(viewportWidth, viewportHeight), 16, ModelSurfaceRasterizer.MaximumEdge);
        bool renderBounds = useBounds;
        int targetEdge = renderBounds ? Math.Min(edge, 512) : edge;
        // Preserve the available preview aspect ratio while keeping the CPU raster's pixel count
        // close to the old square fallback. Mesh bounds should not make the preview crop square
        // or add work solely because the pane is wide. Bounds are diagnostic, so cap their CPU
        // preview resolution to avoid making a large viewport feel sluggish.
        double density = targetEdge / Math.Sqrt((double)viewportWidth * viewportHeight);
        density = Math.Min(density, (double)ModelSurfaceRasterizer.MaximumEdge / Math.Max(viewportWidth, viewportHeight));
        int renderWidth = Math.Clamp((int)Math.Round(viewportWidth * density), 16, ModelSurfaceRasterizer.MaximumEdge);
        int renderHeight = Math.Clamp((int)Math.Round(viewportHeight * density), 16, ModelSurfaceRasterizer.MaximumEdge);
        var token = owner.Token;
        var camera = (yaw, pitch, zoom, panX, panY, mode, helpers, lighting, useBounds: renderBounds, selectedParts, placementTransforms);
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
                byte[] pixels = ModelSurfaceRasterizer.Render(value, renderWidth, renderHeight, camera.yaw, camera.pitch,
                    camera.panX * radius, camera.panY * radius, camera.zoom, camera.mode, camera.helpers,
                    false, showSkeleton, camera.lighting, token, showPartBounds: camera.useBounds,
                    prepared: prepared, previewBoneTransforms: bones, highlightedBone: selectedBone,
                    skeletonProjected: projected => joints = projected, selectedParts: camera.selectedParts, placementTransforms: camera.placementTransforms);
                return (Workspace.BitmapFromRgba(pixels, renderWidth, renderHeight), prepared, joints);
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
            UpdatePlacementMarker();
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
        int width = ClientSize.Width, height = CanvasHeight;
        if (width <= 0 || height <= 0) return;
        if (softwareFrame is { } image)
        {
            if (image.Width == width && image.Height == height) e.Graphics.DrawImageUnscaled(image, 0, 0);
            else
            {
                e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                e.Graphics.DrawImage(image, 0, 0, width, height);
            }
        }
        DrawSceneOverlay(e.Graphics);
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
                        selected ? V3UiTheme.Text : V3UiTheme.Muted, markerFlags);
                }
                var shadow = row;
                shadow.Offset(1, 1);
                TextRenderer.DrawText(e.Graphics, bone.Name, font, shadow, Color.Black, flags);
                TextRenderer.DrawText(e.Graphics, bone.Name, font, row, selected ? V3UiTheme.Text : V3UiTheme.Muted, flags);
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
        UpdatePlacementMarker();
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
