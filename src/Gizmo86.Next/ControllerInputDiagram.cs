using System.Drawing.Drawing2D;
using System.Globalization;
using System.Xml.Linq;
using Gizmo86.Core.GameSettings;
using SkiaSharp;

/// <summary>
/// A brand-neutral vector map of the standard DirectInput control groups. Raw numbered
/// buttons use the common generic face-button order; adapter-specific differences remain
/// visible in the adjacent input list rather than being presented as verified labels.
/// </summary>
internal sealed class ControllerInputDiagram : Control
{
    private const float DiagramWidth = 400;
    private const float DiagramHeight = 168;
    private static readonly Color SelectionColor = V3UiTheme.Accent;
    private static readonly Lazy<Bitmap?> ControllerArtwork = new(LoadControllerArtwork);
    private IReadOnlyList<ControllerPreviewInput> _inputs = [];
    private IReadOnlyDictionary<int, string> _actionNames = new Dictionary<int, string>();
    private string? _selectedKey;
    private readonly List<(RectangleF Bounds, ControllerPreviewInput Input)> _hitTargets = [];
    private float _diagramScale = 1;
    private float _diagramOffsetX;
    private float _diagramOffsetY;

    public event EventHandler<string>? InputSelected;

    public ControllerInputDiagram()
    {
        DoubleBuffered = true;
        MinimumSize = new Size(220, 125);
        Size = new Size(400, 168);
        BackColor = V3UiTheme.Input;
        ForeColor = V3UiTheme.Text;
        AccessibleName = "Clickable controller input diagram";
        AccessibleDescription = "Xbox 360-style diagram with generic DirectInput signals. Use the detected-input list below to confirm your device's button numbering.";
        TabStop = true;
    }

    public void SetInputs(IReadOnlyList<ControllerPreviewInput> inputs, string? selectedKey)
    {
        bool changed = _selectedKey != selectedKey || !_inputs.SequenceEqual(inputs);
        _inputs = inputs;
        _selectedKey = selectedKey;
        if (changed) Invalidate();
    }

    public void SetActionNames(IReadOnlyDictionary<int, string> actionNames)
    {
        _actionNames = actionNames;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);

        _diagramScale = Math.Min(Math.Max(0.1f, (Width - 12f) / DiagramWidth),
            Math.Max(0.1f, (Height - 12f) / DiagramHeight));
        _diagramOffsetX = (Width - DiagramWidth * _diagramScale) / 2f;
        _diagramOffsetY = (Height - DiagramHeight * _diagramScale) / 2f;
        GraphicsState state = g.Save();
        g.TranslateTransform(_diagramOffsetX, _diagramOffsetY);
        g.ScaleTransform(_diagramScale, _diagramScale);

        Bitmap? shell = ControllerArtwork.Value;
        bool hasArtwork = shell is not null;
        if (shell is not null)
            g.DrawImage(shell, 0, 0, DiagramWidth, DiagramHeight);
        else
        {
            using GraphicsPath path = ControllerBody(new RectangleF(22, 24, 356, 119));
            using var fill = new SolidBrush(V3UiTheme.Panel);
            using var outline = new Pen(V3UiTheme.BorderStrong, 2);
            g.FillPath(fill, path);
            g.DrawPath(outline, path);
        }

        _hitTargets.Clear();
        ControllerPreviewInput[] inputs = _inputs.ToArray();

        ControllerPreviewInput? InputForCode(int code) => inputs.FirstOrDefault(input =>
            input.GamepadInputCode == code);
        string ActionLabelFor(ControllerPreviewInput? input, string fallback) => input?.GamepadInputCode is int code &&
            _actionNames.TryGetValue(code, out string? label) ? label : fallback;
        ControllerPreviewInput? pov = inputs.FirstOrDefault(input => input.Kind == "D-pad");

        if (hasArtwork)
        {
            // The shell and these landmarks share the embedded SVG's 400 × 168 coordinates.
            // DirectInput can expose a shared trigger axis or use these axes for another control.
            DrawAxis(g, "Z axis", InputForCode(3), 46, 58);
            DrawAxis(g, "Rz axis", InputForCode(8), 302, 58);
            DrawDpad(g, pov, InputForCode(4), InputForCode(5), 165, 76);
            DrawStick(g, "Left stick", InputForCode(1), InputForCode(2), 143, 45);
            DrawStick(g, "Right stick", InputForCode(6), InputForCode(7), 217, 76);
            DrawFaceButton(g, 1, 248, 61);
            DrawFaceButton(g, 2, 263, 48);
            DrawFaceButton(g, 3, 234, 47);
            DrawFaceButton(g, 4, 250, 34);
        }
        else
        {
            DrawAxis(g, "Z axis", InputForCode(3), 97, 38);
            DrawAxis(g, "Rz axis", InputForCode(8), 278, 38);
            DrawDpad(g, pov, InputForCode(4), InputForCode(5), 72, 93);
            DrawStick(g, "Left stick", InputForCode(1), InputForCode(2), 142, 101);
            DrawStick(g, "Right stick", InputForCode(6), InputForCode(7), 249, 101);
            DrawFaceButton(g, 1, 323, 112);
            DrawFaceButton(g, 2, 341, 94);
            DrawFaceButton(g, 3, 305, 94);
            DrawFaceButton(g, 4, 323, 76);
        }

        g.Restore(state);

        void DrawAxis(Graphics graphics, string label, ControllerPreviewInput? input, float x, float y)
        {
            RectangleF target = new(x, y, 52, 22);
            AddTarget(target, input);
            DrawNode(graphics, target, input, ActionLabelFor(input, label), compact: true);
        }

        void DrawDpad(Graphics graphics, ControllerPreviewInput? povInput, ControllerPreviewInput? xInput,
            ControllerPreviewInput? yInput, float x, float y)
        {
            (int horizontal, int vertical) = ControllerInputPreview.ReadDpad(povInput, xInput, yInput);
            bool selected = IsSelected(povInput) || IsSelected(xInput) || IsSelected(yInput);
            RectangleF baseCircle = new(x - 19, y - 19, 38, 38);
            using var brush = new SolidBrush(V3UiTheme.Panel);
            using var outline = new Pen(selected ? SelectionColor : V3UiTheme.BorderStrong, selected ? 2 : 1);
            graphics.FillEllipse(brush, baseCircle);
            graphics.DrawEllipse(outline, baseCircle);

            var directions = new (string Label, float X, float Y, bool Active, ControllerPreviewInput? Axis)[]
            {
                ("↑", x, y - 12, vertical < 0, yInput), ("→", x + 12, y, horizontal > 0, xInput),
                ("↓", x, y + 12, vertical > 0, yInput), ("←", x - 12, y, horizontal < 0, xInput)
            };
            foreach (var (label, cx, cy, active, axis) in directions)
            {
                RectangleF dir = new(cx - 8, cy - 8, 16, 16);
                using var dirFill = new SolidBrush(active ? V3UiTheme.Good : V3UiTheme.Raised);
                graphics.FillRectangle(dirFill, dir);
                DrawText(graphics, label, cx - 4, cy - 6, 9, V3UiTheme.Text);
                AddTarget(dir, povInput is { IsActive: true } ? povInput : axis ?? povInput);
            }
            if (povInput is null && xInput is null && yInput is null)
                DrawText(graphics, "D-pad", x - 17, y + 24, 6, V3UiTheme.Muted);
        }

        void DrawStick(Graphics graphics, string label, ControllerPreviewInput? horizontal,
            ControllerPreviewInput? vertical, float x, float y)
        {
            var baseCircle = new RectangleF(x - 15, y - 15, 30, 30);
            bool active = horizontal?.IsActive == true || vertical?.IsActive == true;
            bool selected = IsSelected(horizontal) || IsSelected(vertical);
            using var baseFill = new SolidBrush(V3UiTheme.Panel);
            using var baseOutline = new Pen(selected ? SelectionColor : V3UiTheme.BorderStrong, selected ? 2 : 1);
            graphics.FillEllipse(baseFill, baseCircle);
            graphics.DrawEllipse(baseOutline, baseCircle);
            float hx = (float)Math.Clamp(horizontal?.NormalizedValue ?? 0, -1, 1);
            float vy = (float)Math.Clamp(vertical?.NormalizedValue ?? 0, -1, 1);
            var knob = new RectangleF(x + hx * 8 - 6, y + vy * 8 - 6, 12, 12);
            using var knobFill = new SolidBrush(active ? V3UiTheme.Good : V3UiTheme.Raised);
            using var knobOutline = new Pen(selected ? SelectionColor : V3UiTheme.BorderStrong, selected ? 2 : 1);
            graphics.FillEllipse(knobFill, knob);
            graphics.DrawEllipse(knobOutline, knob);

            float tagY = hasArtwork && label == "Left stick" ? y - 34 : y + 17;
            RectangleF xTag = new(x - 22, tagY, 20, 13);
            RectangleF yTag = new(x + 2, tagY, 20, 13);
            AddTarget(xTag, horizontal);
            AddTarget(yTag, vertical);
            DrawNode(graphics, xTag, horizontal, "X", compact: true);
            DrawNode(graphics, yTag, vertical, "Y", compact: true);
            DrawText(graphics, label, x - 18, tagY + 14, 7, V3UiTheme.Muted);
        }

        void DrawFaceButton(Graphics graphics, int number, float x, float y)
        {
            int code = GameInputBindings.GamepadButtonCodeFirst + number - 1;
            ControllerPreviewInput? input = InputForCode(code);
            var target = new RectangleF(x - 8, y - 8, 16, 16);
            AddTarget(target, input);
            Color fillColor = input?.IsActive == true ? V3UiTheme.Good :
                IsSelected(input) ? V3UiTheme.Hover : V3UiTheme.Raised;
            using var fill = new SolidBrush(fillColor);
            using var outline = new Pen(IsSelected(input) ? SelectionColor : V3UiTheme.BorderStrong, IsSelected(input) ? 2 : 1);
            graphics.FillEllipse(fill, target);
            graphics.DrawEllipse(outline, target);
            DrawText(graphics, number.ToString(CultureInfo.InvariantCulture), x - 3, y - 5, 7, V3UiTheme.Text);
            if (_actionNames.TryGetValue(code, out string? action))
            {
                (float labelX, float labelY) = hasArtwork ? number switch
                {
                    1 => (274, 77), 2 => (276, 36),
                    3 => (185, 25), _ => (260, 13)
                } : number switch
                {
                    1 => (x - 55, y + 9), 2 => (x + 10, y - 3),
                    3 => (x - 63, y - 5), _ => (x + 8, y - 19)
                };
                RectangleF labelBounds = new(labelX, labelY, 58, 13);
                using var labelBack = new SolidBrush(Color.FromArgb(220, V3UiTheme.Panel));
                graphics.FillRectangle(labelBack, labelBounds);
                DrawCaption(graphics, action, labelBounds, 5.5f, V3UiTheme.Text);
            }
        }

        void DrawNode(Graphics graphics, RectangleF bounds, ControllerPreviewInput? input, string fallback,
            bool compact)
        {
            Color fillColor = input?.IsActive == true ? V3UiTheme.Good :
                IsSelected(input) ? V3UiTheme.Hover : V3UiTheme.Raised;
            using var fill = new SolidBrush(fillColor);
            using var outline = new Pen(IsSelected(input) ? SelectionColor : V3UiTheme.BorderStrong, IsSelected(input) ? 2 : 1);
            using GraphicsPath path = Rounded(bounds, compact ? 5 : 8);
            graphics.FillPath(fill, path);
            graphics.DrawPath(outline, path);
            DrawCaption(graphics, compact && bounds.Width <= 20 ? fallback :
                input is null ? fallback : ActionLabelFor(input, input.Name), bounds,
                compact ? 6 : 7, input is null ? V3UiTheme.Muted : V3UiTheme.Text);
        }

        bool IsSelected(ControllerPreviewInput? input) => input is not null && input.Key == _selectedKey;
        void AddTarget(RectangleF bounds, ControllerPreviewInput? input)
        {
            if (input is not null) _hitTargets.Add((bounds, input));
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        PointF point = new((e.X - _diagramOffsetX) / _diagramScale,
            (e.Y - _diagramOffsetY) / _diagramScale);
        foreach ((RectangleF bounds, ControllerPreviewInput input) in _hitTargets)
        {
            if (!bounds.Contains(point)) continue;
            _selectedKey = input.Key;
            Focus();
            Invalidate();
            InputSelected?.Invoke(this, input.Key);
            return;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        ControllerPreviewInput[] visible = _hitTargets.Select(target => target.Input)
            .DistinctBy(input => input.Key).ToArray();
        if (visible.Length == 0) return;
        int index = Array.FindIndex(visible, input => input.Key == _selectedKey);
        int? change = e.KeyCode switch
        {
            Keys.Left => -1, Keys.Right => 1, Keys.Up => -4, Keys.Down => 4,
            Keys.Enter or Keys.Space => 0, _ => null
        };
        if (change is not int offset) return;
        int next = index < 0 ? 0 : Math.Clamp(index + offset, 0, visible.Length - 1);
        _selectedKey = visible[next].Key;
        Invalidate();
        InputSelected?.Invoke(this, _selectedKey);
        e.Handled = true;
        e.SuppressKeyPress = true;
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    private static void DrawCaption(Graphics graphics, string text, RectangleF bounds, float size, Color color)
    {
        using var font = V3UiTheme.CreateFont(size, FontStyle.Regular, clean: true, unit: GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        graphics.DrawString(text, font, brush, RectangleF.Inflate(bounds, -1, -1), format);
    }

    private static void DrawText(Graphics graphics, string text, float x, float y, float size, Color color)
    {
        using var font = V3UiTheme.CreateFont(size, FontStyle.Regular, clean: true, unit: GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        graphics.DrawString(text, font, brush, x, y);
    }

    private static Bitmap? LoadControllerArtwork()
    {
        using Stream? stream = typeof(ControllerInputDiagram).Assembly.GetManifestResourceStream("Gizmo.Controller.Xbox360Shell");
        if (stream is null) return null;
        XNamespace svg = "http://www.w3.org/2000/svg";
        string? pathData = (string?)XDocument.Load(stream).Root?.Element(svg + "path")?.Attribute("d");
        if (pathData is null) return null;
        using SKPath? outline = SKPath.ParseSvgPathData(pathData);
        if (outline is null || outline.IsEmpty) return null;
        const int density = 3;
        using var surface = SKSurface.Create(new SKImageInfo((int)DiagramWidth * density, (int)DiagramHeight * density));
        if (surface is null) return null;
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.Scale(density);
        using var fill = new SKPaint { Color = new SKColor(V3UiTheme.Panel.R, V3UiTheme.Panel.G, V3UiTheme.Panel.B), IsAntialias = true };
        using var stroke = new SKPaint { Color = new SKColor(V3UiTheme.BorderStrong.R, V3UiTheme.BorderStrong.G, V3UiTheme.BorderStrong.B), StrokeWidth = 1.5f,
            Style = SKPaintStyle.Stroke, IsAntialias = true };
        surface.Canvas.DrawPath(outline, fill);
        surface.Canvas.DrawPath(outline, stroke);
        using SKImage image = surface.Snapshot();
        using SKData encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        using Stream png = encoded.AsStream();
        using var decoded = new Bitmap(png);
        return new Bitmap(decoded);
    }

    private static GraphicsPath ControllerBody(RectangleF bounds)
    {
        float x = bounds.Left, y = bounds.Top, w = bounds.Width, h = bounds.Height;
        var path = new GraphicsPath();
        path.AddBezier(x + w * .19f, y, x + w * .07f, y, x + w * .04f, y + h * .20f, x, y + h * .71f);
        path.AddBezier(x, y + h * .71f, x - w * .015f, y + h * .98f, x + w * .06f, y + h, x + w * .15f, y + h);
        path.AddBezier(x + w * .15f, y + h, x + w * .22f, y + h, x + w * .23f, y + h * .90f, x + w * .30f, y + h * .90f);
        path.AddLine(x + w * .30f, y + h * .90f, x + w * .70f, y + h * .90f);
        path.AddBezier(x + w * .70f, y + h * .90f, x + w * .77f, y + h * .90f, x + w * .78f, y + h, x + w * .85f, y + h);
        path.AddBezier(x + w * .85f, y + h, x + w * .94f, y + h, x + w * 1.015f, y + h * .98f, x + w, y + h * .71f);
        path.AddBezier(x + w, y + h * .71f, x + w * .96f, y + h * .20f, x + w * .93f, y, x + w * .81f, y);
        path.CloseFigure();
        return path;
    }

    private static GraphicsPath Rounded(RectangleF bounds, int radius)
    {
        float diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
