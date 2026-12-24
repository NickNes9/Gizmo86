using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;

/// <summary>Interactive level preview for a placement selected in the surrounding editor.</summary>
sealed class LevelSceneView : UserControl
{
    readonly ModelViewport viewport = new() { Dock = DockStyle.Fill };
    readonly ComboBox renderMode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 156, AccessibleName = "Scene render mode" };
    readonly CheckBox lighting = new() { Text = "Lighting", Checked = true, AutoSize = true };
    readonly Label status = new() { Dock = DockStyle.Bottom, Height = 50, AutoEllipsis = true, ForeColor = V3UiTheme.Muted };
    readonly Dictionary<LevelSceneTool, Button> toolButtons = [];
    LevelPlacementTransform? placement;
    LevelSceneTool tool;

    public LevelSceneView()
    {
        AccessibleName = "Level scene view";
        BackColor = V3UiTheme.Input;
        renderMode.Items.AddRange(["Textured", "Solid", "Wireframe", "Texture + wire"]);
        renderMode.SelectedIndex = 0;
        renderMode.SelectedIndexChanged += (_, _) => ApplyOptions();
        lighting.CheckedChanged += (_, _) => ApplyOptions();

        var tools = Toolbar();
        AddTool(tools, LevelSceneTool.Select, "Q Select");
        AddTool(tools, LevelSceneTool.Move, "W Move");
        AddTool(tools, LevelSceneTool.Rotate, "E Rotate");
        AddTool(tools, LevelSceneTool.Scale, "R Scale");
        var display = Toolbar();
        var reset = new Button { Text = "Frame scene", AutoSize = true };
        reset.Click += (_, _) => viewport.ResetCamera();
        var frame = new Button { Text = "Frame selected (F)", AutoSize = true };
        frame.Click += (_, _) => viewport.FrameSelection();
        var top = new Button { Text = "Top (7)", AutoSize = true };
        top.Click += (_, _) => viewport.TopView();
        display.Controls.AddRange([renderMode, lighting, reset, frame, top]);

        Controls.Add(viewport);
        Controls.Add(status);
        Controls.Add(display);
        Controls.Add(tools);
        V3UiTheme.ApplyPage(this);

        viewport.PlacementShortcut += key =>
        {
            if (key is Keys.F or Keys.Decimal) { viewport.FrameSelection(); return; }
            if (key == Keys.NumPad7) { viewport.TopView(); return; }
            SetTool(key switch
        {
            Keys.W => LevelSceneTool.Move,
            Keys.E => LevelSceneTool.Rotate,
            Keys.R => LevelSceneTool.Scale,
            _ => LevelSceneTool.Select
            });
        };
        viewport.ScenePicked += (id, material) => ScenePicked?.Invoke(id, material);
        viewport.PlacementEdited += position =>
        {
            placement = position;
            UpdateStatus();
            TransformChanged?.Invoke(position);
        };
        SetTool(LevelSceneTool.Select);
        ApplyOptions();
    }

    public event Action<LevelPlacementTransform>? TransformChanged;
    public event Action<LevelSceneTool>? ToolChanged;
    public event Action<uint?, int?>? ScenePicked;
    public void SetPlacements(IReadOnlyDictionary<uint, Vector3> points) => viewport.SetPlacements(points);
    public void SelectParts(IReadOnlySet<int>? parts) => viewport.SelectParts(parts);
    public void SetPlacementTransforms(IReadOnlyDictionary<uint,Matrix4x4> transforms) => viewport.SetPlacementTransforms(transforms);
    public void FrameSelection() => viewport.FrameSelection();
    public void FrameScene() => viewport.ResetCamera();

    public void SetScene(ModelSurface? surface)
    {
        SelectPlacement(null);
        viewport.SetModel(surface);
        viewport.ResetCamera();
    }

    public void SelectPlacement(LevelPlacementTransform? position, uint? id = null)
    {
        placement = position;
        viewport.SelectPlacement(position,id);
        UpdateStatus();
    }

    static FlowLayoutPanel Toolbar() => new()
    {
        Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = true, Padding = new Padding(3), Margin = Padding.Empty
    };

    void AddTool(FlowLayoutPanel bar, LevelSceneTool value, string text)
    {
        var button = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, Margin = new Padding(2) };
        button.Click += (_, _) =>
        {
            SetTool(value);
            viewport.Focus();
        };
        toolButtons.Add(value, button);
        bar.Controls.Add(button);
    }

    void SetTool(LevelSceneTool value)
    {
        tool = value;
        viewport.SetPlacementTool(value);
        foreach (var (item, button) in toolButtons)
            V3UiTheme.ApplySubviewButtonState(button, item == tool);
        UpdateStatus();
        ToolChanged?.Invoke(value);
    }

    void ApplyOptions()
    {
        var mode = renderMode.SelectedIndex switch
        {
            1 => PreviewRenderMode.Solid,
            2 => PreviewRenderMode.Wireframe,
            3 => PreviewRenderMode.TexturedWireframe,
            _ => PreviewRenderMode.Textured
        };
        viewport.SetOptions(mode, false, lighting.Checked, false);
    }

    void UpdateStatus()
    {
        string selected = placement is LevelPlacementTransform p
            ? $"XYZ {p.Position.X:0.##}, {p.Position.Y:0.##}, {p.Position.Z:0.##}"
              + (p.Rotation is Quaternion q ? $"    Rotation {q.X:0.###}, {q.Y:0.###}, {q.Z:0.###}, {q.W:0.###}" : "")
              + (p.Scale is Vector3 scale ? $"    Scale {scale.X:0.##}, {scale.Y:0.##}, {scale.Z:0.##}" : "")
            : "Select a placement in the editor.";
        string action = tool switch
        {
            LevelSceneTool.Move => "Drag an axis to move along it, or the center to move in the view plane.",
            LevelSceneTool.Rotate => placement?.Rotation.HasValue == true ? "Drag a colored ring to rotate around its world axis." : "Rotation is unavailable for this mesh or placement.",
            LevelSceneTool.Scale => placement?.UniformScaleOnly == true ? "Drag the center handle for uniform scale."
                : placement?.Scale.HasValue == true ? "Drag an axis to scale locally, or the center for uniform scale."
                : "Scale is unavailable for this mesh or placement.",
            _ => "Left drag to orbit, right/middle drag to pan, wheel to zoom."
        };
        status.Text = selected + Environment.NewLine + action;
    }
}

/// <summary>Clickable projected origins for decoded entities with no associated mesh.</summary>
sealed class LevelPlacementPoints
{
    PointF[] points = [];
    public void SetPoints(PointF[] values) => points = values;

    public void DrawOverlay(Graphics graphics)
    {
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var fill = new SolidBrush(Color.FromArgb(35,38,44));
        using var stroke = new Pen(Color.FromArgb(220,190,125), 1.5f);
        foreach (var p in points)
        {
            graphics.FillEllipse(fill,p.X-4,p.Y-4,8,8);
            graphics.DrawEllipse(stroke,p.X-4,p.Y-4,8,8);
        }
    }
}
