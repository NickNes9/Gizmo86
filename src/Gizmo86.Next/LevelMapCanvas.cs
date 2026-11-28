using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Numerics;

sealed class LevelMapCanvas : Control
{
    static readonly Color HarryColor = Color.FromArgb(241, 190, 83);
    static readonly Color CompleteColor = Color.FromArgb(224, 170, 67);
    readonly MapData data;
    readonly Dictionary<LevelMapNode, Vector2> positions;
    readonly RectangleF bounds;
    float zoom;
    Vector2 pan;
    readonly System.Windows.Forms.Timer panTimer = new() { Interval = 16 };
    Vector2 panStart, panTarget;
    float zoomStart, zoomTarget;
    long panStarted;
    Point dragOrigin, lastMouse;
    bool dragged;
    Bitmap? marker;

    public LevelMapCanvas(MapData data)
    {
        this.data = data;
        positions = Arrange(data);
        bounds = RectangleF.FromLTRB(positions.Values.Min(p => p.X) - 85, positions.Values.Min(p => p.Y) - 30,
            positions.Values.Max(p => p.X) + 85, positions.Values.Max(p => p.Y) + 50);
        BackColor = Color.FromArgb(19, 23, 22);
        AccessibleName = "Level connection graph. Drag to pan, scroll to zoom. Use the Level dropdown to select by keyboard.";
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint, true);
        panTimer.Tick += (_, _) =>
        {
            float t = Math.Clamp((Environment.TickCount64 - panStarted) / 285f, 0f, 1f);
            float eased = t * t * (3 - 2 * t);
            pan = Vector2.Lerp(panStart, panTarget, eased);
            zoom = zoomStart + (zoomTarget - zoomStart) * eased;
            if (t >= 1f) panTimer.Stop();
            Invalidate();
        };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal LevelMapNode? Current { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal LevelMapNode? Selected { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool ShowCommunity { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IReadOnlySet<string> ExploredLevelIds { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IReadOnlySet<string> CompletedLevelIds { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public event Action<LevelMapNode>? NodeClicked;

    public void SetMarker(Bitmap? image)
    {
        marker?.Dispose();
        marker = image is null ? null : new Bitmap(image);
        Invalidate();
    }

    public void Fit()
    {
        panTimer.Stop();
        zoom = 0;
        Invalidate();
    }

    public void FocusNode(LevelMapNode? node)
    {
        if (node is null || !positions.TryGetValue(node, out Vector2 point)) return;
        (zoomStart, panStart) = View();
        zoomTarget = Math.Max(.75f, zoomStart);
        panTarget = new Vector2(Width / 2f, Height / 2f) - point * zoomTarget;
        panStarted = Environment.TickCount64;
        panTimer.Start();
    }

    (float Scale, Vector2 Pan) View()
    {
        if (zoom != 0) return (zoom, pan);
        float fit = Math.Max(.05f, Math.Min((Width - 18) / bounds.Width, (Height - 18) / bounds.Height));
        var center = new Vector2(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        return (fit, new Vector2(Width / 2f, Height / 2f) - center * fit);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var (scale, offset) = View();
        PointF Screen(LevelMapNode n)
        {
            Vector2 p = positions[n] * scale + offset;
            return new(p.X, p.Y);
        }

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var mapPen = new Pen(Color.FromArgb(121, 150, 132), 1.2f);
        using var reportedPen = new Pen(Color.FromArgb(188, 159, 216), 1.3f) { DashStyle = DashStyle.Dash };
        using var communityPen = new Pen(Color.FromArgb(180, 130, 77), 1.1f) { DashStyle = DashStyle.Dot };
        using var observedPen = new Pen(Color.FromArgb(121, 225, 143), 1.9f);
        using var inferredPen = new Pen(Color.FromArgb(120, 173, 222), 1.35f) { DashStyle = DashStyle.Dash };
        using var arrow = new AdjustableArrowCap(4, 5);
        foreach (LevelMapEdge edge in data.Edges)
        {
            if (((edge.Community || edge.Inferred) && !ShowCommunity) || edge.From == edge.To) continue;
            Pen pen = edge.Observed ? observedPen : edge.Inferred ? inferredPen :
                edge.Community ? communityPen : edge.Reported ? reportedPen : mapPen;
            if (edge.Directed) pen.CustomEndCap = arrow;
            else pen.EndCap = LineCap.Flat;
            PointF a = Screen(edge.From), b = Screen(edge.To);
            float dx = b.X - a.X, dy = b.Y - a.Y, length = MathF.Sqrt(dx * dx + dy * dy);
            if (length > 8)
                g.DrawLine(pen, a, new PointF(b.X - dx / length * 6, b.Y - dy / length * 6));
        }

        using var normal = new SolidBrush(Color.FromArgb(145, 173, 154));
        using var point = new SolidBrush(Color.FromArgb(163, 143, 174));
        using var selected = new SolidBrush(Color.FromArgb(148, 205, 222));
        using var live = new SolidBrush(HarryColor);
        using var complete = new SolidBrush(CompleteColor);
        using var crash = new SolidBrush(Color.FromArgb(255, 117, 117));
        using var exploredRing = new Pen(Color.FromArgb(92, 216, 147), 2.2f);
        using var completeRing = new Pen(Color.FromArgb(255, 201, 93), 2.6f);
        using var label = new SolidBrush(Color.FromArgb(228, 235, 230));
        using var labelBackground = new SolidBrush(Color.FromArgb(228, BackColor));
        using var labelFont = new Font(Font.FontFamily, Math.Clamp(scale * 13, 8, 16), GraphicsUnit.Pixel);
        using var centered = new StringFormat { Alignment = StringAlignment.Center };
        foreach (LevelMapNode node in data.Nodes.OrderBy(n => n == Current || n == Selected))
        {
            PointF p = Screen(node);
            if (p.X < -110 || p.X > Width + 110 || p.Y < -35 || p.Y > Height + 35) continue;
            bool isLive = node == Current;
            bool isSelected = node == Selected;
            bool isComplete = node.IsLevel && CompletedLevelIds.Contains(node.Id);
            float r = isLive ? 11 : isSelected ? 6 : 3.8f;
            g.FillEllipse(node.CrashObserved ? crash : isLive ? live : isSelected ? selected :
                isComplete ? complete : node.IsLevel ? normal : point,
                p.X - r, p.Y - r, r * 2, r * 2);
            if (isComplete)
                g.DrawEllipse(completeRing, p.X - r - 3, p.Y - r - 3, (r + 3) * 2, (r + 3) * 2);
            if (node.IsLevel && ExploredLevelIds.Contains(node.Id))
                g.DrawEllipse(exploredRing, p.X - r - 3, p.Y - r - 3, (r + 3) * 2, (r + 3) * 2);
            if (isLive)
            {
                if (marker is { } image)
                {
                    g.DrawImage(image, p.X - 20, p.Y - 24, 40, 48);
                }
                else
                    g.DrawString("H", Font, Brushes.Black, new PointF(p.X, p.Y - Font.Height / 2f), centered);
            }
            if (scale < .62f && !isLive && !isSelected && !node.CrashObserved) continue;
            var textAt = new PointF(p.X, p.Y + r + 3);
            SizeF size = g.MeasureString(node.Name, labelFont);
            g.FillRectangle(labelBackground, textAt.X - size.Width / 2, textAt.Y, size.Width, size.Height);
            g.DrawString(node.Name, labelFont, node.CrashObserved ? crash : label, textAt, centered);
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        panTimer.Stop();
        var (scale, offset) = View();
        var cursor = new Vector2(e.X, e.Y);
        zoom = Math.Clamp(scale * MathF.Pow(1.16f, e.Delta / 120f), .12f, 4f);
        pan = cursor - (cursor - offset) * (zoom / scale);
        Invalidate();
        base.OnMouseWheel(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            panTimer.Stop();
            Focus();
            Capture = true;
            dragOrigin = lastMouse = e.Location;
            dragged = false;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Capture && e.Button == MouseButtons.Left)
        {
            dragged |= Math.Abs(e.X - dragOrigin.X) + Math.Abs(e.Y - dragOrigin.Y) >= 5;
            if (dragged)
            {
                var (scale, offset) = View();
                zoom = scale;
                pan = offset + new Vector2(e.X - lastMouse.X, e.Y - lastMouse.Y);
                Invalidate();
            }
            lastMouse = e.Location;
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (Capture && e.Button == MouseButtons.Left)
        {
            Capture = false;
            if (!dragged)
            {
                var (scale, offset) = View();
                Vector2 click = new(e.X, e.Y);
                var nearest = positions.MinBy(n => Vector2.DistanceSquared(n.Value * scale + offset, click));
                if (Vector2.DistanceSquared(nearest.Value * scale + offset, click) < 16 * 16)
                    NodeClicked?.Invoke(nearest.Key);
            }
        }
        base.OnMouseUp(e);
    }

    static Dictionary<LevelMapNode, Vector2> Arrange(MapData map)
    {
        var index = map.Nodes.Select((node, i) => (node, i)).ToDictionary(pair => pair.node, pair => pair.i);
        var links = map.Edges.Select(e => (A: index[e.From], B: index[e.To]))
            .Where(e => e.A != e.B).Select(e => (A: Math.Min(e.A, e.B), B: Math.Max(e.A, e.B))).Distinct().ToArray();
        var connected = links.SelectMany(e => new[] { e.A, e.B }).Distinct().Order().ToArray();
        var positions = new Vector2[map.Nodes.Length];
        var anchors = new Vector2[positions.Length];
        var forces = new Vector2[positions.Length];
        foreach (int i in connected)
        {
            anchors[i] = char.ToLowerInvariant(map.Nodes[i].Id[0]) switch
            {
                'a' => new(320, 260), 'b' => new(970, 260), 'c' => new(320, 740), 's' => new(970, 740),
                _ => new(640, 500)
            };
            positions[i] = anchors[i] + new Vector2(MathF.Cos(i * 2.4f), MathF.Sin(i * 2.4f)) * (28 + i);
        }
        for (int iteration = 0; iteration < 230; iteration++)
        {
            Array.Clear(forces);
            for (int p = 0; p < connected.Length; p++)
            for (int q = p + 1; q < connected.Length; q++)
            {
                int a = connected[p], b = connected[q];
                Vector2 gap = positions[b] - positions[a];
                float d = Math.Max(1, gap.Length());
                if (d > 190) continue;
                Vector2 force = gap / d * Math.Min(10, 4200 / (d * d));
                forces[a] -= force;
                forces[b] += force;
            }
            foreach (var (a, b) in links)
            {
                Vector2 gap = positions[b] - positions[a];
                float d = Math.Max(1, gap.Length());
                Vector2 force = gap / d * ((d - 105) * .013f);
                forces[a] += force;
                forces[b] -= force;
            }
            foreach (int i in connected)
                positions[i] += forces[i] + (anchors[i] - positions[i]) * .014f;
        }
        float right = connected.Select(i => positions[i].X).DefaultIfEmpty(0).Max() + 175;
        int row = 0;
        foreach (int i in Enumerable.Range(0, positions.Length).Except(connected).OrderBy(i => map.Nodes[i].Name))
        {
            positions[i] = new Vector2(right + (row % 3) * 140, 130 + (row / 3) * 55);
            row++;
        }
        return index.ToDictionary(pair => pair.Key, pair => positions[pair.Value]);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            panTimer.Dispose();
            marker?.Dispose();
        }
        base.Dispose(disposing);
    }
}
