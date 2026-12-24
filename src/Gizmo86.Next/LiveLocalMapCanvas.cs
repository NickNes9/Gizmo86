using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Numerics;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;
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
            ["smashstrike"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.SmashStrike")),
            ["rising strike"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.RisingStrike")),
            ["risingstrike"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.RisingStrike")),
            ["dash"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.SuperRun")),
            ["super run"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.SuperRun")),
            ["superrun"] = new(() => LoadRequirementIcon("Gizmo.Map.Inventory.SuperRun"))
        };
    static readonly IReadOnlyDictionary<PcPlacementKind, Lazy<Bitmap?>> ObjectiveIcons =
        new Dictionary<PcPlacementKind, Lazy<Bitmap?>>
        {
            [PcPlacementKind.Idol] = new(() => LoadMapIcon("Gizmo.Map.Objective.Idol")),
            [PcPlacementKind.GoldIdol] = new(() => LoadMapIcon("Gizmo.Map.Objective.Idol")),
            [PcPlacementKind.Artifact] = new(() => LoadMapIcon("Gizmo.Map.Hieroglyph")),
            [PcPlacementKind.Explorer] = new(() => LoadMapIcon("Gizmo.Map.Objective.Explorer")),
            [PcPlacementKind.Shaman] = new(() => LoadMapIcon("Gizmo.Map.Objective.Shaman"))
        };
    static readonly Color TextColor = V3UiTheme.Text;
    static readonly Color MutedColor = V3UiTheme.Muted;
    static readonly Color AccentColor = Color.FromArgb(241, 190, 83);
    static readonly Color EntryColor = Color.FromArgb(105, 202, 222);
    readonly System.Windows.Forms.Timer renderDebounce = new() { Interval = 180 };
    readonly ToolTip pinToolTip = V3UiTheme.CreateToolTip(250, 100, 12000);
    Bitmap? marker;
    Bitmap? levelMap;
    Bitmap? detailMap;
    Vector2 detailCenter;
    float detailRadius;
    float baseHeightCut = float.NaN;
    ModelSurface? surface;
    ModelSurface? terrainSurface;
    LocalMapSurfaceInfo? surfaceInfo;
    IReadOnlyList<LocalMapPin> pins = [];
    IReadOnlyList<PortalMapMarker> portalMarkers = [];
    internal void SetPortalMarkers(IReadOnlyList<PortalMapMarker> markers)
    {
        if (portalMarkers.SequenceEqual(markers)) return;
        portalMarkers = markers;
        Invalidate();
    }
    IReadOnlyList<Vector2> playerPath = [];
    uint playerPathLevel;
    IReadOnlyList<Vector2> recordedRoutePath = [];
    uint recordedRouteLevel;
    int recordedRouteVisit;
    Vector2? recordedRoutePosition;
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
    bool followPlayer;
    int authoredWaterCount;
    bool renderInProgress;
    Vector2 lastMouse;
    bool dragging;
    bool pointerMoved;
    Point pressPoint;
    LocalMapPin? selectedPin;
    bool fitCollisionBounds;
    bool terrainColors;
    bool? renderedTerrainColors;
    long renderGeneration;
    CancellationTokenSource? renderCancellation;

    public LiveLocalMapCanvas()
    {
        BackColor = V3UiTheme.Input;
        AccessibleName = "Local level map. X and Y are the ground plane; Z cut filters map geometry while every marker stays visible. Drag to pan and use the wheel to zoom.";
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint, true);
        renderDebounce.Tick += (_, _) =>
        {
            renderDebounce.Stop();
            RenderMapAsync();
        };
        SizeChanged += (_, _) => ScheduleMapRender();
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
        terrainSurface = null;
        surfaceInfo = null;
        pins = [];
        accessNotes = [];
        SelectPin(null);
        player = null;
        SetPlayerPath(0, []);
        SetRecordedRoute(0, 0, [], null);
        LoadedMapId = id;
        levelName = name;
        surfaceStatus = status;
        levelMap?.Dispose();
        levelMap = null;
        ClearMapDetail();
        Invalidate();
    }

    public void SetSurface(string id, string name, ModelSurface model, LocalMapSurfaceInfo info, string status,
        IReadOnlyList<LocalMapPin>? levelPins = null, IReadOnlyList<PcWaterSurface>? waterSurfaces = null)
    {
        surface = model;
        authoredWaterCount = waterSurfaces?.Count ?? 0;
        terrainSurface = LocalMapTerrainClassifier.Apply(model, waterSurfaces);
        surfaceInfo = info;
        pins = levelPins ?? [];
        SelectPin(null);
        LoadedMapId = id;
        levelName = name;
        surfaceStatus = status;
        heightCut = info.MaximumZ;
        // Collision bounds are metadata, not a request to crop the level view.
        fitCollisionBounds = false;
        mapZoom = 1;
        pan = Vector2.Zero;
        levelMap?.Dispose();
        levelMap = null;
        ClearMapDetail();
        SurfaceLoaded?.Invoke(info.MinimumZ, info.MaximumZ, info.HasCollisionBounds);
        RenderMapAsync();
    }

    public void SetPlayer(PcRuntimeTelemetrySnapshot? snapshot, string? selectedLevelName)
    {
        if (followPlayer && player is not null && surfaceInfo is { } oldInfo)
            pan = CurrentPan(MapArea(), fitCollisionBounds ? oldInfo.PlayableBounds : oldInfo.FullBounds);
        player = snapshot is { CurrentLevelCrc: not 0 } candidate &&
            float.IsFinite(candidate.HarryX) && float.IsFinite(candidate.HarryY) && float.IsFinite(candidate.HarryZ)
            ? candidate : null;
        if (!string.IsNullOrWhiteSpace(selectedLevelName)) levelName = selectedLevelName;
        if (followPlayer && player is { } live && surfaceInfo is { } info && !renderInProgress &&
            !renderDebounce.Enabled && levelMap is { } image)
        {
            RectangleF area = MapArea();
            LocalMapBounds view = fitCollisionBounds ? info.PlayableBounds : info.FullBounds;
            float pixelsPerUnit = MathF.Min(area.Width, area.Height) * mapZoom / (2 * view.Radius);
            float radius = MathF.Max(area.Width, area.Height) / (2 * Math.Max(.001f, pixelsPerUnit));
            Vector2 position = new(live.HarryX, live.HarryY);
            if (2 * info.FullBounds.Radius * pixelsPerUnit > image.Width && radius < info.FullBounds.Radius &&
                (detailMap is null || Vector2.Distance(position, detailCenter) > detailRadius * .4f))
                ScheduleMapRender();
        }
        Invalidate();
    }

    internal void SetFollowPlayer(bool value)
    {
        if (followPlayer == value) return;
        if (!value && surfaceInfo is { } info)
            pan = CurrentPan(MapArea(), fitCollisionBounds ? info.PlayableBounds : info.FullBounds);
        followPlayer = value;
        ScheduleMapRender();
        Invalidate();
    }

    Vector2 CurrentPan(RectangleF area, LocalMapBounds view)
    {
        if (!followPlayer || player is not { } live) return pan;
        float pixelsPerUnit = MathF.Min(area.Width, area.Height) * mapZoom / (2 * view.Radius);
        return LocalMapRouteProjection.CenteredPan(new(live.HarryX, live.HarryY),
            new(view.Center.X, view.Center.Y), pixelsPerUnit);
    }

    public void SetPlayerPath(uint levelCrc, IReadOnlyList<Vector2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        bool changed = playerPathLevel != levelCrc || playerPath.Count != points.Count ||
            (points.Count > 0 && (playerPath[0] != points[0] || playerPath[^1] != points[^1]));
        if (!changed) return;
        playerPathLevel = levelCrc;
        playerPath = points;
        Invalidate();
    }

    public void SetRecordedRoute(uint levelCrc, int visitNumber, IReadOnlyList<Vector2> points, Vector2? position)
    {
        ArgumentNullException.ThrowIfNull(points);
        bool changed = recordedRouteLevel != levelCrc || recordedRouteVisit != visitNumber ||
            recordedRoutePosition != position || (recordedRoutePath.Count != 0 || points.Count != 0) &&
            !ReferenceEquals(recordedRoutePath, points);
        if (!changed) return;
        recordedRouteLevel = levelCrc;
        recordedRouteVisit = visitNumber;
        recordedRoutePath = points;
        recordedRoutePosition = position;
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
        if (!value && selectedPin?.Kind == PcPlacementKind.RequirementHint)
            SelectPin(null);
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
        ClearMapDetail();
        ScheduleMapRender();
        Invalidate();
    }

    public void SetFitCollisionBounds(bool value)
    {
        if (fitCollisionBounds == value) return;
        fitCollisionBounds = value;
        FitMap();
    }

    internal void SetTerrainColors(bool value)
    {
        if (terrainColors == value) return;
        terrainColors = value;
        ClearMapDetail();
        ScheduleMapRender();
        Invalidate();
    }

    public void FitMap()
    {
        mapZoom = 1;
        pan = Vector2.Zero;
        ClearMapDetail();
        ScheduleMapRender();
        Invalidate();
    }

    void ClearMapDetail()
    {
        detailMap?.Dispose();
        detailMap = null;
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
        RectangleF area = MapArea();
        float mapPixels = MathF.Min(area.Width, area.Height) * mapZoom;
        LocalMapBounds view = fitCollisionBounds ? info.PlayableBounds : info.FullBounds;
        int renderSize = Math.Clamp((int)Math.Ceiling(mapPixels * info.FullBounds.Radius / view.Radius),
            1024, ModelSurfaceRasterizer.MaximumEdge);
        bool renderBase = levelMap is null || baseHeightCut != cut || levelMap.Width < renderSize ||
            renderedTerrainColors != terrainColors;
        bool flatTerrain = terrainColors && terrainSurface is not null;
        ModelSurface renderSurface = flatTerrain ? terrainSurface! : model;
        float pixelsPerUnit = mapPixels / (2 * view.Radius);
        float detailPixels = MathF.Max(area.Width, area.Height);
        Vector2 viewPan = CurrentPan(area, view);
        Vector2 center = new(view.Center.X - viewPan.X / pixelsPerUnit, view.Center.Y + viewPan.Y / pixelsPerUnit);
        float radius = detailPixels / (2 * pixelsPerUnit);
        int detailSize = Math.Clamp((int)Math.Ceiling(detailPixels), 64, ModelSurfaceRasterizer.MaximumEdge);
        bool needsDetail = 2 * info.FullBounds.Radius * pixelsPerUnit > renderSize && radius < info.FullBounds.Radius;
        renderInProgress = true;
        try
        {
            CancellationToken token = cancellation.Token;
            if (renderBase)
            {
                byte[] rgba = await Task.Run(() => LocalLevelMapRenderer.Render(renderSurface, info, cut, false,
                    renderSize, token, flatMaterialColors: flatTerrain), token);
                if (IsDisposed || token.IsCancellationRequested || generation != renderGeneration) return;
                Bitmap bitmap = Workspace.BitmapFromRgba(rgba, renderSize, renderSize);
                levelMap?.Dispose();
                levelMap = bitmap;
                baseHeightCut = cut;
                renderedTerrainColors = terrainColors;
                surfaceStatus = terrainColors
                    ? authoredWaterCount > 0
                        ? $"Terrain colors · {authoredWaterCount} authored water surfaces"
                        : LocalMapTerrainClassifier.HasWaterSurface(model)
                        ? "Terrain colors · static geometry"
                        : "Terrain colors · water surface unavailable in static geometry"
                    : "Showing static level geometry";
                Invalidate();
            }
            if (!needsDetail) return;
            byte[] detail = await Task.Run(() => LocalLevelMapRenderer.Render(renderSurface, info, cut, false,
                detailSize, token, center, radius, flatMaterialColors: flatTerrain), token);
            if (IsDisposed || token.IsCancellationRequested || generation != renderGeneration) return;
            Bitmap detailBitmap = Workspace.BitmapFromRgba(detail, detailSize, detailSize);
            ClearMapDetail();
            detailMap = detailBitmap;
            detailCenter = center;
            detailRadius = radius;
            Invalidate();
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or OverflowException)
        {
            if (IsDisposed || cancellation.IsCancellationRequested || generation != renderGeneration) return;
            surfaceStatus = $"Map preview unavailable · {error.Message}";
            Invalidate();
        }
        finally
        {
            if (generation == renderGeneration) renderInProgress = false;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        V3UiTheme.DrawMapDots(this, e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using var titleFont = new Font(Font.FontFamily, 18, FontStyle.Bold, GraphicsUnit.Pixel);
        using var bodyFont = new Font(Font.FontFamily, 13, FontStyle.Regular, GraphicsUnit.Pixel);
        using var titleBrush = new SolidBrush(TextColor);
        using var mutedBrush = new SolidBrush(MutedColor);
        using var gridPen = new Pen(Color.FromArgb(72, V3UiTheme.Border), 1);
        using var axisPen = new Pen(Color.FromArgb(155, V3UiTheme.BorderStrong), 1);
        using var entryPen = new Pen(EntryColor, 2);
        using var entryBrush = new SolidBrush(Color.FromArgb(45, EntryColor));
        using var headerTextFormat = new StringFormat(StringFormatFlags.NoWrap)
        { Trimming = StringTrimming.EllipsisCharacter };

        float pad = 28;
        string heightText = surfaceInfo is { } range
            ? $"Top-down X/Y · Z ≤ {heightCut:0.00} of {range.MinimumZ:0.00} to {range.MaximumZ:0.00}"
            : "Top-down X/Y · height cut available when the model loads";
        g.DrawString(heightText, bodyFont, mutedBrush, pad, 48);
        g.DrawString(surfaceStatus + (followPlayer ? " · following Harry · wheel to zoom" : " · drag to pan · wheel to zoom"), bodyFont, mutedBrush, pad, 78);

        RectangleF mapArea = MapArea();
        using var badgeBrush = new SolidBrush(Color.FromArgb(232, V3UiTheme.Panel));
        using var badgePen = new Pen(V3UiTheme.BorderStrong, 1);
        using var badgeFont = new Font(Font.FontFamily, 19, FontStyle.Bold, GraphicsUnit.Pixel);
        using var footerFont = new Font(Font.FontFamily, 19, FontStyle.Regular, GraphicsUnit.Pixel);
        int idolPins = pins.Count(pin => pin.Kind is PcPlacementKind.Idol or PcPlacementKind.GoldIdol);
        int collected = pins.Count(IsCollectedIdol);
        int explorers = pins.Count(pin => pin.Kind == PcPlacementKind.Explorer);
        int shamans = pins.Count(pin => pin.Kind == PcPlacementKind.Shaman);
        int artifacts = pins.Count(pin => pin.Kind == PcPlacementKind.Artifact);
        string objectiveSummary = surfaceInfo is null
            ? "Counts unavailable"
            : idolPins == 0
                ? $"Idols — · Explorers {explorers} · Shamans {shamans} · Artifacts {artifacts}"
                : $"Idols {collected}/{idolPins} · Explorers {explorers} · Shamans {shamans} · Artifacts {artifacts}";
        SizeF objectiveSize = g.MeasureString(objectiveSummary, badgeFont);
        float objectiveBadgeWidth = Math.Min(Math.Max(1, Width - pad * 2), objectiveSize.Width + 24);
        RectangleF objectiveBadge = new(Math.Max(pad, Width - pad - objectiveBadgeWidth), 14,
            objectiveBadgeWidth, 58);
        g.FillRectangle(badgeBrush, objectiveBadge);
        g.DrawRectangle(badgePen, objectiveBadge.X, objectiveBadge.Y, objectiveBadge.Width, objectiveBadge.Height);
        g.DrawString(objectiveSummary, footerFont, titleBrush,
            new RectangleF(objectiveBadge.X + 12, objectiveBadge.Y + 8,
                Math.Max(1, objectiveBadge.Width - 24), objectiveBadge.Height - 16), headerTextFormat);
        float levelNameWidth = Math.Max(1, objectiveBadge.Left - pad - 8);
        g.DrawString(levelName, titleFont, titleBrush,
            new RectangleF(pad, 24, levelNameWidth, 44), headerTextFormat);
        if (mapArea.Width < 1 || mapArea.Height < 1) return;
        if (surfaceInfo is not { } mapInfo || levelMap is not { } image)
        {
            g.DrawString(surface is null ? "Choose a level to preview its local map." : "Building the top-down map…",
                bodyFont, mutedBrush, mapArea.Left + 10, mapArea.Top + 10);
            return;
        }

        LocalMapBounds view = fitCollisionBounds ? mapInfo.PlayableBounds : mapInfo.FullBounds;
        Vector3 center = view.Center;
        float radius = view.Radius;
        float size = MathF.Min(mapArea.Width, mapArea.Height) * mapZoom;
        Vector2 viewPan = CurrentPan(mapArea, view);
        float centerX = mapArea.Left + mapArea.Width / 2 + viewPan.X;
        float centerY = mapArea.Top + mapArea.Height / 2 + viewPan.Y;
        float pxPerUnit = size / (2 * radius);
        PointF Project(Vector2 point) => LocalMapRouteProjection.Project(point, new(center.X, center.Y),
            new(centerX, centerY), pxPerUnit);

        PointF fullCenter = Project(new(mapInfo.FullBounds.Center.X, mapInfo.FullBounds.Center.Y));
        float fullEdge = mapInfo.FullBounds.Radius * pxPerUnit * 2;
        RectangleF square = new(fullCenter.X - fullEdge / 2, fullCenter.Y - fullEdge / 2, fullEdge, fullEdge);
        GraphicsState clip = g.Save();
        g.SetClip(mapArea);
        g.DrawImage(image, square);
        if (detailMap is { } detail)
        {
            PointF detailAt = Project(detailCenter);
            float detailEdge = detailRadius * pxPerUnit * 2;
            GraphicsState detailClip = g.Save();
            g.SetClip(square, CombineMode.Intersect);
            g.DrawImage(detail, new RectangleF(detailAt.X - detailEdge / 2, detailAt.Y - detailEdge / 2,
                detailEdge, detailEdge));
            g.Restore(detailClip);
        }
        const float gridUnits = 20;
        float gridPixels = gridUnits * pxPerUnit;
        if (float.IsFinite(gridPixels) && gridPixels >= 8)
        {
            float gridX = centerX - (center.X % gridUnits) * pxPerUnit;
            float gridY = centerY + (center.Y % gridUnits) * pxPerUnit;
            float firstX = mapArea.Left + PositiveRemainder(gridX - mapArea.Left, gridPixels);
            float firstY = mapArea.Top + PositiveRemainder(gridY - mapArea.Top, gridPixels);
            for (float x = firstX; x < mapArea.Right; x += gridPixels)
                g.DrawLine(gridPen, x, mapArea.Top, x, mapArea.Bottom);
            for (float y = firstY; y < mapArea.Bottom; y += gridPixels)
                g.DrawLine(gridPen, mapArea.Left, y, mapArea.Right, y);
        }
        g.DrawLine(axisPen, centerX, mapArea.Top, centerX, mapArea.Bottom);
        g.DrawLine(axisPen, mapArea.Left, centerY, mapArea.Right, centerY);

        if (playerPath.Count > 1)
        {
            using var pathPen = new Pen(Color.FromArgb(220, 79, 211, 229), 2.5f)
            {
                LineJoin = LineJoin.Round,
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            PointF? previous = null;
            Vector2? previousWorld = null;
            for (int index = 0; index < playerPath.Count; index++)
            {
                Vector2 point = playerPath[index];
                if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
                {
                    previous = null;
                    previousWorld = null;
                    continue;
                }
                PointF screen = Project(point);
                if (previous is { } priorScreen && previousWorld is { } priorWorld &&
                    Vector2.DistanceSquared(priorWorld, point) <= 25f * 25f)
                    g.DrawLine(pathPen, priorScreen, screen);
                previous = screen;
                previousWorld = point;
            }
            Vector2 playerPathStart = playerPath[0];
            PointF startOnMap = Project(playerPathStart);
            float startX = startOnMap.X, startY = startOnMap.Y;
            if (mapArea.Contains(startX, startY))
            {
                using var startBrush = new SolidBrush(Color.FromArgb(230, 79, 211, 229));
                g.FillEllipse(startBrush, startX - 4, startY - 4, 8, 8);
            }
        }

        if (recordedRoutePath.Count > 1)
        {
            using var routePen = new Pen(Color.FromArgb(215, 196, 136, 255), 3f)
            {
                LineJoin = LineJoin.Round,
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            PointF? previous = null;
            foreach (Vector2 point in recordedRoutePath)
            {
                if (!float.IsFinite(point.X) || !float.IsFinite(point.Y))
                { previous = null; continue; }
                PointF screen = Project(point);
                if (previous is { } priorScreen)
                    g.DrawLine(routePen, priorScreen, screen);
                previous = screen;
            }
            Vector2 recordedRouteStart = recordedRoutePath[0];
            PointF startOnMap = Project(recordedRouteStart);
            float startX = startOnMap.X, startY = startOnMap.Y;
            if (mapArea.Contains(startX, startY))
            {
                using var startBrush = new SolidBrush(Color.FromArgb(235, 196, 136, 255));
                g.FillEllipse(startBrush, startX - 4, startY - 4, 8, 8);
            }
        }

        if (recordedRoutePosition is { } ghostPosition && recordedRoutePath.Count > 0)
        {
            PointF ghostOnMap = Project(ghostPosition);
            float ghostX = ghostOnMap.X, ghostY = ghostOnMap.Y;
            if (mapArea.Contains(ghostX, ghostY))
            {
                using var outer = new Pen(Color.FromArgb(245, 196, 136, 255), 3f);
                using var inner = new SolidBrush(Color.FromArgb(225, 38, 42, 50));
                g.FillEllipse(inner, ghostX - 9, ghostY - 9, 18, 18);
                g.DrawEllipse(outer, ghostX - 9, ghostY - 9, 18, 18);
                g.DrawString($"Route visit {recordedRouteVisit}", bodyFont, titleBrush, ghostX + 11, ghostY - 8);
            }
        }

        foreach (var portal in portalMarkers)
        {
            PointF point = Project(portal.Center);
            float r = portal.Radius * pxPerUnit;
            if (!float.IsFinite(r) || r <= 0) continue;
            using var fill = new SolidBrush(Color.FromArgb(75, 87, 231, 255));
            using var ring = new Pen(Color.FromArgb(255, 87, 231, 255), 2);
            g.FillEllipse(fill, point.X-r, point.Y-r, r*2, r*2);
            g.DrawEllipse(ring, point.X-r, point.Y-r, r*2, r*2);
            g.DrawEllipse(ring, point.X-6, point.Y-6, 12, 12);
            using var label = new SolidBrush(Color.FromArgb(255, 87, 231, 255));
            g.DrawString("Portal to " + portal.Destination, bodyFont, label, point.X+10, point.Y-16);
        }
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
                using var outline = new Pen(V3UiTheme.Accent, 2);
                g.DrawEllipse(outline, visual.Display.X - 15, visual.Display.Y - 15, 30, 30);
            }
            DrawPin(g, pin, visual.Display.X, visual.Display.Y);
            if (showRequirementBadges && pin.Requirement is { HasRequirement: true } &&
                pin.Kind is not (PcPlacementKind.WebTorchRequirement or PcPlacementKind.SlingRequirement or
                    PcPlacementKind.RequirementHint))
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
            PointF playerOnMap = Project(new(live.HarryX, live.HarryY));
            float markerX = playerOnMap.X, markerY = playerOnMap.Y;
            if (mapArea.Contains(markerX, markerY))
            {
                if (marker is { } icon)
                {
                    g.DrawImage(icon, markerX - 31, markerY - 36, 62, 72);
                }
                else
                {
                    using var markerBrush = new SolidBrush(AccentColor);
                    g.FillEllipse(markerBrush, markerX - 7, markerY - 7, 14, 14);
                }
                float? mapHeading = HeadingRadians;
                if (mapHeading is float angle && float.IsFinite(angle))
                    Workspace.DrawHarryMapHeading(g, new PointF(markerX, markerY), 38, angle + MathF.PI);
            }
        }

        g.Restore(clip);
        g.DrawRectangle(axisPen, mapArea.X, mapArea.Y, mapArea.Width, mapArea.Height);
        if (terrainColors) DrawTerrainLegend(g, mapArea);
        DrawAccessNotes(g, mapArea, bodyFont);
        RectangleF footer = new(pad, Height - 76, Math.Max(1, Width - pad * 2), 65);
        g.FillRectangle(badgeBrush, footer);
        g.DrawRectangle(badgePen, footer.X, footer.Y, footer.Width, footer.Height);
        string playerText = player is { } playerForFooter
            ? FormattableString.Invariant($"{(string.IsNullOrWhiteSpace(playerForFooter.ActiveCharacter) ? "Player" : playerForFooter.ActiveCharacter)}  X {playerForFooter.HarryX:0.00}   Y {playerForFooter.HarryY:0.00}   Z {playerForFooter.HarryZ:0.00}")
            : surveyedArrival is { } surveyed
                ? FormattableString.Invariant($"Survey start  X {surveyed.X:0.00}   Y {surveyed.Y:0.00}   Z {surveyed.Z:0.00}")
                : "Select a map marker to see its XYZ coordinates.";
        using var footerTextFormat = new StringFormat(StringFormatFlags.NoWrap)
        { Trimming = StringTrimming.EllipsisCharacter };
        g.DrawString(playerText, badgeFont, titleBrush,
            new RectangleF(footer.X + 12, footer.Y + 8, Math.Max(1, footer.Width - 24), 38), footerTextFormat);
        string legendText = surveyedArrival is not null && player is not null
            ? "◆ Idol   ★ Gold   ● Explorer   ▲ Shaman   ■ Exit   Item/skill"
            : "◆ Idol   ★ Gold   ● Explorer   ▲ Shaman   ■ Exit   Item/skill   ·   Blue = start";
        g.DrawString(legendText, footerFont, mutedBrush,
            new RectangleF(footer.X + 12, footer.Y + 34, Math.Max(1, footer.Width - 24), 42), footerTextFormat);
    }

    static void DrawTerrainLegend(Graphics graphics, RectangleF mapArea)
    {
        using Font themeFont = V3UiTheme.CreateFont(8, clean: true);
        using var font = new Font(themeFont.FontFamily, themeFont.Size, FontStyle.Regular, GraphicsUnit.Pixel);
        const float swatch = 11, gap = 8, padding = 7;
        float contentWidth = padding * 2 + LocalMapTerrainClassifier.Legend.Sum(entry =>
            swatch + 4 + TextRenderer.MeasureText(entry.Label, font).Width + gap);
        float width = Math.Min(mapArea.Width - 8, contentWidth);
        float height = 27;
        RectangleF panel = new(mapArea.Left + 6, mapArea.Top + 6, Math.Max(1, width), height);
        using var background = new SolidBrush(Color.FromArgb(224, V3UiTheme.Panel));
        using var border = new Pen(V3UiTheme.BorderStrong, 1);
        graphics.FillRectangle(background, panel);
        graphics.DrawRectangle(border, panel.X, panel.Y, panel.Width, panel.Height);
        float x = panel.Left + padding;
        float y = panel.Top + (height - swatch) / 2;
        foreach (LocalMapTerrainLegendEntry entry in LocalMapTerrainClassifier.Legend)
        {
            using var color = new SolidBrush(entry.Color);
            graphics.FillRectangle(color, x, y, swatch, swatch);
            graphics.DrawRectangle(Pens.Black, x, y, swatch, swatch);
            x += swatch + 4;
            graphics.DrawString(entry.Label, font, Brushes.White, x, panel.Top + 5);
            x += TextRenderer.MeasureText(entry.Label, font).Width + gap;
            if (x > panel.Right - padding) break;
        }
    }

    static void DrawRequirementBadge(Graphics graphics, RectangleF mapArea,
        LocalMapObjectiveRequirement requirement, float x, float y, Font bodyFont)
    {
        const float iconSlot = 48, separatorSlot = 29, padding = 5, height = 50;
        using var font = new Font(bodyFont.FontFamily, 12, FontStyle.Bold, GraphicsUnit.Pixel);
        var groups = requirement.Options.Select(group => group.Select(token =>
        {
            Bitmap? icon = RequirementIcon(token);
            string? label = icon is null ? ShortRequirementLabel(token) : null;
            float width = icon is null ? Math.Clamp(graphics.MeasureString(label ?? string.Empty, font).Width + 16, 56, 176) : iconSlot;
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
                    graphics.DrawImage(icon, cursorX + 4, bounds.Y + 8, 43, 43);
                }
                else if (item.label is { } label)
                {
                    using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter,
                        FormatFlags = StringFormatFlags.NoWrap, Alignment = StringAlignment.Center,
                        LineAlignment = StringAlignment.Center };
                    graphics.DrawString(label, font, text,
                        new RectangleF(cursorX + 4, bounds.Y + 4, item.width - 8, height - 8), format);
                }
                cursorX += item.width;
                if (itemIndex < group.Length - 1)
                {
                    cursorX += 2;
                    graphics.DrawString("+", font, text, cursorX, bounds.Y + 16);
                    cursorX += 2;
                }
            }
            if (groupIndex < groups.Length - 1)
            {
                using var separator = new Pen(Color.FromArgb(165, AccentColor), 1);
                cursorX += 5;
                graphics.DrawLine(separator, cursorX, bounds.Y + 10, cursorX, bounds.Bottom - 10);
                cursorX += 5;
                using var format = new StringFormat { Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
                graphics.DrawString("OR", font, text,
                    new RectangleF(cursorX, bounds.Y + 4, separatorSlot - 10, height - 8), format);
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

    static Bitmap? LoadMapIcon(string resourceName)
    {
        using Stream? stream = typeof(LiveLocalMapCanvas).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null) return null;
        using var source = new Bitmap(stream);
        return new Bitmap(source);
    }

    static Bitmap? ObjectiveIcon(PcPlacementKind kind) =>
        ObjectiveIcons.TryGetValue(kind, out Lazy<Bitmap?>? icon) ? icon.Value : null;

    static Bitmap? RequirementIcon(string token) =>
        RequirementIcons.TryGetValue(NormalizeRequirementToken(token), out Lazy<Bitmap?>? icon) ? icon.Value : null;

    internal static string NormalizeRequirementToken(string token) => string.Join(" ", token.Trim()
        .Replace('_', ' ')
        .Replace('-', ' ')
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    static string ShortRequirementLabel(string token) => NormalizeRequirementToken(token).ToLowerInvariant() switch
    {
        "tnt" => "TNT",
        "gas mask" => "MASK",
        "pickaxes" or "pickaxe" => "PICK",
        "raft" => "RAFT",
        "shield" => "SHIELD",
        "smash strike" or "smashstrike" => "SMASH",
        "rising strike" or "risingstrike" => "RISING",
        "dash" or "super run" or "superrun" => "DASH",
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
            graphics.DrawImage(icon, x - 29, y - 29, 58, 58);
            return;
        }
        if (pin.Kind == PcPlacementKind.RequirementHint && pin.Requirement is { HasRequirement: true } hint)
        {
            string token = hint.Options[0].FirstOrDefault() ?? "";
            if (RequirementIcon(token) is { } hintIcon)
            {
                graphics.DrawImage(hintIcon, x - 24, y - 24, 48, 48);
                return;
            }

            string label = ShortRequirementLabel(token);
            using var hintBrush = new SolidBrush(Color.FromArgb(232, V3UiTheme.Panel));
            using var hintPen = new Pen(Color.FromArgb(230, AccentColor), 1.5f);
            using var hintFont = V3UiTheme.CreateFont(11, FontStyle.Bold, clean: true, unit: GraphicsUnit.Pixel);
            using var hintFormat = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap };
            SizeF size = graphics.MeasureString(label, hintFont);
            var bounds = new RectangleF(x - size.Width / 2 - 10, y - 20, size.Width + 20, 40);
            graphics.FillRectangle(hintBrush, bounds);
            graphics.DrawRectangle(hintPen, bounds.X, bounds.Y, bounds.Width, bounds.Height);
            using var hintText = new SolidBrush(TextColor);
            graphics.DrawString(label, hintFont, hintText, bounds, hintFormat);
            return;
        }

        if (ObjectiveIcon(pin.Kind) is { } objectiveIcon)
        {
            float width = pin.Kind switch
            {
                PcPlacementKind.Shaman => 31,
                PcPlacementKind.Artifact => 30,
                _ => 24
            };
            float height = pin.Kind switch
            {
                PcPlacementKind.Shaman => 31,
                PcPlacementKind.Artifact => 30,
                _ => 38
            };
            var iconBounds = new RectangleF(x - width / 2, y - height / 2, width, height);
            graphics.DrawImage(objectiveIcon, iconBounds);
            if (pin.Kind == PcPlacementKind.GoldIdol)
            {
                using var goldOutline = new Pen(Color.FromArgb(245, 255, 221, 116), 1.7f);
                graphics.DrawEllipse(goldOutline, RectangleF.Inflate(iconBounds, 1.5f, 1.5f));
            }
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
        if (!followPlayer || player is null)
            pan = cursor - viewportCenter - mapOffsetAtCursor * (next / previous);
        mapZoom = next;
        ScheduleMapRender();
        Invalidate();
        base.OnMouseWheel(e);
    }

    void ScheduleMapRender()
    {
        if (surface is null || IsDisposed || Disposing) return;
        renderCancellation?.Cancel();
        renderDebounce.Stop();
        renderDebounce.Start();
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
            if (pointerMoved && (!followPlayer || player is null)) pan += position - lastMouse;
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
            else if (!followPlayer || player is null) ScheduleMapRender();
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
        LocalMapBounds view = fitCollisionBounds ? mapInfo.PlayableBounds : mapInfo.FullBounds;
        LocalMapPin? nearest = null;
        float nearestDistance = 0;
        foreach (PinVisual visual in BuildPinVisuals(area, view))
        {
            LocalMapPin pin = visual.Pin;
            if (selectableOnly &&
                pin.Kind is not (PcPlacementKind.Explorer or PcPlacementKind.Shaman or PcPlacementKind.Idol or
                    PcPlacementKind.GoldIdol or PcPlacementKind.Artifact or PcPlacementKind.WebTorchRequirement or PcPlacementKind.SlingRequirement or
                    PcPlacementKind.RequirementHint))
                continue;
            if (!area.Contains(visual.Display)) continue;
            float dx = visual.Display.X - point.X, dy = visual.Display.Y - point.Y;
            float distance = dx * dx + dy * dy;
            float hitRadius = pin.Kind switch
            {
                PcPlacementKind.WebTorchRequirement or PcPlacementKind.SlingRequirement => 24,
                PcPlacementKind.RequirementHint => 20,
                PcPlacementKind.Idol or PcPlacementKind.GoldIdol or PcPlacementKind.Artifact or PcPlacementKind.Explorer => 18,
                _ => 15
            };
            if (distance >= hitRadius * hitRadius || (nearest is not null && distance >= nearestDistance)) continue;
            nearestDistance = distance;
            nearest = pin;
        }
        return nearest;
    }

    PinVisual[] BuildPinVisuals(RectangleF area, LocalMapBounds view)
    {
        float pixelsPerUnit = MathF.Min(area.Width, area.Height) * mapZoom / (2 * view.Radius);
        Vector2 viewPan = CurrentPan(area, view);
        float centerX = area.Left + area.Width / 2 + viewPan.X;
        float centerY = area.Top + area.Height / 2 + viewPan.Y;
        var visuals = pins.Where(pin => !IsCollectedIdol(pin) &&
            (showRequirementBadges || pin.Kind != PcPlacementKind.RequirementHint)).Select(pin =>
        {
            PointF anchor = LocalMapRouteProjection.Project(new(pin.Position.X, pin.Position.Y),
                new(view.Center.X, view.Center.Y), new(centerX, centerY), pixelsPerUnit);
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
            PcPlacementKind.WebTorchRequirement or PcPlacementKind.SlingRequirement or PcPlacementKind.RequirementHint;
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
        float pad = 28, top = 100;
        return RectangleF.FromLTRB(pad, top, Math.Max(pad + 1, Width - pad), Math.Max(top + 1, Height - 82));
    }

    static float PositiveRemainder(float value, float divisor)
    {
        float remainder = value % divisor;
        return remainder < 0 ? remainder + divisor : remainder;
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
            ClearMapDetail();
        }
        base.Dispose(disposing);
    }
}

sealed record LocalMapObjectiveRequirement(string JoinStatus, string ParseStatus,
    IReadOnlyList<string[]> Options, IReadOnlyList<string> Raw)
{
    public bool HasReliableJoin => JoinStatus is "exact-id-match" or "singleton-kind-and-area-match" or
        "pc-web-sensor" or "class-derived" or "pc-authored-marker";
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
        : JoinStatus == "pc-authored-marker"
        ? "PC level data: this game-authored hint/map marker identifies a location associated with the named item or skill. It does not prove a hard progression gate."
        : !HasReliableJoin
        ? "Requirements unknown: no reliable community-objective match to this PC placement."
        : HasRequirement
            ? "Community requirement (not verified in PC gameplay): " + RequirementText
            : ParseStatus == "parsed"
                ? "No requirement condition is listed for this objective in the community source."
                : "Requirement status is unresolved in the community source.";

    static string ShortToken(string value) => LiveLocalMapCanvas.NormalizeRequirementToken(value).ToLowerInvariant() switch
    {
        "tnt" => "TNT",
        "gas mask" => "MASK",
        "sling" => "SLING",
        "pickaxes" or "pickaxe" => "PICK",
        "raft" => "RAFT",
        "torch" => "TORCH",
        "shield" => "SHIELD",
        "smash strike" or "smashstrike" => "SMASH",
        "rising strike" or "risingstrike" => "RISING",
        "dash" or "super run" or "superrun" => "DASH",
        "roll" or "rolling" => "ROLL",
        "double jump" => "2X JUMP",
        "dive" => "DIVE",
        "swim" => "SWIM",
        "sneak" => "SNEAK",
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

internal sealed record PortalMapMarker(Vector2 Center, float Radius, string Destination);
