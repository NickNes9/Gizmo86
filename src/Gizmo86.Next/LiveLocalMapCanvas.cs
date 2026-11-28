using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Numerics;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Models;
using Gizmo86.Desktop.ViewModels;

sealed class LiveLocalMapCanvas : Control
{
    readonly record struct PinVisual(LocalMapPin Pin, PointF Anchor, PointF Display);

    static readonly IReadOnlyDictionary<string, Lazy<Bitmap?>> RequirementIcons =
        new Dictionary<string, Lazy<Bitmap?>>(StringComparer.OrdinalIgnoreCase)
        {
            ["torch"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.Torch")),
            ["sling"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.Sling")),
            ["canteen"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.Canteen")),
            ["shield"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.Shield")),
            ["tnt"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.Tnt")),
            ["gas mask"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.GasMask")),
            ["pickaxe"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.Pickaxe")),
            ["pickaxes"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.Pickaxe")),
            ["raft"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.Raft")),
            ["smash strike"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.SmashStrike")),
            ["rising strike"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.RisingStrike")),
            ["dash"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.SuperRun"))
        };
    static readonly Color TextColor = Color.FromArgb(221, 229, 223);
    static readonly Color MutedColor = Color.FromArgb(139, 151, 143);
    static readonly Color AccentColor = Color.FromArgb(241, 190, 83);
    static readonly Color EntryColor = Color.FromArgb(105, 202, 222);
    readonly System.Windows.Forms.Timer renderDebounce = new() { Interval = 180 };
    readonly ToolTip pinToolTip = new() { InitialDelay = 250, ReshowDelay = 100, AutoPopDelay = 12000 };
    Bitmap? marker;
    Bitmap? levelMap;
    ModelSurface? surface;
    LocalMapSurfaceInfo? surfaceInfo;
    IReadOnlyList<LocalMapPin> pins = [];
    HashSet<uint> collectedIdols = [];
    IReadOnlyList<LocalMapAccessNote> accessNotes = [];
    bool showRequirementBadges = true;
    PcRuntimeTelemetrySnapshot? player;
    Vector3? surveyedArrival;
    string levelName = "Choose a level to preview";
    string surfaceStatus = "The level preview is loaded from the installed game data.";
    float heightCut;
    float mapZoom = 1;
    Vector2 pan;
    Vector2 lastMouse;
    bool dragging;
    bool pointerMoved;
    Point pressPoint;
    LocalMapPin? selectedPin;
    bool cropToPlayableArea = true;
    long renderGeneration;
    CancellationTokenSource? renderCancellation;

    public LiveLocalMapCanvas()
    {
        BackColor = Color.FromArgb(19, 23, 22);
        AccessibleName = "Local level map. X and Y are the ground plane; Z cut filters map geometry while every marker stays visible. Drag to pan and use the wheel to zoom.";
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint, true);
        renderDebounce.Tick += (_, _) =>
        {
            renderDebounce.Stop();
            RenderMapAsync();
        };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float? HeadingRadians => player?.HeadingRadians;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string LoadedMapId { get; private set; } = "";

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool HasSurface => surface is not null && surfaceInfo is not null;

    internal event Action<float, float, bool>? SurfaceLoaded;
    internal event Action<LocalMapPin?>? PinSelectionChanged;

    internal void SetCollectedIdols(IReadOnlyCollection<uint> ids)
    {
        collectedIdols = new HashSet<uint>(ids);
        if (selectedPin is { } pin && IsCollectedIdol(pin)) SelectPin(null);
        Invalidate();
    }

    bool IsCollectedIdol(LocalMapPin pin) =>
        pin.Kind is PcPlacementKind.Idol or PcPlacementKind.GoldIdol && collectedIdols.Contains(pin.EntityId);

    public void SetLoading(string id, string name, string status)
    {
        renderDebounce.Stop();
        renderCancellation?.Cancel();
        surface = null;
        surfaceInfo = null;
        pins = [];
        accessNotes = [];
        SelectPin(null);
        player = null;
        LoadedMapId = id;
        levelName = name;
        surfaceStatus = status;
        levelMap?.Dispose();
        levelMap = null;
        Invalidate();
    }

    public void SetSurface(string id, string name, ModelSurface model, LocalMapSurfaceInfo info, string status,
        IReadOnlyList<LocalMapPin>? levelPins = null)
    {
        surface = model;
        surfaceInfo = info;
        pins = levelPins ?? [];
        SelectPin(null);
        LoadedMapId = id;
        levelName = name;
        surfaceStatus = status;
        heightCut = info.MaximumZ;
        cropToPlayableArea = info.HasCollisionBounds;
        mapZoom = 1;
        pan = Vector2.Zero;
        levelMap?.Dispose();
        levelMap = null;
        SurfaceLoaded?.Invoke(info.MinimumZ, info.MaximumZ, info.HasCollisionBounds);
        RenderMapAsync();
    }

    public void SetPlayer(PcRuntimeTelemetrySnapshot? snapshot, string? selectedLevelName)
    {
        player = snapshot is { CurrentLevelCrc: not 0 } candidate &&
            float.IsFinite(candidate.HarryX) && float.IsFinite(candidate.HarryY) && float.IsFinite(candidate.HarryZ)
            ? candidate : null;
        if (!string.IsNullOrWhiteSpace(selectedLevelName)) levelName = selectedLevelName;
        Invalidate();
    }

    public void SetSurveyedArrival(Vector3? position)
    {
        surveyedArrival = position is { } point && float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z)
            ? point : null;
        Invalidate();
    }

    public void SetAccessNotes(IReadOnlyList<LocalMapAccessNote> notes)
    {
        accessNotes = notes;
        Invalidate();
    }

    public void SetShowRequirementBadges(bool value)
    {
        if (showRequirementBadges == value) return;
        showRequirementBadges = value;
        Invalidate();
    }

    public void SetMarker(Bitmap? image)
    {
        marker?.Dispose();
        marker = image is null ? null : new Bitmap(image);
        Invalidate();
    }

    public void SetHeightCut(float value)
    {
        if (surfaceInfo is not { } info || !float.IsFinite(value)) return;
        float next = Math.Clamp(value, info.MinimumZ, info.MaximumZ);
        if (MathF.Abs(next - heightCut) < .001f) return;
        heightCut = next;
        renderDebounce.Stop();
        renderDebounce.Start();
        Invalidate();
    }

    public void SetCropToPlayableArea(bool value)
    {
        if (cropToPlayableArea == value) return;
        cropToPlayableArea = value;
        mapZoom = 1;
        pan = Vector2.Zero;
        RenderMapAsync();
    }

    public void FitMap()
    {
        mapZoom = 1;
        pan = Vector2.Zero;
        Invalidate();
    }

    async void RenderMapAsync()
    {
        if (surface is not { } model || surfaceInfo is not { } info || IsDisposed) return;
        renderDebounce.Stop();
        renderCancellation?.Cancel();
        renderCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        renderCancellation = cancellation;
        long generation = ++renderGeneration;
        float cut = heightCut;
        bool crop = cropToPlayableArea;
        try
        {
            byte[] rgba = await Task.Run(() => LocalLevelMapRenderer.Render(model, info, cut, crop, 1024,
                cancellation.Token), cancellation.Token);
            Bitmap bitmap = Workspace.BitmapFromRgba(rgba, 1024, 1024);
            if (IsDisposed || cancellation.IsCancellationRequested || generation != renderGeneration)
            {
                bitmap.Dispose();
                return;
            }
            levelMap?.Dispose();
            levelMap = bitmap;
            surfaceStatus = crop && info.HasCollisionBounds
                ? "Auto-cropped to collision bounds · static model only"
                : "Showing full static model bounds";
            Invalidate();
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or OverflowException)
        {
            if (IsDisposed || cancellation.IsCancellationRequested || generation != renderGeneration) return;
            surfaceStatus = $"Map preview unavailable · {error.Message}";
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using var titleFont = new Font(Font.FontFamily, 15, FontStyle.Bold, GraphicsUnit.Pixel);
        using var bodyFont = new Font(Font.FontFamily, 11, FontStyle.Regular, GraphicsUnit.Pixel);
        using var titleBrush = new SolidBrush(TextColor);
        using var mutedBrush = new SolidBrush(MutedColor);
        using var gridPen = new Pen(Color.FromArgb(46, 137, 156, 141), 1);
        using var axisPen = new Pen(Color.FromArgb(95, 181, 192, 170), 1);
        using var entryPen = new Pen(EntryColor, 2);
        using var entryBrush = new SolidBrush(Color.FromArgb(45, EntryColor));

        float pad = 18;
        float top = 54;
        g.DrawString(levelName, titleFont, titleBrush, pad, 12);
        string heightText = surfaceInfo is { } range
            ? $"Top-down X/Y · Z ≤ {heightCut:0.00} of {range.MinimumZ:0.00} to {range.MaximumZ:0.00}"
            : "Top-down X/Y · height cut available when the model loads";
        g.DrawString(heightText, bodyFont, mutedBrush, pad, 34);
        g.DrawString(surfaceStatus + " · drag to pan · wheel to zoom", bodyFont, mutedBrush, pad, 51);

        RectangleF mapArea = RectangleF.FromLTRB(pad, top + 42, Math.Max(pad + 1, Width - pad), Math.Max(top + 43, Height - pad));
        if (mapArea.Width < 1 || mapArea.Height < 1) return;
        if (surfaceInfo is not { } mapInfo || levelMap is not { } image)
        {
            g.DrawString(surface is null ? "Choose a level to preview its local map." : "Building the top-down map…",
                bodyFont, mutedBrush, mapArea.Left + 10, mapArea.Top + 10);
            return;
        }

        LocalMapBounds view = cropToPlayableArea ? mapInfo.PlayableBounds : mapInfo.FullBounds;
        Vector3 center = view.Center;
        float radius = view.Radius;
        float size = MathF.Min(mapArea.Width, mapArea.Height) * mapZoom;
        float centerX = mapArea.Left + mapArea.Width / 2 + pan.X;
        float centerY = mapArea.Top + mapArea.Height / 2 + pan.Y;
        RectangleF square = new(centerX - size / 2, centerY - size / 2, size, size);
        float pxPerUnit = size / (2 * radius);

        GraphicsState clip = g.Save();
        g.SetClip(mapArea);
        g.DrawImage(image, square);
        float gridUnits = 20;
        float gridPixels = gridUnits * pxPerUnit;
        float gridX = centerX - (center.X % gridUnits) * pxPerUnit;
        float gridY = centerY + (center.Y % gridUnits) * pxPerUnit;
        for (float x = gridX; x < mapArea.Right; x += gridPixels) g.DrawLine(gridPen, x, mapArea.Top, x, mapArea.Bottom);
        for (float x = gridX - gridPixels; x > mapArea.Left; x -= gridPixels) g.DrawLine(gridPen, x, mapArea.Top, x, mapArea.Bottom);
        for (float y = gridY; y < mapArea.Bottom; y += gridPixels) g.DrawLine(gridPen, mapArea.Left, y, mapArea.Right, y);
        for (float y = gridY - gridPixels; y > mapArea.Top; y -= gridPixels) g.DrawLine(gridPen, mapArea.Left, y, mapArea.Right, y);
        g.DrawLine(axisPen, centerX, mapArea.Top, centerX, mapArea.Bottom);
        g.DrawLine(axisPen, mapArea.Left, centerY, mapArea.Right, centerY);

        foreach (PinVisual visual in BuildPinVisuals(mapArea, view))
        {
            LocalMapPin pin = visual.Pin;
            if (!mapArea.Contains(visual.Display)) continue;
            if (visual.Anchor != visual.Display)
            {
                using var leader = new Pen(Color.FromArgb(190, 238, 210, 132), 1.5f);
                using var anchorBrush = new SolidBrush(Color.FromArgb(235, 238, 210, 132));
                g.DrawLine(leader, visual.Anchor, visual.Display);
                g.FillEllipse(anchorBrush, visual.Anchor.X - 2.5f, visual.Anchor.Y - 2.5f, 5, 5);
            }
            if (pin == selectedPin)
            {
                using var outline = new Pen(Color.White, 2);
                g.DrawEllipse(outline, visual.Display.X - 15, visual.Display.Y - 15, 30, 30);
            }
            DrawPin(g, pin, visual.Display.X, visual.Display.Y);
            if (showRequirementBadges && pin.Requirement is { HasRequirement: true } &&
                pin.Kind is not (PcPlacementKind.WebTorchRequirement or PcPlacementKind.SlingRequirement))
                DrawRequirementBadge(g, mapArea, pin.Requirement,
                    visual.Display.X + 8, visual.Display.Y - 17, bodyFont);
        }

        if (surveyedArrival is { } arrival)
        {
            float x = centerX + (arrival.X - center.X) * pxPerUnit;
            float y = centerY - (arrival.Y - center.Y) * pxPerUnit;
            if (mapArea.Contains(x, y))
            {
                g.FillEllipse(entryBrush, x - 9, y - 9, 18, 18);
                g.DrawEllipse(entryPen, x - 7, y - 7, 14, 14);
                g.DrawString("Surveyed start", bodyFont, titleBrush, x + 10, y - 7);
            }
        }

        if (player is { } live)
        {
            float markerX = centerX + (live.HarryX - center.X) * pxPerUnit;
            float markerY = centerY - (live.HarryY - center.Y) * pxPerUnit;
            if (mapArea.Contains(markerX, markerY))
            {
                if (marker is { } icon)
                {
                    g.DrawImage(icon, markerX - 26, markerY - 30, 52, 60);
                }
                else
                {
                    using var markerBrush = new SolidBrush(AccentColor);
                    g.FillEllipse(markerBrush, markerX - 7, markerY - 7, 14, 14);
                }
                float? mapHeading = HeadingRadians;
                if (mapHeading is float angle && float.IsFinite(angle))
                    Workspace.DrawHarryMapHeading(g, new PointF(markerX, markerY), 32, angle + MathF.PI);
            }
            g.DrawString(FormattableString.Invariant($"Harry  X {live.HarryX:0.00}   Y {live.HarryY:0.00}   Z {live.HarryZ:0.00}"),
                bodyFont, titleBrush, pad, Height - 38);
        }

        g.Restore(clip);
        g.DrawRectangle(axisPen, mapArea.X, mapArea.Y, mapArea.Width, mapArea.Height);
        DrawAccessNotes(g, mapArea, bodyFont);
        g.DrawString("◆ Idol   ★ Gold reward reference   ● Explorer   ▲ Shaman   ■ Exit candidate",
            bodyFont, mutedBrush, pad, Height - 45);
        using var legend = new SolidBrush(EntryColor);
        g.FillEllipse(legend, pad, Height - 22, 8, 8);
        g.DrawString("Surveyed start", bodyFont, mutedBrush, pad + 14, Height - 25);
    }

    static void DrawRequirementBadge(Graphics graphics, RectangleF mapArea,
        LocalMapObjectiveRequirement requirement, float x, float y, Font bodyFont)
    {
        const float iconSlot = 40, separatorSlot = 25, padding = 4, height = 44;
        using var font = new Font(bodyFont.FontFamily, 10, FontStyle.Bold, GraphicsUnit.Pixel);
        var groups = requirement.Options.Select(group => group.Select(token =>
        {
            Bitmap? icon = RequirementIcon(token);
            string? label = icon is null ? ShortRequirementLabel(token) : null;
            float width = icon is null ? Math.Clamp(graphics.MeasureString(label, font).Width + 8, 28, 88) : iconSlot;
            return (icon, label, width);
        }).ToArray()).Where(group => group.Length > 0).ToArray();
        if (groups.Length == 0) return;
        float contentWidth = groups.Sum(group => group.Sum(item => item.width)) +
            (groups.Length - 1) * separatorSlot + (groups.Sum(group => group.Length) - 1) * 2;
        float width = contentWidth + padding * 2;
        x = Math.Clamp(x, mapArea.Left + 2, Math.Max(mapArea.Left + 2, mapArea.Right - width - 2));
        y = Math.Clamp(y, mapArea.Top + 2, Math.Max(mapArea.Top + 2, mapArea.Bottom - height - 2));
        var bounds = new RectangleF(x, y, width, height);

        using var text = new SolidBrush(TextColor);

        float cursorX = bounds.X + padding;
        foreach (var (group, groupIndex) in groups.Select((value, index) => (value, index)))
        {
            foreach (var (item, itemIndex) in group.Select((value, index) => (value, index)))
            {
                if (item.icon is { } icon)
                {
                    graphics.DrawImage(icon, cursorX + 2, bounds.Y + 4, 36, 36);
                }
                else if (item.label is { } label)
                {
                    using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter,
                        FormatFlags = StringFormatFlags.NoWrap, Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center };
                    graphics.DrawString(label, font, text,
                        new RectangleF(cursorX + 2, bounds.Y + 2, item.width - 4, height - 4), format);
                }
                cursorX += item.width;
                if (itemIndex < group.Length - 1)
                {
                    cursorX += 2;
                    graphics.DrawString("+", font, text, cursorX, bounds.Y + 15);
                    cursorX += 2;
                }
            }
            if (groupIndex < groups.Length - 1)
            {
                using var separator = new Pen(Color.FromArgb(165, AccentColor), 1);
                cursorX += 5;
                graphics.DrawLine(separator, cursorX, bounds.Y + 5, cursorX, bounds.Bottom - 5);
                cursorX += 5;
                using var format = new StringFormat { Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                graphics.DrawString("OR", font, text,
                    new RectangleF(cursorX, bounds.Y + 2, separatorSlot - 10, height - 4), format);
                cursorX += separatorSlot - 10;
            }
        }
    }

    static Bitmap? LoadRequirementIcon(string resourceName)
    {
        using Stream? stream = typeof(LiveLocalMapCanvas).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null) return null;
        using var source = new Bitmap(stream);
        var upright = new Bitmap(source);
        upright.RotateFlip(RotateFlipType.RotateNoneFlipY);
        return upright;
    }

    static Bitmap? RequirementIcon(string token) =>
        RequirementIcons.TryGetValue(token.Trim(), out Lazy<Bitmap?>? icon) ? icon.Value : null;

    static string ShortRequirementLabel(string token) => token.Trim().ToLowerInvariant() switch
    {
        "tnt" => "TNT",
        "gas mask" => "MASK",
        "pickaxes" or "pickaxe" => "PICK",
        "raft" => "RAFT",
        "shield" => "SHIELD",
        "smash strike" => "SMASH",
        "rising strike" => "RISING",
        "dash" => "DASH",
        "roll" or "rolling" => "ROLL",
        "glitches" => "GLITCH",
        "mystery item" => "?",
        _ => token.ToUpperInvariant()
    };

    void DrawAccessNotes(Graphics graphics, RectangleF mapArea, Font bodyFont)
    {
        if (accessNotes.Count == 0 || mapArea.Width < 120) return;
        // Keep route notes in the header strip. The previous card covered the
        // upper-right map area, hiding pins and their requirement badges.
        string note = "Exit access · community, unverified: " + string.Join("  ·  ",
            accessNotes.Take(3).Select(item => $"{item.Destination} [{item.Requirements}]"));
        if (accessNotes.Count > 3) note += $"  ·  +{accessNotes.Count - 3} more in level details";
        using var mutedBrush = new SolidBrush(MutedColor);
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        graphics.DrawString(note, bodyFont, mutedBrush,
            new RectangleF(mapArea.Left, mapArea.Top - 22, mapArea.Width, 18), format);
    }

    static void DrawPin(Graphics graphics, LocalMapPin pin, float x, float y)
    {
        string? requirementIcon = pin.Kind switch
        {
            PcPlacementKind.WebTorchRequirement => "torch",
            PcPlacementKind.SlingRequirement => "sling",
            _ => null
        };
        if (requirementIcon is not null && RequirementIcon(requirementIcon) is { } icon)
        {
            // These pins are the actual breakable/web targets. Keep their item
            // icon attached to the location even when the optional badge layer
            // is hidden; a generic square is too easy to miss.
            graphics.DrawImage(icon, x - 24, y - 24, 48, 48);
            return;
        }

        Color color = pin.Kind switch
        {
            PcPlacementKind.Idol => Color.FromArgb(255, 207, 79),
            PcPlacementKind.GoldIdol or PcPlacementKind.GoldIdolReward => Color.FromArgb(255, 236, 117),
            PcPlacementKind.Explorer => Color.FromArgb(103, 207, 225),
            PcPlacementKind.Shaman => Color.FromArgb(196, 132, 238),
            PcPlacementKind.WebTorchRequirement => Color.FromArgb(245, 148, 54),
            PcPlacementKind.SlingRequirement => Color.FromArgb(95, 194, 239),
            _ => Color.FromArgb(255, 142, 91)
        };
        using var fill = new SolidBrush(color);
        using var outline = new Pen(Color.FromArgb(230, 18, 22, 21), 1.5f);
        switch (pin.Kind)
        {
            case PcPlacementKind.Idol:
            case PcPlacementKind.GoldIdol:
            case PcPlacementKind.GoldIdolReward:
            {
                PointF[] points = pin.Kind == PcPlacementKind.Idol
                    ? [new(x, y - 7), new(x + 6, y), new(x, y + 7), new(x - 6, y)]
                    : StarPoints(x, y, 7, 3.2f);
                graphics.FillPolygon(fill, points);
                graphics.DrawPolygon(outline, points);
                break;
            }
            case PcPlacementKind.Explorer:
                graphics.FillEllipse(fill, x - 5, y - 7, 10, 10);
                graphics.FillEllipse(fill, x - 3, y - 8, 6, 6);
                graphics.DrawEllipse(outline, x - 5, y - 7, 10, 10);
                break;
            case PcPlacementKind.Shaman:
                PointF[] shaman = [new(x, y - 7), new(x + 7, y + 6), new(x - 7, y + 6)];
                graphics.FillPolygon(fill, shaman);
                graphics.DrawPolygon(outline, shaman);
                break;
            default:
                graphics.FillRectangle(fill, x - 6, y - 6, 12, 12);
                graphics.DrawRectangle(outline, x - 6, y - 6, 12, 12);
                graphics.DrawLine(outline, x - 3, y + 3, x + 3, y - 3);
                graphics.DrawLine(outline, x, y - 3, x + 3, y - 3);
                graphics.DrawLine(outline, x + 3, y - 3, x + 3, y);
                break;
        }
    }

    static PointF[] StarPoints(float x, float y, float outer, float inner)
    {
        var points = new PointF[10];
        for (int index = 0; index < points.Length; index++)
        {
            float angle = -MathF.PI / 2 + index * MathF.PI / 5;
            float radius = index % 2 == 0 ? outer : inner;
            points[index] = new(x + MathF.Cos(angle) * radius, y + MathF.Sin(angle) * radius);
        }
        return points;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        RectangleF area = MapArea();
        float previous = mapZoom;
        float next = Math.Clamp(previous * MathF.Pow(1.16f, e.Delta / 120f), .55f, 10f);
        Vector2 viewportCenter = new(area.Left + area.Width / 2, area.Top + area.Height / 2);
        Vector2 cursor = new(e.X, e.Y);
        Vector2 mapOffsetAtCursor = cursor - viewportCenter - pan;
        pan = cursor - viewportCenter - mapOffsetAtCursor * (next / previous);
        mapZoom = next;
        Invalidate();
        base.OnMouseWheel(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Focus();
            Capture = true;
            dragging = true;
            pointerMoved = false;
            pressPoint = e.Location;
            lastMouse = new Vector2(e.X, e.Y);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging && Capture && (e.Button & MouseButtons.Left) != 0)
        {
            Vector2 position = new(e.X, e.Y);
            Size threshold = SystemInformation.DragSize;
            if (Math.Abs(e.X - pressPoint.X) >= Math.Max(1, threshold.Width / 2) ||
                Math.Abs(e.Y - pressPoint.Y) >= Math.Max(1, threshold.Height / 2))
                pointerMoved = true;
            if (pointerMoved) pan += position - lastMouse;
            lastMouse = position;
            Invalidate();
        }
        else
        {
            string description = FindPinAt(e.Location, selectableOnly: false)?.TooltipText ?? "";
            if (pinToolTip.GetToolTip(this) != description) pinToolTip.SetToolTip(this, description);
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Capture)
        {
            if (!pointerMoved) SelectPin(FindPinAt(e.Location, selectableOnly: true));
            dragging = false;
            Capture = false;
        }
        base.OnMouseUp(e);
    }

    void SelectPin(LocalMapPin? pin)
    {
        if (selectedPin == pin) return;
        selectedPin = pin;
        Invalidate();
        PinSelectionChanged?.Invoke(pin);
    }

    LocalMapPin? FindPinAt(Point point, bool selectableOnly)
    {
        RectangleF area = MapArea();
        if (levelMap is null || surfaceInfo is not { } mapInfo || !area.Contains(point.X, point.Y))
            return null;
        LocalMapBounds view = cropToPlayableArea ? mapInfo.PlayableBounds : mapInfo.FullBounds;
        LocalMapPin? nearest = null;
        float nearestDistance = 15 * 15;
        foreach (PinVisual visual in BuildPinVisuals(area, view))
        {
            LocalMapPin pin = visual.Pin;
            if (selectableOnly &&
                pin.Kind is not (PcPlacementKind.Explorer or PcPlacementKind.Shaman or PcPlacementKind.Idol or
                    PcPlacementKind.GoldIdol or PcPlacementKind.WebTorchRequirement or PcPlacementKind.SlingRequirement))
                continue;
            if (!area.Contains(visual.Display)) continue;
            float dx = visual.Display.X - point.X, dy = visual.Display.Y - point.Y;
            float distance = dx * dx + dy * dy;
            if (distance >= nearestDistance) continue;
            nearestDistance = distance;
            nearest = pin;
        }
        return nearest;
    }

    PinVisual[] BuildPinVisuals(RectangleF area, LocalMapBounds view)
    {
        float pixelsPerUnit = MathF.Min(area.Width, area.Height) * mapZoom / (2 * view.Radius);
        float centerX = area.Left + area.Width / 2 + pan.X;
        float centerY = area.Top + area.Height / 2 + pan.Y;
        var visuals = pins.Where(pin => !IsCollectedIdol(pin)).Select(pin =>
        {
            var anchor = new PointF(
                centerX + (pin.Position.X - view.Center.X) * pixelsPerUnit,
                centerY - (pin.Position.Y - view.Center.Y) * pixelsPerUnit);
            return new PinVisual(pin, anchor, anchor);
        }).ToArray();

        // Cropping the rendered level surface must not make object markers vanish.
        // Some placed items and requirement targets sit just beyond the collision
        // bounds used for the playable-area view, so keep their true anchor for the
        // leader line and clamp only the icon to the nearest visible map edge.
        for (int index = 0; index < visuals.Length; index++)
        {
            PinVisual visual = visuals[index];
            if (area.Contains(visual.Display)) continue;
            float displayX = Math.Clamp(visual.Display.X, area.Left + 24, Math.Max(area.Left + 24, area.Right - 24));
            float displayY = Math.Clamp(visual.Display.Y, area.Top + 24, Math.Max(area.Top + 24, area.Bottom - 24));
            visuals[index] = visual with { Display = new PointF(displayX, displayY) };
        }

        bool IsRequirement(int index) => area.Contains(visuals[index].Display) && visuals[index].Pin.Kind is
            PcPlacementKind.WebTorchRequirement or PcPlacementKind.SlingRequirement;
        var visited = new bool[visuals.Length];
        const float overlapDistance = 42f;
        for (int first = 0; first < visuals.Length; first++)
        {
            if (visited[first] || !IsRequirement(first)) continue;
            var cluster = new List<int> { first };
            visited[first] = true;
            for (int cursor = 0; cursor < cluster.Count; cursor++)
            {
                PointF origin = visuals[cluster[cursor]].Display;
                for (int candidate = 0; candidate < visuals.Length; candidate++)
                {
                    if (visited[candidate] || !IsRequirement(candidate)) continue;
                    PointF position = visuals[candidate].Display;
                    float dx = position.X - origin.X, dy = position.Y - origin.Y;
                    if (dx * dx + dy * dy > overlapDistance * overlapDistance) continue;
                    visited[candidate] = true;
                    cluster.Add(candidate);
                }
            }

            if (cluster.Count < 2) continue;
            float centroidX = cluster.Average(index => visuals[index].Display.X);
            float centroidY = cluster.Average(index => visuals[index].Display.Y);
            float radius = Math.Max(36f, cluster.Count * 10f);
            for (int member = 0; member < cluster.Count; member++)
            {
                int index = cluster[member];
                float angle = -MathF.PI / 2 + member * (MathF.Tau / cluster.Count);
                float displayX = centroidX + MathF.Cos(angle) * radius;
                float displayY = centroidY + MathF.Sin(angle) * radius;
                displayX = Math.Clamp(displayX, area.Left + 24, Math.Max(area.Left + 24, area.Right - 24));
                displayY = Math.Clamp(displayY, area.Top + 24, Math.Max(area.Top + 24, area.Bottom - 24));
                PointF display = new(displayX, displayY);
                visuals[index] = visuals[index] with { Display = display };
            }
        }
        return visuals;
    }

    RectangleF MapArea()
    {
        float pad = 18, top = 54;
        return RectangleF.FromLTRB(pad, top + 42, Math.Max(pad + 1, Width - pad), Math.Max(top + 43, Height - pad));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            renderDebounce.Stop();
            renderDebounce.Dispose();
            pinToolTip.Dispose();
            renderCancellation?.Cancel();
            renderCancellation?.Dispose();
            marker?.Dispose();
            levelMap?.Dispose();
        }
        base.Dispose(disposing);
    }
}

sealed record LocalMapObjectiveRequirement(string JoinStatus, string ParseStatus,
    IReadOnlyList<string[]> Options, IReadOnlyList<string> Raw)
{
    public bool HasReliableJoin => JoinStatus is "exact-id-match" or "singleton-kind-and-area-match" or
        "pc-web-sensor" or "class-derived";
    public bool HasRequirement => HasReliableJoin && Options.Count > 0;
    public string BadgeText => string.Join(" OR ", Options.Select(group => string.Join("+", group.Select(ShortToken))));
    public string RequirementText => HasRequirement
        ? string.Join(" OR ", Options.Select(group => string.Join(" + ", group)))
        : ParseStatus != "parsed" && Raw.Count > 0 ? "Unparsed source note: " + string.Join(", ", Raw)
        : "";
    public string TooltipText => JoinStatus == "pc-web-sensor"
        ? "PC level data: this WebTorchSensor marker identifies a torch-breakable spider web."
        : JoinStatus == "class-derived"
        ? "PC level data: this EIHavokBreakable placement is a Sling target."
        : !HasReliableJoin
        ? "Requirements unknown: no reliable community-objective match to this PC placement."
        : HasRequirement
            ? "Community requirement (not verified in PC gameplay): " + RequirementText
            : ParseStatus == "parsed"
                ? "No requirement condition is listed for this objective in the community source."
                : "Requirement status is unresolved in the community source.";

    static string ShortToken(string value) => value.Trim().ToLowerInvariant() switch
    {
        "tnt" => "TNT",
        "gas mask" => "MASK",
        "sling" => "SLING",
        "pickaxes" or "pickaxe" => "PICK",
        "raft" => "RAFT",
        "torch" => "TORCH",
        "shield" => "SHIELD",
        "smash strike" => "SMASH",
        "rising strike" => "RISING",
        "dash" => "DASH",
        "roll" or "rolling" => "ROLL",
        "glitches" => "GLITCH",
        "speedrun" => "SPEEDRUN",
        "taz" => "TAZ",
        "packaxes" => "PACKAXE",
        "st. claire" => "ST.CLAIRE",
        _ => value.ToUpperInvariant()
    };
}

sealed record LocalMapPin(PcPlacementKind Kind, uint EntityId, Vector3 Position, string Label,
    string? Destination, uint? ScriptCrc, bool CandidateOnly, LocalMapObjectiveRequirement? Requirement = null)
{
    public string TooltipText => string.Join(Environment.NewLine,
        new[]
        {
            Label,
            FormattableString.Invariant($"X {Position.X:0.00}   Y {Position.Y:0.00}   Z {Position.Z:0.00}"),
            Destination is null ? null : $"Leads to: {Destination}",
            ScriptCrc is uint crc ? $"Script CRC: {crc:X8}" : null,
            CandidateOnly ? "Destination is a static script candidate; not runtime verified." : null,
            Kind == PcPlacementKind.GoldIdolReward ? "Reward reference only; exact pickup spawn is not established." : null,
            Requirement?.TooltipText
        }.Where(line => !string.IsNullOrWhiteSpace(line))!);
}
