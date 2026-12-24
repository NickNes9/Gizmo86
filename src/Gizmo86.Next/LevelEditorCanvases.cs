using System.Drawing.Drawing2D;
using System.Numerics;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Mods;

sealed class LevelPlacementCanvas : Control
{
    IReadOnlyList<PcLevelPlacement> objects = [];
    readonly Dictionary<uint, Vector3> positions = [];
    uint? selected;
    bool dragging;
    float scale = 1;
    Vector2 center;
    public event Action<uint?>? SelectionChanged;
    public event Action<uint, Vector3>? PositionCommitted;

    public LevelPlacementCanvas()
    {
        DoubleBuffered = true; BackColor = V3UiTheme.Panel; TabStop = true;
        AccessibleName = "Top down level placements";
    }

    public void SetObjects(IReadOnlyList<PcLevelPlacement> items, IReadOnlyDictionary<uint, Vector3> edits)
    {
        objects = items.Where(p => p.PositionOffset >= 0).GroupBy(p => p.Id)
            .Where(g => g.Count() == 1).Select(g => g.First()).ToArray();
        positions.Clear();
        foreach (var p in objects) positions[p.Id] = edits.GetValueOrDefault(p.Id, p.Position);
        selected = null; dragging = false; Fit(); Invalidate();
    }

    public void Select(uint? id) { selected = id; Invalidate(); }
    public void UpdatePosition(uint id, Vector3 p) { if (positions.ContainsKey(id)) positions[id] = p; Invalidate(); }
    public void Fit()
    {
        if (positions.Count == 0) { center = Vector2.Zero; scale = 1; return; }
        float minX = positions.Values.Min(p => p.X), maxX = positions.Values.Max(p => p.X);
        float minY = positions.Values.Min(p => p.Y), maxY = positions.Values.Max(p => p.Y);
        center = new((minX + maxX) / 2, (minY + maxY) / 2);
        scale = Math.Max(.001f, Math.Min(Math.Max(1, ClientSize.Width - 80) / Math.Max(10, maxX - minX),
            Math.Max(1, ClientSize.Height - 80) / Math.Max(10, maxY - minY)));
        Invalidate();
    }
    PointF Screen(Vector3 p) => new(ClientSize.Width / 2f + (p.X - center.X) * scale,
        ClientSize.Height / 2f - (p.Y - center.Y) * scale);
    protected override void OnResize(EventArgs e) { base.OnResize(e); Fit(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        foreach (var p in objects)
        {
            PointF pt = Screen(positions[p.Id]); bool active = selected == p.Id;
            using var brush = new SolidBrush(active ? V3UiTheme.Accent : Color.SteelBlue);
            float r = active ? 7 : 5; g.FillEllipse(brush, pt.X-r, pt.Y-r, r*2, r*2);
            if (active) TextRenderer.DrawText(g, p.Name + " · " + p.Id.ToString("X8"), Font,
                new Point((int)pt.X+10,(int)pt.Y-10), V3UiTheme.Text);
        }
        TextRenderer.DrawText(g, "Top-down · drag a marker to move X/Y", Font, new Point(8,8), V3UiTheme.Muted);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var hit = objects.Select(p => (p.Id, Distance: Math.Abs(Screen(positions[p.Id]).X-e.X) +
            Math.Abs(Screen(positions[p.Id]).Y-e.Y))).OrderBy(p => p.Distance).FirstOrDefault();
        selected = hit.Distance <= 13 && positions.ContainsKey(hit.Id) ? hit.Id : null;
        dragging = selected.HasValue; if (dragging) Capture = true;
        SelectionChanged?.Invoke(selected); Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging || selected is not uint id) return;
        Vector3 p = positions[id];
        positions[id] = new(center.X + (e.X - ClientSize.Width / 2f) / scale,
            center.Y - (e.Y - ClientSize.Height / 2f) / scale, p.Z);
        Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!dragging || selected is not uint id) return;
        dragging = false; Capture = false; PositionCommitted?.Invoke(id, positions[id]);
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (Capture || !dragging || selected is not uint id) return;
        dragging = false; PositionCommitted?.Invoke(id, positions[id]);
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    { base.OnMouseWheel(e); scale = Math.Clamp(scale * (e.Delta > 0 ? 1.2f : 1/1.2f), .001f, 1000); Invalidate(); }
}

sealed class TriggerGraphCanvas : Control
{
    LevelTriggerGraph? graph;
    string? selected, linking;
    Point dragStart;
    PointF nodeStart;
    bool dragging;
    float dragScale = 1;
    public event Action<LevelTriggerGraph>? Changed;
    public event Action<string?>? SelectionChanged;
    public TriggerGraphCanvas() { DoubleBuffered = true; BackColor = V3UiTheme.Panel; TabStop = true; AccessibleName = "Trigger node graph"; }
    public void SetGraph(LevelTriggerGraph? value) { graph = value; selected = linking = null; Invalidate(); }
    static RectangleF Box(TriggerNode n) => new(n.CanvasX, n.CanvasY, 205, 68);
    static PointF Input(TriggerNode n) => new(n.CanvasX, n.CanvasY + 34);
    static PointF Output(TriggerNode n) => new(n.CanvasX + 205, n.CanvasY + 34);
    float ViewScale => dragging ? dragScale : graph is { Nodes.Length: > 0 } ? Math.Max(.15f, Math.Min(1,
        Math.Min((ClientSize.Width - 16f) / Math.Max(1, graph.Nodes.Max(n => n.CanvasX + 215)),
            (ClientSize.Height - 16f) / Math.Max(1, graph.Nodes.Max(n => n.CanvasY + 78))))) : 1;
    Point GraphPoint(Point p) => new((int)(p.X / ViewScale), (int)(p.Y / ViewScale));
    static bool Near(Point p, PointF q) => Math.Abs(p.X-q.X)+Math.Abs(p.Y-q.Y) < 15;
    void Publish(LevelTriggerGraph value) { graph = value; Changed?.Invoke(value); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        if (graph is null) return;
        g.ScaleTransform(ViewScale, ViewScale);
        using var textBrush = new SolidBrush(V3UiTheme.Text);
        using var mutedBrush = new SolidBrush(V3UiTheme.Muted);
        foreach (var link in graph.Links)
        {
            var a = graph.Nodes.FirstOrDefault(n => n.Id == link.From);
            var b = graph.Nodes.FirstOrDefault(n => n.Id == link.To);
            if (a is null || b is null) continue;
            using var pen = new Pen(V3UiTheme.Accent, 2);
            g.DrawBezier(pen, Output(a), new(Output(a).X+45,Output(a).Y), new(Input(b).X-45,Input(b).Y), Input(b));
        }
        foreach (var n in graph.Nodes)
        {
            RectangleF r = Box(n);
            using var fill = new SolidBrush(V3UiTheme.Raised);
            using var outline = new Pen(n.Id == selected ? V3UiTheme.Accent : V3UiTheme.Muted, 1);
            g.FillRectangle(fill,r); g.DrawRectangle(outline,r.X,r.Y,r.Width,r.Height);
            g.DrawString(n.Kind == "enter-area" ? "Enter area" : "Change level", Font, textBrush, r.X + 10, r.Y + 8);
            g.DrawString(n.Kind == "enter-area" ? $"Radius {n.Radius:0.##}" : $"Level {n.DestinationLevel:X8}",
                Font, mutedBrush, r.X + 10, r.Y + 35);
            foreach (var p in n.Kind == "enter-area" ? new[]{Output(n)} : new[]{Input(n)})
            {
                using var port = new SolidBrush(V3UiTheme.Accent); g.FillEllipse(port,p.X-6,p.Y-6,12,12);
            }
        }
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (graph is null || e.Button != MouseButtons.Left) return;
        Point point = GraphPoint(e.Location);
        foreach (var n in graph.Nodes)
        {
            if (n.Kind == "enter-area" && Near(point, Output(n))) { linking = n.Id; return; }
            if (n.Kind == "change-level" && Near(point, Input(n)) && linking != null)
            { Publish(graph with { Links = [new(linking,n.Id)] }); linking = null; return; }
            if (!Box(n).Contains(point)) continue;
            selected = n.Id; SelectionChanged?.Invoke(selected);
            dragScale = ViewScale; dragging = true; Capture = true; dragStart = point; nodeStart = new(n.CanvasX,n.CanvasY);
            Invalidate(); return;
        }
        linking = selected = null; SelectionChanged?.Invoke(null); Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!dragging || graph is null) return;
        Point point = GraphPoint(e.Location);
        float x = Math.Clamp(nodeStart.X + point.X - dragStart.X, 10, 2000);
        float y = Math.Clamp(nodeStart.Y + point.Y - dragStart.Y, 10, 2000);
        Publish(graph with { Nodes = graph.Nodes.Select(n => n.Id == selected ? n with { CanvasX=x, CanvasY=y } : n).ToArray() });
    }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; Capture = false; }
    public void Disconnect() { if (graph != null) Publish(graph with { Links = [] }); }
    public void Connect()
    {
        if (graph == null) return;
        var a = graph.Nodes.Single(n => n.Kind == "enter-area");
        var b = graph.Nodes.Single(n => n.Kind == "change-level");
        Publish(graph with { Links = [new(a.Id,b.Id)] });
    }
}
