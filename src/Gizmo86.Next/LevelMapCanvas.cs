using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Numerics;

sealed class LevelMapCanvas : Control
{
    static readonly Color HarryColor = Color.FromArgb(241, 190, 83);
    readonly MapData data;
    readonly LevelMapNode[] worldRouteNodes;
    readonly Dictionary<LevelMapNode, Vector2> positions;
    readonly Dictionary<string, Bitmap> nodeIcons = new(StringComparer.OrdinalIgnoreCase);
    readonly RectangleF bounds;
    Bitmap? jnEasterEgg;
    float zoom;
    Vector2 pan;
    readonly System.Windows.Forms.Timer panTimer = new() { Interval = 16 };
    readonly ToolTip nodeToolTip = V3UiTheme.CreateToolTip();
    Vector2 panStart, panTarget;
    float zoomStart, zoomTarget;
    long panStarted;
    Point dragOrigin, lastMouse;
    bool dragged;
    Bitmap? marker;

    public LevelMapCanvas(MapData data)
    {
        this.data = data;
        var routeNodeIds = data.Edges.SelectMany(edge => new[] { edge.From.Id, edge.To.Id })
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var routeNodes = data.Nodes.Where(node => routeNodeIds.Contains(node.Id)).ToArray();
        worldRouteNodes = routeNodes.Length > 0 ? routeNodes : data.Nodes;
        positions = Arrange(data);
        Vector2[] routePositions = worldRouteNodes.Select(node => positions[node]).ToArray();
        float left = routePositions.Min(p => p.X) - 85;
        float top = routePositions.Min(p => p.Y) - 30;
        float right = routePositions.Max(p => p.X) + 85;
        float bottom = routePositions.Max(p => p.Y) + 50;
        bounds = RectangleF.FromLTRB(left, top, right, bottom);
        BackColor = V3UiTheme.Input;
        AccessibleName = "World route map. Drag to pan, scroll to zoom, or hover a marker for its name.";
        AccessibleDescription = "Shows connected world-map destinations and route leads. The Level dropdown remains available for other installed levels. Markers use Pitfall's undiscovered, visited, and current icons; a gold outline marks levels tracked as complete in this Gizmo profile.";
        nodeToolTip.Popup += (_, e) =>
        {
            if (e.AssociatedControl is not { } associatedControl) return;
            string text = nodeToolTip.GetToolTip(associatedControl) ?? string.Empty;
            using Font font = V3UiTheme.CreateFont(9, clean: true);
            Size measured = TextRenderer.MeasureText(text, font, new Size(V3UiTheme.Dips(this, 380), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            e.ToolTipSize = new Size(V3UiTheme.Dips(this, 400), measured.Height + V3UiTheme.Dips(this, 18));
        };
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint, true);
        LoadBuiltInNodeArtwork();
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
    internal bool ShowTeleportRoutes { get; set; } = true;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool ShowNormalRoutes { get; set; } = true;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool ShowShortcutRoutes { get; set; } = true;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IReadOnlySet<string> ExploredLevelIds { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IReadOnlySet<string> CompletedLevelIds { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<LevelMapNode, string>? NodeDetails { get; set; }
    public event Action<LevelMapNode>? NodeClicked;

    public void SetMarker(Bitmap? image)
    {
        marker?.Dispose();
        marker = image is null ? null : new Bitmap(image);
        Invalidate();
    }

    public void SetNodeIcons(IReadOnlyDictionary<string, Bitmap> images)
    {
        foreach ((string state, Bitmap image) in images)
        {
            if (nodeIcons.Remove(state, out Bitmap? previous)) previous.Dispose();
            nodeIcons[state] = new Bitmap(image);
        }
        Invalidate();
    }

    void LoadBuiltInNodeArtwork()
    {
        var resources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["objective:idol"] = "Gizmo.Map.Objective.Idol",
            ["objective:explorer"] = "Gizmo.Map.Objective.Explorer",
            ["objective:shaman"] = "Gizmo.Map.Objective.Shaman",
            ["artifact:chameleon"] = "Gizmo.Map.Artifact.Chameleon",
            ["artifact:monkey"] = "Gizmo.Map.Artifact.Monkey",
            ["artifact:penguin"] = "Gizmo.Map.Artifact.Penguin",
            ["artifact:scorpion"] = "Gizmo.Map.Artifact.Scorpion"
        };
        foreach ((string key, string resource) in resources)
        {
            using Stream? stream = typeof(LevelMapCanvas).Assembly.GetManifestResourceStream(resource);
            if (stream is null) continue;
            using var source = new Bitmap(stream);
            nodeIcons[key] = new Bitmap(source);
        }
        using (Stream? stream = typeof(LevelMapCanvas).Assembly.GetManifestResourceStream("Gizmo.Map.EasterEgg.JN"))
        {
            if (stream is not null)
            {
                using var source = new Bitmap(stream);
                jnEasterEgg = new Bitmap(source);
            }
        }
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
        V3UiTheme.DrawMapDots(this, e);
        var (scale, offset) = View();
        PointF Screen(LevelMapNode n)
        {
            Vector2 p = positions[n] * scale + offset;
            return new(p.X, p.Y);
        }

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var mapPen = new Pen(Color.FromArgb(121, 150, 132), 2f);
        using var reportedPen = new Pen(Color.FromArgb(188, 159, 216), 2f) { DashStyle = DashStyle.Dash };
        using var communityPen = new Pen(Color.FromArgb(180, 130, 77), 2f) { DashStyle = DashStyle.Dot };
        using var observedPen = new Pen(Color.FromArgb(121, 225, 143), 2.4f);
        using var inferredPen = new Pen(Color.FromArgb(120, 173, 222), 2f) { DashStyle = DashStyle.Dash };
        foreach (LevelMapEdge edge in data.Edges)
        {
            if (((edge.Community || edge.Inferred) && !ShowCommunity) || edge.From == edge.To ||
                !WorldMapPresentation.IsVisible(edge.Source, ShowTeleportRoutes, ShowNormalRoutes, ShowShortcutRoutes)) continue;
            Pen pen = edge.Observed ? observedPen : edge.Inferred ? inferredPen :
                edge.Community ? communityPen : edge.Reported ? reportedPen : mapPen;
            PointF a = Screen(edge.From), b = Screen(edge.To);
            float sourceRadius = ConnectionRadius(edge.From, scale);
            float targetRadius = ConnectionRadius(edge.To, scale);
            WorldMapLineSegment line = WorldMapPresentation.TrimLine(a, b, sourceRadius, targetRadius);
            float dx = line.End.X - line.Start.X, dy = line.End.Y - line.Start.Y;
            if (dx * dx + dy * dy > 9)
            {
                g.DrawLine(pen, line.Start, line.End);
                if (edge.Directed && WorldMapPresentation.ArrowHead(line.Start, line.End,
                        WorldMapPresentation.RouteArrowWidth, WorldMapPresentation.RouteArrowLength) is { } head)
                {
                    using var arrowBrush = new SolidBrush(pen.Color);
                    g.FillPolygon(arrowBrush, [head.Tip, head.BaseLeft, head.BaseRight]);
                }
            }
        }

        // A tiny, undisclosed easter egg sits beyond the fitted map's upper-left bounds.
        // It appears only when the player pans far enough beyond the normal map bounds.
        if (jnEasterEgg is { } easterEgg)
        {
            PointF secret = new((bounds.Left - 480) * scale + offset.X,
                (bounds.Top - 300) * scale + offset.Y);
            g.DrawImage(easterEgg, secret.X - 32, secret.Y - 32, 64, 64);
        }

        using var point = new SolidBrush(Color.FromArgb(163, 143, 174));
        using var selected = new SolidBrush(Color.FromArgb(148, 205, 222));
        using var live = new SolidBrush(HarryColor);
        using var crash = new SolidBrush(Color.FromArgb(255, 117, 117));
        using var completeRing = new Pen(Color.FromArgb(255, 201, 93), 2.6f);
        using var selectedRing = new Pen(Color.FromArgb(143, 204, 231), 1.8f);
        using var crashRing = new Pen(Color.FromArgb(255, 117, 117), 2.2f);
        using var label = new SolidBrush(Color.FromArgb(228, 235, 230));
        using var labelBackground = new SolidBrush(Color.FromArgb(228, BackColor));
        using var labelFont = new Font(Font.FontFamily, WorldMapPresentation.LevelLabelFontSize(scale), GraphicsUnit.Pixel);
        using var centered = new StringFormat { Alignment = StringAlignment.Center };
        var nodeBounds = new List<(LevelMapNode Node, RectangleF Area)>();
        foreach (LevelMapNode node in DisplayedNodes().OrderBy(n => n == Current || n == Selected))
        {
            PointF p = Screen(node);
            if (p.X < -110 || p.X > Width + 110 || p.Y < -35 || p.Y > Height + 35) continue;
            bool isLive = node == Current;
            bool isSelected = node == Selected;
            bool isComplete = node.IsLevel && CompletedLevelIds.Contains(node.Id);
            float iconSize = Math.Clamp(32f * scale, 14f, 32f);
            RectangleF iconBounds = new(p.X - iconSize / 2, p.Y - iconSize / 2, iconSize, iconSize);
            float r = isLive ? 11 : isSelected ? 6 : 3.8f;
            if (node.IsLevel)
            {
                string state = isLive ? "current" : ExploredLevelIds.Contains(node.Id) ? "visited" : "not-visited";
                // Finished temples trade their normal visit marker for the
                // temple's matching artifact emblem. The live player marker is
                // still drawn below, so current+finished remains identifiable.
                string iconKey = isComplete ? TempleArtifactKey(node.Name) ?? state : state;
                if (nodeIcons.TryGetValue(iconKey, out Bitmap? icon))
                {
                    InterpolationMode oldInterpolation = g.InterpolationMode;
                    PixelOffsetMode oldPixelOffset = g.PixelOffsetMode;
                    g.InterpolationMode = iconKey.StartsWith("artifact:", StringComparison.OrdinalIgnoreCase)
                        ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    g.DrawImage(icon, iconBounds);
                    g.InterpolationMode = oldInterpolation;
                    g.PixelOffsetMode = oldPixelOffset;
                }
                else
                {
                    using var fallbackPen = new Pen(isLive ? HarryColor : ExploredLevelIds.Contains(node.Id)
                        ? Color.FromArgb(24, 24, 24) : Color.FromArgb(166, 173, 174), 2f);
                    if (isLive) g.FillEllipse(live, iconBounds);
                    else if (ExploredLevelIds.Contains(node.Id)) g.FillEllipse(Brushes.Black, iconBounds);
                    g.DrawEllipse(fallbackPen, iconBounds);
                }
                if (isSelected)
                    g.DrawEllipse(selectedRing, RectangleF.Inflate(iconBounds, 2.2f, 2.2f));
                if (isComplete)
                    g.DrawEllipse(completeRing, RectangleF.Inflate(iconBounds, 4.5f, 4.5f));
                if (node.CrashObserved)
                    g.DrawEllipse(crashRing, RectangleF.Inflate(iconBounds, isComplete ? 7.5f : 4.5f, isComplete ? 7.5f : 4.5f));
            }
            else
            {
                g.FillEllipse(node.CrashObserved ? crash : isSelected ? selected : point,
                    p.X - r, p.Y - r, r * 2, r * 2);
                if (isSelected) g.DrawEllipse(selectedRing, p.X - r - 2, p.Y - r - 2, (r + 2) * 2, (r + 2) * 2);
            }
            if (isLive)
            {
                if (marker is { } image)
                {
                    float headWidth = Math.Clamp(iconSize * .58f, 9f, 18f);
                    float headHeight = headWidth * image.Height / image.Width;
                    float headX = iconBounds.Right - headWidth * .65f;
                    float headY = iconBounds.Top - headHeight * .5f;
                    g.DrawImage(image, headX, headY, headWidth, headHeight);
                }
                else
                    g.DrawString("H", Font, Brushes.Black, new PointF(p.X, p.Y - Font.Height / 2f), centered);
            }
            RectangleF labelBounds = node.IsLevel ? RectangleF.Inflate(iconBounds, 5, 5) :
                new RectangleF(p.X - r - 5, p.Y - r - 5, (r + 5) * 2, (r + 5) * 2);
            if (isLive && marker is { } head)
            {
                float headWidth = Math.Clamp(iconSize * .58f, 9f, 18f);
                float headHeight = headWidth * head.Height / head.Width;
                labelBounds = RectangleF.Union(labelBounds,
                    new RectangleF(iconBounds.Right - headWidth * .65f, iconBounds.Top - headHeight * .5f, headWidth, headHeight));
            }
            nodeBounds.Add((node, labelBounds));
        }

        RectangleF viewport = ClientRectangle;
        var placedLabels = new List<RectangleF>();
        foreach (var (node, area) in nodeBounds.OrderBy(item => LabelPriority(item.Node)))
        {
            if (!viewport.IntersectsWith(area)) continue;
            SizeF size = g.MeasureString(node.Name, labelFont);
            float x = area.Left + (area.Width - size.Width) / 2;
            float y = area.Top + (area.Height - size.Height) / 2;
            RectangleF[] candidates =
            [
                new(x, area.Bottom + 2, size.Width, size.Height),
                new(x, area.Top - size.Height - 2, size.Width, size.Height),
                new(area.Right + 2, y, size.Width, size.Height),
                new(area.Left - size.Width - 2, y, size.Width, size.Height)
            ];
            foreach (RectangleF candidate in candidates)
            {
                if (!viewport.Contains(candidate) || placedLabels.Any(candidate.IntersectsWith) ||
                    nodeBounds.Any(item => candidate.IntersectsWith(item.Area))) continue;
                g.FillRectangle(labelBackground, candidate);
                g.DrawString(node.Name, labelFont, node.CrashObserved ? crash : label, candidate, centered);
                placedLabels.Add(RectangleF.Inflate(candidate, 2, 1));
                break;
            }
        }
    }

    int LabelPriority(LevelMapNode node) =>
        node == Current ? 0 : node == Selected ? 1 : node.CrashObserved ? 2 : node.IsLevel ? 3 : 4;

    float ConnectionRadius(LevelMapNode node, float scale)
    {
        if (!node.IsLevel) return node == Selected ? 8f : 4f;
        float iconSize = Math.Clamp(32f * scale, 14f, 32f);
        float radius = MathF.Max(5f, iconSize * .38f);
        if (CompletedLevelIds.Contains(node.Id)) radius += 4.5f;
        if (node == Selected) radius += 2.2f;
        if (node.CrashObserved) radius += 4.5f;
        return radius;
    }

    static string? TempleArtifactKey(string name)
    {
        if (name.Contains("Chameleon Temple", StringComparison.OrdinalIgnoreCase)) return "artifact:chameleon";
        if (name.Contains("Monkey Temple", StringComparison.OrdinalIgnoreCase)) return "artifact:monkey";
        if (name.Contains("Penguin Temple", StringComparison.OrdinalIgnoreCase)) return "artifact:penguin";
        if (name.Contains("Scorpion Temple", StringComparison.OrdinalIgnoreCase)) return "artifact:scorpion";
        return null;
    }

    string DescribeNode(LevelMapNode node)
    {
        var details = new List<string> { node.Name };
        if (TempleArtifactKey(node.Name) is not null)
            details.Add(CompletedLevelIds.Contains(node.Id)
                ? "Marked 100% complete in Gizmo · artifact emblem"
                : "Standard map marker · mark 100% complete in Gizmo to show artifact emblem");
        if (node == Current) details.Add("Current level · player marker shown");
        if (NodeDetails?.Invoke(node) is { Length: > 0 } objectiveDetails)
            details.Add(objectiveDetails);
        return string.Join(Environment.NewLine, details);
    }

    LevelMapNode? FindNode(Point location)
    {
        var (scale, offset) = View();
        Vector2 cursor = new(location.X, location.Y);
        var nearest = DisplayedNodes().Select(node => new KeyValuePair<LevelMapNode, Vector2>(node, positions[node]))
            .MinBy(n => Vector2.DistanceSquared(n.Value * scale + offset, cursor));
        return Vector2.DistanceSquared(nearest.Value * scale + offset, cursor) < 16 * 16 ? nearest.Key : null;
    }

    IEnumerable<LevelMapNode> DisplayedNodes() => worldRouteNodes
        .Concat(new[] { Current, Selected }.OfType<LevelMapNode>())
        .DistinctBy(node => node.Id, StringComparer.OrdinalIgnoreCase);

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
        else
        {
            string name = FindNode(e.Location) is { } node ? DescribeNode(node) : "";
            if (nodeToolTip.GetToolTip(this) != name) nodeToolTip.SetToolTip(this, name);
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (Capture && e.Button == MouseButtons.Left)
        {
            Capture = false;
            if (!dragged && FindNode(e.Location) is { } node) NodeClicked?.Invoke(node);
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
                'a' => new(320, 260),
                'b' => new(970, 260),
                'c' => new(320, 740),
                's' => new(970, 740),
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
            nodeToolTip.Dispose();
            marker?.Dispose();
            jnEasterEgg?.Dispose();
            foreach (Bitmap image in nodeIcons.Values) image.Dispose();
            nodeIcons.Clear();
        }
        base.Dispose(disposing);
    }
}
