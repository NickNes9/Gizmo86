using System.Globalization;
using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using System.Reflection;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Gameplay;
using Gizmo86.Core.Textures;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    Action? displayMap;
    LocalMapRouteTrack[]? animatedLocalMapTracks;
    string? animatedLocalMapFileName;
    static readonly object placementCacheGate = new();
    static readonly Dictionary<string, IReadOnlyList<PcLevelPlacement>> placementCache = new(StringComparer.OrdinalIgnoreCase);
    static string? placementCacheArchivePath;
    static string? placementCacheArchiveStamp;

    void SizeMapIconButton(Button button)
    {
        button.MinimumSize = Size.Empty;
        button.MaximumSize = Size.Empty;
        button.Size = WorldMapPresentation.SquareButtonSize(Dips(42));
        button.MinimumSize = button.MaximumSize = button.Size;
    }

    static Image? LoadMapFindHarryIcon()
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Gizmo.Map.FindHarry");
        if (stream is null) return null;
        using var source = Image.FromStream(stream);
        return new Bitmap(source);
    }

    static Image? LoadMapTeleportIcon(int size = 32)
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Gizmo.Map.Teleport");
        if (stream is null) return null;
        using var source = Image.FromStream(stream);
        using var rotated = new Bitmap(source);
        rotated.RotateFlip(RotateFlipType.Rotate90FlipNone);
        return new Bitmap(rotated, size, size);
    }

    Bitmap CreateFitMapIcon(int size)
    {
        var bitmap = new Bitmap(size, size);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float scale = size / 32f;
        using var pen = new Pen(Ink, Math.Max(1.5f, 2f * scale)) { StartCap = System.Drawing.Drawing2D.LineCap.Round };
        using var arrow = new System.Drawing.Drawing2D.AdjustableArrowCap(3f * scale, 3.5f * scale, true);
        pen.CustomEndCap = arrow;
        PointF center = new(size / 2f, size / 2f);
        float edge = size * .12f;
        graphics.DrawLine(pen, center.X - 2 * scale, center.Y - 2 * scale, edge, edge);
        graphics.DrawLine(pen, center.X + 2 * scale, center.Y - 2 * scale, size - edge, edge);
        graphics.DrawLine(pen, center.X - 2 * scale, center.Y + 2 * scale, edge, size - edge);
        graphics.DrawLine(pen, center.X + 2 * scale, center.Y + 2 * scale, size - edge, size - edge);
        return bitmap;
    }

    void OpenMap()
    {
        pageHost.AutoScroll = false;
        var host = pageHost;
        var map = MapData.Read();
        var objectiveCountsByLevel = new Dictionary<string, LevelObjectiveTotals>(StringComparer.OrdinalIgnoreCase);
        var checker = new EntranceChecker();
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        void SizeWorldToolbar() => toolbar.MaximumSize = new Size(Math.Max(Dips(320), host.ClientSize.Width), 0);
        host.SizeChanged += (_, _) => SizeWorldToolbar();
        SizeWorldToolbar();
        var level = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(235),
            DropDownHeight = Dips(300), AccessibleName = "Level" };
        var entrance = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(250),
            DropDownWidth = Dips(425), AccessibleName = "Level entrance" };
        var switchLevel = ButtonFor("", null, Dips(42));
        switchLevel.AutoSize = false;
        SizeMapIconButton(switchLevel);
        switchLevel.Image = LoadMapTeleportIcon(Dips(32));
        switchLevel.ImageAlign = ContentAlignment.MiddleCenter;
        switchLevel.Padding = new Padding(Dips(1));
        switchLevel.AccessibleName = "Load the selected level via its chosen entrance";
        switchLevel.AccessibleDescription = "Uses the selected supported entrance route through Pitfall's normal level-load path. This is not a coordinate teleport.";
        switchLevel.Disposed += (_, _) => switchLevel.Image?.Dispose();
        switchLevel.Enabled = false;
        var graph = new LevelMapCanvas(map) { Dock = DockStyle.Fill, Font = Font, ShowCommunity = true };
        var teleportRoutes = new V3CheckBox { Text = "TELEPORT", AutoSize = true, Checked = true,
            AccessibleName = "Show explicitly tagged teleport links",
            AccessibleDescription = "Shows only routes explicitly identified as teleport links. The current route atlas has no teleport-tagged edges." };
        var normalRoutes = new V3CheckBox { Text = "NORMAL", AutoSize = true, Checked = true,
            AccessibleName = "Show normal map routes",
            AccessibleDescription = "Shows installed map pairs and surveyed transitions. Installed map pairs indicate map adjacency, not proof of traversal." };
        var shortcutRoutes = new V3CheckBox { Text = "SHORTCUT", AutoSize = true, Checked = true,
            AccessibleName = "Show candidate shortcuts",
            AccessibleDescription = "Shows user-supplied and archived community transition candidates. These are not verified as traversable shortcuts." };
        void UpdateWorldRouteFilters()
        {
            graph.ShowTeleportRoutes = teleportRoutes.Checked;
            graph.ShowNormalRoutes = normalRoutes.Checked;
            graph.ShowShortcutRoutes = shortcutRoutes.Checked;
            graph.Invalidate();
        }
        teleportRoutes.CheckedChanged += (_, _) => UpdateWorldRouteFilters();
        normalRoutes.CheckedChanged += (_, _) => UpdateWorldRouteFilters();
        shortcutRoutes.CheckedChanged += (_, _) => UpdateWorldRouteFilters();
        bool initialWorldMapFit = false;
        graph.SizeChanged += (_, _) =>
        {
            if (initialWorldMapFit || graph.ClientSize.Width <= 0 || graph.ClientSize.Height <= 0) return;
            initialWorldMapFit = true;
            graph.Fit();
        };
        var mapProgressSummary = new TableLayoutPanel { Dock = DockStyle.Bottom, AutoSize = false, Height = Dips(132),
            BackColor = BackColor, Padding = new(Dips(2), Dips(8), Dips(2), Dips(4)),
            ColumnCount = 4, RowCount = 3,
            AccessibleName = "Visited-level coverage and completion by world map area" };
        for (int column = 0; column < 4; column++)
            mapProgressSummary.ColumnStyles.Add(new(SizeType.Percent, 25));
        var areaProgressLabels = new Dictionary<string, LinkLabel>(StringComparer.OrdinalIgnoreCase);
        var areaStatLabels = new Dictionary<string, Label>(StringComparer.OrdinalIgnoreCase);
        var areaCompletionMeters = new Dictionary<string, Panel>(StringComparer.OrdinalIgnoreCase);
        string[] areaKeys = ["A", "B", "C", "S"];
        string selectedArea = "A";
        var selectedAreaStats = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Muted };
        var selectedLevelStats = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Ink, AutoEllipsis = true, AccessibleName = "Selected level collectible totals" };
        mapProgressSummary.RowStyles.Add(new(SizeType.Percent, 58));
        mapProgressSummary.RowStyles.Add(new(SizeType.Percent, 21));
        mapProgressSummary.RowStyles.Add(new(SizeType.Percent, 21));
        mapProgressSummary.Controls.Add(selectedAreaStats, 0, 1);
        mapProgressSummary.SetColumnSpan(selectedAreaStats, 4);
        mapProgressSummary.Controls.Add(selectedLevelStats, 0, 2);
        mapProgressSummary.SetColumnSpan(selectedLevelStats, 4);
        for (int areaIndex = 0; areaIndex < areaKeys.Length; areaIndex++)
        {
            string areaKey = areaKeys[areaIndex];
            var areaLabel = new LinkLabel { Dock = DockStyle.Fill, AutoSize = false, ForeColor = Muted,
                BackColor = BackColor, TextAlign = ContentAlignment.MiddleCenter,
                AccessibleName = $"{AreaDisplayName(areaKey)} visit and completion progress",
                Margin = new(0), AutoEllipsis = true };
            areaProgressLabels.Add(areaKey, areaLabel);
            areaLabel.LinkBehavior = LinkBehavior.HoverUnderline;
            areaLabel.LinkClicked += (_, _) => { selectedArea = areaKey; ShowSelectedArea(); };
            areaLabel.Font = V3UiTheme.CreateFont(10f, FontStyle.Bold);
            var areaStats = new Label { Dock = DockStyle.Fill, AutoSize = false, ForeColor = Ink,
                BackColor = BackColor, TextAlign = ContentAlignment.MiddleCenter, AutoEllipsis = false,
                Font = V3UiTheme.CreateFont(9f, clean: true), Margin = new(0) };
            areaStatLabels.Add(areaKey, areaStats);
            var completionMeter = new Panel { Dock = DockStyle.Fill, BackColor = BackColor,
                Margin = new Padding(Dips(10), Dips(2), Dips(10), Dips(3)),
                AccessibleName = $"{AreaDisplayName(areaKey)} completion" };
            completionMeter.Paint += (_, e) =>
            {
                int inset = Math.Max(1, Dips(1));
                var bounds = new Rectangle(inset, inset, Math.Max(0, completionMeter.ClientSize.Width - inset * 2),
                    Math.Max(0, completionMeter.ClientSize.Height - inset * 2));
                if (bounds.Width <= 0 || bounds.Height <= 0) return;
                using var background = new SolidBrush(V3UiTheme.Border);
                e.Graphics.FillRectangle(background, bounds);
                int percent = completionMeter.Tag is int value ? Math.Clamp(value, 0, 100) : 0;
                if (percent > 0)
                {
                    using var fill = new SolidBrush(V3UiTheme.Accent);
                    e.Graphics.FillRectangle(fill,
                        new Rectangle(bounds.X, bounds.Y, bounds.Width * percent / 100, bounds.Height));
                }
            };
            areaCompletionMeters.Add(areaKey, completionMeter);
            var areaCell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
                BackColor = BackColor, Margin = new(Dips(2), 0, Dips(2), 0), Padding = Padding.Empty };
            areaCell.ColumnStyles.Add(new(SizeType.Percent, 100));
            areaCell.RowStyles.Add(new(SizeType.Percent, 38));
            areaCell.RowStyles.Add(new(SizeType.Percent, 46));
            areaCell.RowStyles.Add(new(SizeType.Percent, 16));
            areaCell.Controls.Add(areaLabel, 0, 0);
            areaCell.Controls.Add(areaStats, 0, 1);
            areaCell.Controls.Add(completionMeter, 0, 2);
            mapProgressSummary.Controls.Add(areaCell, areaIndex, 0);
        }
        var localMap = new LiveLocalMapCanvas { Dock = DockStyle.Fill, Font = Font };
        var mapTabs = new Panel { Dock = DockStyle.Fill, BackColor = BackColor,
            AccessibleName = "World and local maps" };
        var mapViewLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1,
            BackColor = BackColor, Margin = new Padding(0) };
        mapViewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var mapViewNavigation = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false,
            BackColor = BackColor, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 0, 0, Dips(4)),
            Padding = new Padding(0), AccessibleName = "Map view" };
        var worldViewButton = ButtonFor("World map", null, Dips(112));
        worldViewButton.AccessibleName = "Show world map";
        var localViewButton = ButtonFor("Local map", null, Dips(112));
        localViewButton.AccessibleName = "Show local map";
        mapViewNavigation.Controls.AddRange([worldViewButton, localViewButton]);
        var mapViewHost = new Panel { Dock = DockStyle.Fill, BackColor = BackColor };
        var worldTab = new Panel { Dock = DockStyle.Fill, BackColor = BackColor };
        var localTab = new Panel { Dock = DockStyle.Fill, BackColor = BackColor, Visible = false };
        mapViewHost.Controls.AddRange([worldTab, localTab]);
        mapViewLayout.Controls.Add(mapViewHost, 0, 0);
        mapTabs.Controls.Add(mapViewLayout);
        void SelectMapView(string view)
        {
            worldTab.Visible = view == "World";
            localTab.Visible = view == "Local";
            (view == "Local" ? localTab : worldTab).BringToFront();
            V3UiTheme.ApplySubviewButtonState(worldViewButton, view == "World");
            V3UiTheme.ApplySubviewButtonState(localViewButton, view == "Local");
        }
        worldViewButton.Click += (_, _) => SelectMapView("World");
        localViewButton.Click += (_, _) => SelectMapView("Local");
        SelectMapView("World");
        var localHost = new Panel { Dock = DockStyle.Fill, BackColor = BackColor };
        var localToolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 3,
            BackColor = BackColor, Padding = new Padding(4, 2, 4, 2),
            AccessibleName = "Local map controls"
        };
        localToolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int toolbarRow = 0; toolbarRow < 3; toolbarRow++)
            localToolbar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        FlowLayoutPanel MakeMapToolbarRow(string name) => new()
        {
            Dock = DockStyle.Top, AutoSize = true, WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight, BackColor = BackColor, Margin = new Padding(0),
            AccessibleName = name
        };
        var viewOptionsRow = MakeMapToolbarRow("Map view options");
        var routeOptionsRow = MakeMapToolbarRow("Map route options");
        var selectedLocationRow = MakeMapToolbarRow("Selected map location actions");
        localToolbar.Controls.Add(viewOptionsRow, 0, 0);
        localToolbar.Controls.Add(routeOptionsRow, 0, 1);
        localToolbar.Controls.Add(selectedLocationRow, 0, 2);
        var localFit = new V3CheckBox { Text = "Collision bounds", AutoSize = true, Checked = true,
            Enabled = false, AccessibleDescription = "Clear to fit the full map." };
        bool followingHarry = false;
        Button followHarry = null!;
        followHarry = ButtonFor("", () => SetFollowHarry(!followingHarry), Dips(42));
        SizeMapIconButton(followHarry);
        followHarry.Padding = new Padding(Dips(5));
        followHarry.Image = LoadMapFindHarryIcon();
        followHarry.ImageAlign = ContentAlignment.MiddleCenter;
        followHarry.AccessibleName = "Follow Harry";
        followHarry.AccessibleDescription = "Keep the local map centered on Harry.";
        followHarry.Disposed += (_, _) => followHarry.Image?.Dispose();
        launchToolTip.SetToolTip(followHarry, "Follow Harry");
        var terrainColors = new V3CheckBox { Text = "Terrain colors", AutoSize = true, Checked = false,
            AccessibleName = "Show local map surface material classes",
            AccessibleDescription = "Colorizes the top-down mesh by decoded texture-name clues. Unrecognized material names remain gray; water uses decoded material and authored water patches." };
        terrainColors.CheckedChanged += (_, _) => localMap.SetTerrainColors(terrainColors.Checked);
        var fitLocalMap = ButtonFor("", localMap.FitMap, Dips(42));
        SizeMapIconButton(fitLocalMap);
        fitLocalMap.Padding = new Padding(Dips(5));
        fitLocalMap.AccessibleName = "Fit local map to view";
        fitLocalMap.AccessibleDescription = "Reset zoom and pan, and fit the selected full-map or collision bounds into view.";
        fitLocalMap.Image = CreateFitMapIcon(Dips(24));
        fitLocalMap.ImageAlign = ContentAlignment.MiddleCenter;
        fitLocalMap.Disposed += (_, _) => fitLocalMap.Image?.Dispose();
        localFit.CheckedChanged += (_, _) =>
        {
            localMap.SetFitCollisionBounds(localFit.Checked && localFit.Enabled);
        };
        var heightCaption = new Label { Text = "Z cut", AutoSize = true, ForeColor = Muted, Margin = new Padding(8, 9, 0, 0) };
        var heightCut = new V3Slider
        {
            Minimum = 0, Maximum = 1000, Value = 1000,
            AutoSize = false, Height = Dips(30), Width = Dips(220), Enabled = false,
            AccessibleName = "Geometry height cut; player and location markers remain visible"
        };
        var heightValue = new Label { Text = "—", AutoSize = true, ForeColor = Ink, Margin = new Padding(3, 9, 4, 0) };
        var showRequirements = new V3CheckBox { Text = "Item/skill badges", AutoSize = true, Checked = true,
            ForeColor = Ink, BackColor = PanelColor, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
            Margin = new Padding(8, 9, 4, 4), AccessibleName = "Show known item and skill requirement badges",
            AccessibleDescription = "Shows mapped item and skill requirements near the locations that use them." };
        var showHarryPath = new V3CheckBox { Text = "Recent player path", AutoSize = true, Checked = false,
            ForeColor = Ink, FlatStyle = FlatStyle.Flat, BackColor = PanelColor, UseVisualStyleBackColor = false,
            Margin = new Padding(8, 9, 4, 4), AccessibleName = "Show the player's recent path on the local map",
            AccessibleDescription = "Shows the current session's recent XY path for this level; height is not shown." };
        var showRecordedRoute = new V3CheckBox { Text = "Show map replay", AutoSize = true, Checked = false,
            ForeColor = Ink, FlatStyle = FlatStyle.Flat, BackColor = PanelColor, UseVisualStyleBackColor = false,
            Margin = new Padding(8, 9, 4, 4), AccessibleName = "Show a saved map replay on the local map",
            AccessibleDescription = "Shows the selected saved visit or recording as a top-down path and route marker. It does not display or animate a character model." };
        var loadAnimatedRoute = ButtonFor("Load replay…", null, Dips(132));
        loadAnimatedRoute.AccessibleDescription = "Load a Gizmo86 recording and show its top-down route on this map. Character animation is not played here.";
        var useProfileTrace = ButtonFor("Use profile path", null, Dips(128));
        useProfileTrace.Visible = false;
        useProfileTrace.AccessibleDescription = "Switch the map route source back to the active profile's saved position trace.";
        var routeVisitPicker = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(130),
            AccessibleName = "Browse map replay visits without changing the live level", Visible = false };
        var routeStatus = new Label { AutoSize = true, ForeColor = Muted, Margin = new(6, 9, 3, 0),
            UseMnemonic = false, Visible = false, AccessibleName = "Recorded route source and status" };
        var selectedPinInfo = new Label { AutoSize = true, ForeColor = Accent, Margin = new(6, 9, 4, 0),
            UseMnemonic = false, AccessibleName = "Selected map location" };
        LocalMapPin? selectedPin = null;
        int pinCheckGeneration = 0;
        var teleportPin = ButtonFor("", null, Dips(42));
        teleportPin.AutoSize = false;
        SizeMapIconButton(teleportPin);
        teleportPin.Image = LoadMapTeleportIcon(Dips(32));
        teleportPin.ImageAlign = ContentAlignment.MiddleCenter;
        teleportPin.Padding = new Padding(Dips(1));
        teleportPin.AccessibleName = "Teleport to selected map pin";
        teleportPin.AccessibleDescription = "Move Harry to this selected, supported location in the current level.";
        teleportPin.Disposed += (_, _) => teleportPin.Image?.Dispose();
        teleportPin.Visible = false;
        teleportPin.Enabled = false;
        var liveTargetInfo = new Label { AutoSize = true, ForeColor = Muted, Margin = new(6, 9, 4, 0),
            UseMnemonic = false, AccessibleName = "Live map target status" };
        void ResizeLocalMapStatusLabels()
        {
            int width = Math.Max(Dips(120), localHost.ClientSize.Width - localToolbar.Padding.Horizontal);
            localToolbar.MaximumSize = new Size(Math.Max(Dips(180), localHost.ClientSize.Width), 0);
            foreach (FlowLayoutPanel row in new[] { viewOptionsRow, routeOptionsRow, selectedLocationRow })
                row.MaximumSize = new Size(Math.Max(Dips(180), localHost.ClientSize.Width - localToolbar.Padding.Horizontal), 0);
            int labelWidth = Math.Max(Dips(120), width * 2 / 3);
            selectedPinInfo.MaximumSize = new Size(labelWidth, 0);
            liveTargetInfo.MaximumSize = new Size(labelWidth, 0);
            routeStatus.MaximumSize = new Size(labelWidth, 0);
        }
        localHost.SizeChanged += (_, _) => ResizeLocalMapStatusLabels();
        ResizeLocalMapStatusLabels();
        localMap.PinSelectionChanged += pin =>
        {
            selectedPin = pin;
            ++pinCheckGeneration;
            liveTargetInfo.Text = "";
            selectedPinInfo.Text = pin is null ? "" : pin.Label +
                (pin?.Requirement is { HasRequirement: true } requirement
                    ? requirement.JoinStatus == "pc-authored-marker"
                        ? $"   ·   PC marker: {requirement.BadgeText}"
                        : $"   ·   Needs {requirement.BadgeText}"
                    : "");
            teleportPin.Visible = pin is { EntityId: not 0, Kind: PcPlacementKind.Explorer or PcPlacementKind.Shaman or
                PcPlacementKind.Idol or PcPlacementKind.GoldIdol };
            displayMap?.Invoke();
        };
        viewOptionsRow.Controls.AddRange([fitLocalMap, followHarry, localFit, terrainColors, heightCaption, heightCut, heightValue, teleportPin]);
        routeOptionsRow.Controls.AddRange([showRequirements, showHarryPath, showRecordedRoute,
            loadAnimatedRoute, useProfileTrace, routeVisitPicker, routeStatus]);
        selectedLocationRow.Controls.AddRange([selectedPinInfo, liveTargetInfo]);
        showHarryPath.CheckedChanged += (_, _) => displayMap?.Invoke();
        localHost.Controls.Add(localMap);
        localHost.Controls.Add(localToolbar);
        localToolbar.BringToFront();
        worldTab.Controls.Add(graph);
        worldTab.Controls.Add(mapProgressSummary);
        var worldRouteFilters = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight, BackColor = BackColor,
            Padding = new Padding(Dips(12), Dips(4), Dips(4), Dips(3)), Margin = Padding.Empty,
            AccessibleName = "World map route filters" };
        worldRouteFilters.Controls.AddRange([teleportRoutes, normalRoutes, shortcutRoutes]);
        worldTab.Controls.Add(worldRouteFilters);
        worldRouteFilters.BringToFront();
        localTab.Controls.Add(localHost);
        var fit = ButtonFor("", graph.Fit, Dips(42));
        SizeMapIconButton(fit);
        fit.Padding = new Padding(Dips(5));
        fit.AccessibleName = "Fit map to view";
        fit.Image = CreateFitMapIcon(Dips(24));
        fit.ImageAlign = ContentAlignment.MiddleCenter;
        fit.Disposed += (_, _) => fit.Image?.Dispose();
        bool followCurrent = true;
        void SetFollowHarry(bool enabled)
        {
            if (followingHarry == enabled) return;
            followingHarry = enabled;
            followHarry.BackColor = enabled ? V3UiTheme.Hover : PanelColor;
            followHarry.AccessibleDescription = enabled ? "Following Harry. Click to stop." : "Keep the local map centered on Harry.";
            localMap.SetFollowPlayer(enabled);
            if (enabled)
            {
                followCurrent = true;
                if (graph.Current is { } node) level.SelectedItem = node;
            }
            displayMap?.Invoke();
        }
        var locate = ButtonFor("", () =>
        {
            if (graph.Current is not { } node) return;
            followCurrent = true;
            level.SelectedItem = node;
            graph.FocusNode(node);
        }, Dips(42));
        SizeMapIconButton(locate);
        locate.Padding = new Padding(Dips(5));
        locate.AccessibleName = "Find Harry on the map";
        locate.Image = LoadMapFindHarryIcon();
        locate.ImageAlign = ContentAlignment.MiddleCenter;
        locate.Disposed += (_, _) => locate.Image?.Dispose();
        toolbar.Controls.AddRange([level, entrance, switchLevel, locate, fit]);
        void UpdateMapViewControls()
        {
            bool worldView = worldTab.Visible;
            locate.Visible = worldView;
            fit.Visible = worldView;
            switchLevel.Visible = worldView;
        }
        worldViewButton.Click += (_, _) => UpdateMapViewControls();
        localViewButton.Click += (_, _) => UpdateMapViewControls();
        var current = new Label { Dock = DockStyle.Top, AutoSize = true, ForeColor = Accent, Padding = new(0, 4, 0, 6) };
        var status = new Label
        {
            Dock = DockStyle.Top, AutoSize = true, ForeColor = Muted, Padding = new(0, 4, 0, 6), Visible = false,
            Text = "", AccessibleName = "Map action status",
            AccessibleDescription = "On the world map, green arrows are observed exits and red arrows mark recorded crashes. Action results and errors appear here."
        };
        status.TextChanged += (_, _) => status.Visible = status.Text.Length > 0;
        host.Controls.Add(mapTabs);
        host.Controls.Add(status);
        host.Controls.Add(toolbar);
        host.Controls.Add(current);
        host.Controls.Add(mapViewNavigation);
        var levels = map.Nodes.Where(n => n.IsLevel)
            .OrderBy(n => map.AreaSetsByLevel.GetValueOrDefault(n.Id)?.Select(WorldMapPresentation.AreaOrder)
                .DefaultIfEmpty(WorldMapPresentation.AreaOrder(n.Id)).Min() ?? WorldMapPresentation.AreaOrder(n.Id))
            .ThenBy(n => n.Id, StringComparer.OrdinalIgnoreCase)
            .ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        level.Items.AddRange(levels);
        entrance.Items.Add("Choose a level first");
        entrance.SelectedIndex = 0;
        entrance.Enabled = false;
        bool switching = false;
        string DescribeLevelCollectibles(LevelMapNode node)
        {
            MapProgressSnapshot progress = ReadMapProgress();
            if (objectiveCountsByLevel.TryGetValue(node.Id, out LevelObjectiveTotals? counts) && counts.Readable)
            {
                int idols = counts.RegularIdols + counts.GoldIdolLocations;
                int collected = progress.CollectedIdols(node.Crc).Count(counts.UniqueIdolPlacementIds.Contains);
                string idolCount = idols == 0 ? "Idols —" : $"Idols {collected}/{idols}";
                return $"{idolCount} · Explorers {counts.Explorers} · Shamans {counts.Shamans} · Temple artifacts {counts.Artifacts}";
            }
            return "Collectible counts unavailable for this level";
        }
        string requestedLocalMapId = "";
        LevelMapNode? selectedLocalNode = null;
        LevelMapNode[] levelsForDisplay = [];
        var liveRouteClock = new Stopwatch();
        var browseRouteClock = new Stopwatch();
        var recordedRouteTimer = new System.Windows.Forms.Timer { Interval = 33 };
        var recordedRouteSession = new LocalMapRouteSession();
        LocalMapRouteTrack? lastLiveTrack = null;
        LocalMapRouteTrack[] displayedTracks = [];
        LocalMapRouteTrack[] browseTracks = [];
        object? lastRouteSource = null;
        uint browseLevel = 0;
        bool updatingRoutePicker = false;
        bool checkingPin = false;
        teleportPin.Click += async (_, _) =>
        {
            if (checkingPin || !teleportPin.Enabled || selectedPin is not { } pin ||
                selectedLocalNode is not { } node || processId is not int pid || install is not { } location)
                return;
            uint crc = node.Crc;
            int capturedVisit = visit;
            int generation = pinCheckGeneration;
            checkingPin = true;
            liveTargetInfo.Text = "Checking target and requesting the teleport…";
            try
            {
                string executable = PitfallExecutablePath;
                string result = await PcMapTeleportService.TeleportToPinAsync(pid, executable, ShimSource,
                    crc, pin.EntityId, pin.Kind, pin.Position);
                if (!localMap.IsDisposed && generation == pinCheckGeneration && processId == pid &&
                    visit == capturedVisit && mapWorldCrc == crc && !mapFrontEnd && ReferenceEquals(install, location))
                {
                    liveTargetInfo.Text = result;
                    LogPitfallEvent($"Map teleport · {node.Name} · {pin.Label} · {result}");
                }
            }
            finally
            {
                checkingPin = false;
                if (!localMap.IsDisposed) displayMap?.Invoke();
            }
        };
        CancellationTokenSource? localMapLoad = null;
        host.Disposed += (_, _) =>
        {
            localMapLoad?.Cancel();
            localMapLoad?.Dispose();
            recordedRouteTimer.Stop();
            recordedRouteTimer.Dispose();
        };
        float minMapHeight = 0, maxMapHeight = 0;
        showRequirements.CheckedChanged += (_, _) => localMap.SetShowRequirementBadges(showRequirements.Checked);
        showRecordedRoute.CheckedChanged += (_, _) =>
        {
            if (showRecordedRoute.Checked) recordedRouteTimer.Start();
            else
            {
                recordedRouteTimer.Stop();
                routeVisitPicker.Visible = false;
                routeStatus.Visible = false;
                localMap.SetRecordedRoute(0, 0, [], null);
            }
            displayMap?.Invoke();
        };
        routeVisitPicker.SelectedIndexChanged += (_, _) =>
        {
            if (updatingRoutePicker) return;
            if (animatedLocalMapTracks is null) routePlaybackManuallyControlled = false;
            browseRouteClock.Restart();
            UpdateRecordedRoute();
        };
        useProfileTrace.Click += (_, _) =>
        {
            animatedLocalMapTracks = null;
            animatedLocalMapFileName = null;
            UpdateRecordedRoute();
        };
        loadAnimatedRoute.Click += async (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = "Gizmo86 animated ghost (*.gzg)|*.gzg", CheckFileExists = true,
                Title = "Load a route for map replay" };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            loadAnimatedRoute.Enabled = false;
            useProfileTrace.Enabled = false;
            try
            {
                string path = picker.FileName;
                LocalMapRouteTrack[] loaded = await Task.Run(() =>
                    LocalMapRouteTrack.FromAnimated(AnimatedGhostFileWorkflow.Open(path).Run));
                if (localMap.IsDisposed) return;
                animatedLocalMapTracks = loaded;
                animatedLocalMapFileName = Path.GetFileName(path);
                showRecordedRoute.Checked = true;
                UpdateRecordedRoute();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                or ArgumentException or OverflowException)
            {
                if (!localMap.IsDisposed)
                {
                    routeStatus.Text = $"Could not load route: {error.Message}";
                    routeStatus.Visible = true;
                    LogPitfallEvent($"Animated map route could not be opened: {error.Message}");
                }
            }
            finally
            {
                if (!localMap.IsDisposed)
                {
                    loadAnimatedRoute.Enabled = true;
                    useProfileTrace.Enabled = animatedLocalMapTracks is not null;
                }
            }
        };
        recordedRouteTimer.Tick += (_, _) => UpdateRecordedRoute();
        heightCut.ValueChanged += (_, _) =>
        {
            if (!heightCut.Enabled || heightValue.IsDisposed) return;
            float z = minMapHeight + (maxMapHeight - minMapHeight) * (heightCut.Value / 1000f);
            heightValue.Text = z.ToString("0.00", CultureInfo.InvariantCulture);
            localMap.SetHeightCut(z);
        };
        localMap.SurfaceLoaded += (minimum, maximum, hasCollisionBounds) =>
        {
            localMap.SetCollectedIdols(graph.Selected is { IsLevel: true } displayed
                ? ReadMapProgress().CollectedIdols(displayed.Crc) : []);
            minMapHeight = minimum;
            maxMapHeight = maximum;
            heightCut.Enabled = float.IsFinite(minimum) && float.IsFinite(maximum) && maximum > minimum;
            localFit.Enabled = hasCollisionBounds;
            localMap.SetFitCollisionBounds(hasCollisionBounds && localFit.Checked);
            int midpointPosition = heightCut.Minimum + (heightCut.Maximum - heightCut.Minimum) / 2;
            float midpointZ = minimum + (maximum - minimum) / 2f;
            heightCut.Value = midpointPosition;
            heightValue.Text = midpointZ.ToString("0.00", CultureInfo.InvariantCulture);
            localMap.SetHeightCut(midpointZ);
        };
        void RequestLocalPreview(LevelMapNode node)
        {
            if (!node.IsLevel || requestedLocalMapId == node.Id && localMap.LoadedMapId == node.Id && localMap.HasSurface) return;
            requestedLocalMapId = node.Id;
            localMapLoad?.Cancel();
            localMapLoad?.Dispose();
            if (install is not { IsPlausible: true } location)
            {
                localMap.SetLoading(node.Id, node.Name, "Choose the installed Pitfall folder to load local level maps.");
                return;
            }
            localMap.SetLoading(node.Id, node.Name, "Loading local level data…");
            localMapLoad = new CancellationTokenSource();
            _ = LoadLocalLevelMapAsync(localMap, node, location.GameDirectory, localMapLoad.Token);
        }
        switchLevel.Click += (_, _) => _ = SwitchLevelAsync();
        (int Visited, int Complete, int Total, long CollectedIdolValue, long TotalIdolValue,
            bool ObjectiveCountsComplete, int? Percent) AreaProgress(string mapSet)
        {
            LevelMapNode[] members = map.Nodes.Where(node => node.IsLevel &&
                map.AreaSetsByLevel.TryGetValue(node.Id, out string[]? sets) && sets.Contains(mapSet, StringComparer.OrdinalIgnoreCase))
                .DistinctBy(node => node.Id, StringComparer.OrdinalIgnoreCase).ToArray();
            if (members.Length == 0) return (0, 0, 0, 0, 0, false, null);
            MapProgressSnapshot progress = ReadMapProgress();
            int visited = members.Count(node => progress.HasVisited(node.Crc));
            int completed = members.Count(node => progress.IsComplete(node.Crc));
            bool countsComplete = members.All(node => objectiveCountsByLevel.TryGetValue(node.Id, out LevelObjectiveTotals? counts) && counts.Readable);
            long idolTotal = countsComplete ? members.Sum(node => (long)objectiveCountsByLevel[node.Id].IdolValueUnits) : 0;
            long collected = countsComplete ? members.Sum(node => Math.Clamp(progress.ObservedIdolValue(node.Crc), 0,
                (long)objectiveCountsByLevel[node.Id].IdolValueUnits)) : 0;
            int? percent = WorldMapPresentation.ProgressPercent(visited, members.Length, collected, idolTotal, countsComplete);
            return (visited, completed, members.Length, collected, idolTotal, countsComplete, percent);
        }

        static string AreaDisplayName(string mapSet) => mapSet switch
        {
            "A" => "Heart of the Jungle",
            "B" => "Native Territory",
            "C" => "Lost Caverns",
            "S" => "Mountains",
            _ => mapSet
        };

        void ShowSelectedArea()
        {
            var (visited, complete, total, collected, idolTotal, countsKnown, progressPercent) = AreaProgress(selectedArea);
            selectedAreaStats.Text = total == 0
                ? $"{AreaDisplayName(selectedArea)} · No level data"
                : $"{AreaDisplayName(selectedArea)} · {visited}/{total} visited · " +
                    (countsKnown ? $"{collected}/{idolTotal} idol value · {progressPercent}% progress" : "idol totals unavailable · —% progress") +
                    $" · {complete}/{total} marked complete";
            foreach (string areaKey in areaKeys)
            {
                bool selected = string.Equals(areaKey, selectedArea, StringComparison.OrdinalIgnoreCase);
                areaProgressLabels[areaKey].LinkColor = selected ? Accent : Muted;
                areaProgressLabels[areaKey].VisitedLinkColor = selected ? Accent : Muted;
                areaProgressLabels[areaKey].ActiveLinkColor = Ink;
            }
        }

        void RefreshExplorationDisplay()
        {
            MapProgressSnapshot progress = ReadMapProgress();
            graph.ExploredLevelIds = new HashSet<string>(levels.Where(node => progress.HasVisited(node.Crc))
                .Select(node => node.Id), StringComparer.OrdinalIgnoreCase);
            graph.CompletedLevelIds = new HashSet<string>(levels.Where(node => progress.IsComplete(node.Crc))
                .Select(node => node.Id), StringComparer.OrdinalIgnoreCase);
            graph.Invalidate();
            foreach (string set in areaKeys)
            {
                var area = AreaProgress(set);
                int progressPercent = area.Percent ?? 0;
                areaProgressLabels[set].Text = AreaDisplayName(set);
                areaStatLabels[set].Text = area.Total == 0
                    ? "No level data"
                    : area.ObjectiveCountsComplete
                        ? $"{area.Visited}/{area.Total} visited · {area.CollectedIdolValue}/{area.TotalIdolValue} idol value\r\n{progressPercent}% progress"
                        : $"{area.Visited}/{area.Total} visited · idol totals —\r\n—% progress";
                areaCompletionMeters[set].Tag = area.Percent is null ? 0 : progressPercent;
                areaCompletionMeters[set].AccessibleDescription =
                    area.Percent is int percent
                        ? $"{percent}% tracked progress: visited levels plus observed idol value, out of {area.Total} levels and {area.TotalIdolValue} idol value. {area.Complete} levels are manually marked complete."
                        : $"Progress percentage unavailable until idol placement counts are readable for all {area.Total} levels.";
                areaCompletionMeters[set].Invalidate();
                areaStatLabels[set].AccessibleName = area.Percent is int value
                    ? $"{AreaDisplayName(set)}: {area.Visited} of {area.Total} visited, {area.CollectedIdolValue} of {area.TotalIdolValue} idol value collected, {value}% progress. {area.Complete} manually marked complete."
                    : $"{AreaDisplayName(set)}: {area.Visited} of {area.Total} visited; percentage unavailable because placement totals are not fully readable.";
            }
            ShowSelectedArea();
            if (graph.Selected is { IsLevel: true } selected)
            {
                selectedLevelStats.Text = $"{selected.Name} · {DescribeLevelCollectibles(selected)}";
                localMap.SetCollectedIdols(progress.CollectedIdols(selected.Crc));
            }
            else selectedLevelStats.Text = "Select a level to see collectible totals.";
        }

        graph.NodeDetails = node => node.IsLevel ? DescribeLevelCollectibles(node) : "";

        refreshMapProgressDisplay = RefreshExplorationDisplay;

        void UpdateSwitch()
        {
            switchLevel.AccessibleName = mapFrontEnd ? "Start at entrance" : "Load via entrance";
            switchLevel.AccessibleDescription = mapFrontEnd
                ? "Sets the selected supported entrance as the normal new-game start point. This is not a coordinate teleport."
                : "Loads the selected level through Pitfall's normal level transition using the chosen supported entrance. This is not a coordinate teleport.";
            switchLevel.Enabled = !switching && processId is not null &&
                graph.Selected is { CrashObserved: false } &&
                entrance.SelectedItem is NumberedEntrance { Route: { } arrival } &&
                (mapFrontEnd ? arrival.IsDefault : arrival.CanUseFrom(mapWorldCrc));
        }

        async Task SwitchLevelAsync()
        {
            if (!switchLevel.Enabled || processId is not int pid || install is not { IsPlausible: true } location ||
                entrance.SelectedItem is not NumberedEntrance { Route: { } arrival } selected ||
                level.SelectedItem is not LevelMapNode target)
                return;
            bool newGame = mapFrontEnd;
            uint source = newGame ? 0 : mapWorldCrc;
            switching = true;
            UpdateSwitch();
            status.Text = $"Requesting {target.Name}…";
            try
            {
                string path = PitfallExecutablePath;
                string result = await RequestManualLevelAsync(pid, path, source, arrival, target.Name, newGame);
                if (!host.IsDisposed)
                {
                    string origin = newGame ? "main menu" : levels.FirstOrDefault(n => n.Crc == source)?.Name ?? PcLevelNames.Resolve(source);
                    checker.Record(selected, origin, result);
                    status.Text = $"{target.Name} #{selected.Number} · {result}";
                }
            }
            finally
            {
                switching = false;
                if (!host.IsDisposed) UpdateSwitch();
            }
        }

        void SelectLevel(LevelMapNode node, bool moveCamera)
        {
            graph.Selected = node;
            if (moveCamera) graph.FocusNode(node);
            graph.Invalidate();
            selectedLocalNode = node.IsLevel ? node : null;
            if (selectedLocalNode is { } selectedLevel) RequestLocalPreview(selectedLevel);
            else
            {
                localMap.SetPlayerPath(0, []);
                localMap.SetRecordedRoute(0, 0, [], null);
            }
            localMap.SetSurveyedArrival(node.Survey is { Status: "arrived" } survey ? survey.Position : null);
            var entries = node.IsLevel ? checker.Read(node, map) : [];
            entrance.Items.Clear();
            if (entries.Length == 0) entrance.Items.Add("No entrances recorded");
            else entrance.Items.AddRange(entries);
            var available = entries.FirstOrDefault(e => e.Route is { Experimental: false } route &&
                route.Source == mapWorldCrc);
            entrance.SelectedIndex = available is null ? 0 : Array.IndexOf(entries, available);
            entrance.Enabled = entries.Length > 0;
            UpdateSwitch();

            selectedLevelStats.Text = node.IsLevel
                ? $"{node.Name} · {DescribeLevelCollectibles(node)}"
                : "Select a level to see collectible totals.";
            LocalMapAccessNote[] accessNotes = map.Edges
                .Where(edge => edge.From == node && edge.Community && edge.Requirements is not null)
                .Select(edge => new LocalMapAccessNote(edge.To.Name, edge.Requirements!))
                .DistinctBy(note => $"{note.Destination}|{note.Requirements}", StringComparer.OrdinalIgnoreCase)
                .ToArray();
            localMap.SetAccessNotes(accessNotes);
        }

        level.SelectedIndexChanged += (_, _) =>
        {
            if (level.SelectedItem is LevelMapNode node) SelectLevel(node, moveCamera: true);
        };
        level.SelectionChangeCommitted += (_, _) => { followCurrent = false; SetFollowHarry(false); };
        entrance.SelectedIndexChanged += (_, _) =>
        {
            UpdateSwitch();
            var selected = entrance.SelectedItem as NumberedEntrance;
            if (switching) return;
            status.Text = selected?.Route switch
            {
                _ when graph.Selected?.CrashObserved == true =>
                    "Pitfall exited during this survey load. Switching to this level is disabled pending investigation.",
                ManualLevelRoute { IsDefault: true } when mapFrontEnd => "",
                ManualLevelRoute { IsDefault: true } => "",
                ManualLevelRoute { Experimental: true } when switchLevel.Enabled =>
                    "Experimental entrance · not verified in gameplay.",
                ManualLevelRoute arrival when switchLevel.Enabled => $"Ready to load via {arrival.From}.",
                ManualLevelRoute arrival => $"This entrance is available while playing in {arrival.From}.",
                _ when selected is not null => "Entrance details unavailable.",
                _ => "Choose a destination and an entrance."
            };
        };
        graph.NodeClicked += node =>
        {
            followCurrent = false;
            SetFollowHarry(false);
            if (node.IsLevel)
            {
                if (!Equals(level.SelectedItem, node)) level.SelectedItem = node;
                else SelectLevel(node, moveCamera: false);
            }
            else
            {
                level.SelectedIndex = -1;
                SelectLevel(node, moveCamera: false);
            }
        };
        uint previous = uint.MaxValue;
        bool previousFrontEnd = false;
        int? previousMapProcess = null;
        int previousMapVisit = -1;
        levelsForDisplay = levels;
        displayMap = () =>
        {
            // Map selections are refreshed by the session pulse. Updating control
            // state while a native popup is open can dismiss every dropdown in the
            // toolbar; keep the displayed projection stable until it closes.
            if (V3ComboBox.IsAnyDropDownOpen) return;
            UpdateSwitch();
            uint crc = processId is not null && !mapFrontEnd ? mapWorldCrc : 0;
            LevelMapNode? liveLevel = crc == 0 ? null : levelsForDisplay.FirstOrDefault(n => n.Crc == crc);
            bool sameLevel = liveLevel is not null && selectedLocalNode?.Id == liveLevel.Id;
            if (crc != previous || processId != previousMapProcess || visit != previousMapVisit)
            {
                ++pinCheckGeneration;
                liveTargetInfo.Text = "";
                previousMapProcess = processId;
                previousMapVisit = visit;
            }
            teleportPin.Enabled = !checkingPin &&
                selectedPin is { Kind: PcPlacementKind.Explorer or PcPlacementKind.Shaman or
                    PcPlacementKind.Idol or PcPlacementKind.GoldIdol } && sameLevel;
            localMap.SetPlayer(processId is not null && !mapFrontEnd && !wasGameLoading && sameLevel ? telemetrySnapshot : null,
                selectedLocalNode?.Name);
            uint pathLevelCrc = showHarryPath.Checked && sameLevel && !mapFrontEnd && !wasGameLoading ? crc : 0;
            localMap.SetPlayerPath(pathLevelCrc,
                pathLevelCrc != 0 ? LocalMapPathTrail(pathLevelCrc) : []);
            UpdateRecordedRoute();
            if (crc == previous && mapFrontEnd == previousFrontEnd) return;
            previous = crc;
            previousFrontEnd = mapFrontEnd;
            graph.Current = liveLevel;
            current.Text = mapFrontEnd ? "Pitfall main menu · choose a New Game start" : crc == 0 ? "Current level: —" :
                $"Current level: {graph.Current?.Name ?? PcLevelNames.Resolve(crc)}";
            locate.Enabled = graph.Current is not null;
            if (followCurrent && graph.Current is { } node)
            {
                bool firstLevel = level.SelectedIndex < 0;
                level.SelectedItem = node;
                if (firstLevel) graph.Fit();
            }
            graph.Invalidate();
        };
        RefreshExplorationDisplay();

        // A local preview is useful before Pitfall is running. Pick a surveyed, non-crash
        // destination rather than leaving the page blank or defaulting to a known bad model.
        if (processId is null && levels.Length > 0)
        {
            var routeLevelIds = map.Edges.SelectMany(edge => new[] { edge.From.Id, edge.To.Id })
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            LevelMapNode? initial = levels.FirstOrDefault(n => routeLevelIds.Contains(n.Id) &&
                    n.Survey?.Position is not null && !n.CrashObserved)
                ?? levels.FirstOrDefault(n => routeLevelIds.Contains(n.Id) && !n.CrashObserved)
                ?? levels.FirstOrDefault(n => !n.CrashObserved);
            if (initial is not null) { level.SelectedItem = initial; graph.Fit(); }
        }

        if (install is { IsPlausible: true } location)
        {
            _ = LoadHarryMapIconAsync(graph, localMap, location.GameDirectory);
            _ = LoadWorldMapNodeIconsAsync(graph, location.GameDirectory);
            _ = LoadMapObjectiveCountsAsync();
        }

        async Task LoadMapObjectiveCountsAsync()
        {
            try
            {
                Dictionary<string, LevelObjectiveTotals> counts = await Task.Run(() =>
                    ReadMapObjectiveCounts(location.GameDirectory, map.Nodes));
                if (host.IsDisposed) return;
                objectiveCountsByLevel.Clear();
                foreach ((string id, LevelObjectiveTotals totals) in counts) objectiveCountsByLevel[id] = totals;
                graph.Invalidate();
                RefreshExplorationDisplay();
                if (graph.Selected is { IsLevel: true } selected)
                {
                    selectedLevelStats.Text = $"{selected.Name} · {DescribeLevelCollectibles(selected)}";
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                ArcFormatException or ArgumentException or OverflowException)
            {
                if (host.IsDisposed) return;
                foreach (string set in areaKeys)
                {
                    areaProgressLabels[set].Text = AreaDisplayName(set).ToUpperInvariant();
                    areaStatLabels[set].Text = "Progress unavailable";
                }
                mapProgressSummary.AccessibleDescription = $"Map counts unavailable: {error.Message}";
                status.Text = $"Map counts unavailable · {error.Message}";
            }
        }

        void UpdateRecordedRoute()
        {
            if (localMap.IsDisposed) return;
            // This 30 Hz preview timer may rebuild the visit selector as route
            // sources change. Defer that list update until an open popup closes.
            if (V3ComboBox.IsAnyDropDownOpen) return;
            uint liveCrc = processId is not null && !mapFrontEnd && !wasGameLoading ? mapWorldCrc : 0;
            if (followCurrent && liveCrc != 0 && selectedLocalNode?.Crc != liveCrc &&
                levelsForDisplay.FirstOrDefault(node => node.Crc == liveCrc) is { } liveMap)
                SelectLevel(liveMap, moveCamera: false);
            object? source = (object?)animatedLocalMapTracks ?? savedRoute;
            bool sourceChanged = !ReferenceEquals(lastRouteSource, source);
            if (sourceChanged)
            {
                lastRouteSource = source;
                displayedTracks = animatedLocalMapTracks ??
                    (savedRoute is null ? [] : LocalMapRouteTrack.FromTrace(savedRoute));
                recordedRouteSession.Reset();
                lastLiveTrack = null;
                liveRouteClock.Reset();
            }
            LocalMapRouteTrack? liveTrack = recordedRouteSession.Observe(processId, liveCrc, visit, displayedTracks);
            if (!ReferenceEquals(lastLiveTrack, liveTrack))
            {
                lastLiveTrack = liveTrack;
                if (liveTrack is null) liveRouteClock.Reset();
                else liveRouteClock.Restart();
            }
            useProfileTrace.Visible = animatedLocalMapTracks is not null;
            useProfileTrace.Enabled = loadAnimatedRoute.Enabled && animatedLocalMapTracks is not null;
            uint selectedCrc = selectedLocalNode?.Crc ?? 0;
            localMap.SetPortalMarkers(PortalMarkers(selectedCrc));
            bool browsing = processId is null || (!followCurrent && selectedCrc != liveCrc);
            if (sourceChanged || browseLevel != selectedCrc)
            {
                browseLevel = selectedCrc;
                browseTracks = LocalMapRouteSession.Browse(selectedCrc, displayedTracks);
                updatingRoutePicker = true;
                try
                {
                    routeVisitPicker.Items.Clear();
                    routeVisitPicker.Items.AddRange(browseTracks.Select(track => (object)$"Visit {track.VisitNumber}").ToArray());
                    if (browseTracks.Length > 0) routeVisitPicker.SelectedIndex = 0;
                }
                finally { updatingRoutePicker = false; }
                browseRouteClock.Restart();
            }
            if (!showRecordedRoute.Checked || selectedCrc == 0)
            {
                routeVisitPicker.Visible = false;
                routeStatus.Visible = false;
                localMap.SetRecordedRoute(0, 0, [], null);
                return;
            }
            routeStatus.Visible = true;
            routeVisitPicker.Visible = browsing && browseTracks.Length > 1;
            int? manualVisit = animatedLocalMapTracks is null && routePlaybackManuallyControlled &&
                selectedRouteVisit is { } selectedVisit && selectedVisit.LevelCrc == selectedCrc
                ? selectedVisit.VisitNumber : null;
            LocalMapRouteTrack? track = LocalMapRouteSession.SelectForDisplay(browsing, liveTrack,
                browseTracks, Math.Max(0, routeVisitPicker.SelectedIndex), selectedCrc, manualVisit);
            string sourceName = animatedLocalMapFileName ?? "Profile position trace";
            if (track is null)
            {
                routeStatus.Text = source is null ? "No map replay loaded" : $"{sourceName}: no matching visit";
                localMap.SetRecordedRoute(0, 0, [], null);
                return;
            }
            routeStatus.Text = $"{sourceName}: visit {track.VisitNumber}";
            Vector2? marker;
            if (manualVisit == track.VisitNumber && savedRoute is { } trace)
            {
                int index = browsing ? Array.IndexOf(browseTracks, track) : -1;
                if (index >= 0 && routeVisitPicker.SelectedIndex != index)
                {
                    updatingRoutePicker = true;
                    try { routeVisitPicker.SelectedIndex = index; }
                    finally { updatingRoutePicker = false; }
                }
                marker = track.Sample(LocalMapRouteProjection.ToMapTicks(selectedRouteElapsedTicks, trace.StopwatchFrequency));
            }
            else
            {
                Stopwatch routeClock = browsing ? browseRouteClock : liveRouteClock;
                if (!routeClock.IsRunning) routeClock.Restart();
                long offset = animatedLocalMapTracks is null
                    ? (long)selectedRouteOffsetMilliseconds * TimeSpan.TicksPerMillisecond : 0;
                marker = track.Sample(routeClock.Elapsed.Ticks + offset);
            }
            localMap.SetRecordedRoute(selectedCrc, track.VisitNumber, track.Path, marker);
        }

    }

    static async Task LoadHarryMapIconAsync(LevelMapCanvas graph, LiveLocalMapCanvas localMap, string gameDirectory)
    {
        Bitmap? marker = await Task.Run(() =>
        {
            try
            {
                using var file = File.OpenRead(Path.Combine(gameDirectory, "data", "textures.arc"));
                var archive = new ArcArchiveReader(file);
                var entry = archive.Read("textures.arc").Entries.FirstOrDefault(e =>
                    e.StoredCrc == 0x1AB90E2D && e.Size == 5166);
                if (entry is null) return null;
                using var image = archive.OpenEntry(entry);
                byte[] bytes = new byte[5166];
                image.ReadExactly(bytes);
                var texture = TxflCodec.Decode(bytes);
                using var raw = BitmapFromRgba(texture.Rgba32, texture.Header.Width, texture.Header.Height);
                // This 64x64 asset stores a separate arrow in rows 0–21 and an upside-down head below it.
                var head = raw.Clone(new Rectangle(13, 23, 36, 41), raw.PixelFormat);
                head.RotateFlip(RotateFlipType.Rotate180FlipNone);
                return head;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                ArcFormatException or TxflException or ArgumentException or OverflowException)
            {
                return null;
            }
        });
        if (graph.IsDisposed || localMap.IsDisposed) marker?.Dispose();
        else
        {
            graph.SetMarker(marker);
            localMap.SetMarker(marker);
            marker?.Dispose();
        }
    }

    static async Task LoadWorldMapNodeIconsAsync(LevelMapCanvas graph, string gameDirectory)
    {
        var icons = await Task.Run(() =>
        {
            var loaded = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var file = File.OpenRead(Path.Combine(gameDirectory, "data", "textures.arc"));
                var archive = new ArcArchiveReader(file).Read("textures.arc");
                var assets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["not-visited"] = "book_map_icon_node_not_visited",
                    ["visited"] = "book_map_icon_node_visited",
                    ["current"] = "book_map_icon_node_current"
                };
                foreach ((string state, string assetName) in assets)
                {
                    ArcEntry? entry = archive.Entries.FirstOrDefault(candidate =>
                        string.Equals(candidate.Name, assetName, StringComparison.OrdinalIgnoreCase));
                    if (entry is null || entry.Size is <= 0 or > 64_000) continue;
                    using var stream = new ArcArchiveReader(file).OpenEntry(entry);
                    byte[] bytes = new byte[checked((int)entry.Size)];
                    stream.ReadExactly(bytes);
                    var texture = TxflCodec.Decode(bytes);
                    if (texture.Header.Width != 32 || texture.Header.Height != 32) continue;
                    loaded[state] = BitmapFromRgba(texture.Rgba32, texture.Header.Width, texture.Header.Height);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                ArcFormatException or TxflException or ArgumentException or OverflowException)
            {
                foreach (Bitmap image in loaded.Values) image.Dispose();
                loaded.Clear();
            }

            return loaded;
        });

        if (graph.IsDisposed)
        {
            foreach (Bitmap image in icons.Values) image.Dispose();
            return;
        }
        graph.SetNodeIcons(icons);
        foreach (Bitmap image in icons.Values) image.Dispose();
    }

    internal static void DrawHarryMapHeading(Graphics graphics, PointF center, float radius, float? heading)
    {
        if (heading is not float angle || !float.IsFinite(angle)) return;
        var forward = new PointF(MathF.Cos(angle), -MathF.Sin(angle));
        var side = new PointF(-forward.Y, forward.X);
        PointF tip = new(center.X + forward.X * (radius + 8), center.Y + forward.Y * (radius + 8));
        PointF left = new(center.X + forward.X * radius + side.X * 4, center.Y + forward.Y * radius + side.Y * 4);
        PointF right = new(center.X + forward.X * radius - side.X * 4, center.Y + forward.Y * radius - side.Y * 4);
        graphics.FillPolygon(Brushes.Gold, new[] { tip, left, right });
    }

    static async Task LoadLocalLevelMapAsync(LiveLocalMapCanvas canvas, LevelMapNode level,
        string gameDirectory, CancellationToken cancellationToken)
    {
        string status;
        ModelSurface? surface = null;
        LocalMapSurfaceInfo? info = null;
        IReadOnlyList<LocalMapPin> pins = [];
        IReadOnlyList<PcWaterSurface> waterSurfaces = [];
        try
        {
            (surface, info, pins, waterSurfaces, status) = await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                string dataDirectory = Path.Combine(gameDirectory, "data");
                string archivePath = Path.Combine(dataDirectory, "models.arc");
                using var file = File.OpenRead(archivePath);
                var reader = new ArcArchiveReader(file);
                ArcEntry[] matches = reader.Read("models.arc").Entries
                    .Where(entry => string.Equals(entry.Name, level.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (matches.Length != 1) throw new InvalidDataException("No unique same-named level model was found.");
                ArcEntry entry = matches[0];
                if (entry.Size is <= 0 or > 32L * 1024 * 1024)
                    throw new InvalidDataException("The level model is outside the bounded preview size.");
                using Stream payload = reader.OpenEntry(entry);
                byte[] bytes = new byte[checked((int)entry.Size)];
                payload.ReadExactly(bytes);
                cancellationToken.ThrowIfCancellationRequested();
                ModelSurface loaded = ModelSurfaceReader.Load(bytes, dataDirectory, cancellationToken);
                if (loaded.TriangleCount == 0)
                    throw new InvalidDataException("The level model has no previewable surface.");
                LocalMapSurfaceInfo mapInfo = LocalLevelMapRenderer.Analyze(loaded);
                IReadOnlyList<LocalMapPin> loadedPins = [];
                string pinSummary;
                try
                {
                    loadedPins = ReadLocalMapPins(dataDirectory, level.Id, cancellationToken);
                    pinSummary = FormatLocalMapPinSummary(level.Id, loadedPins);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                    ArcFormatException or ArgumentException or OverflowException or System.Text.Json.JsonException)
                {
                    pinSummary = $"Placed objects unavailable · {error.Message}";
                }
                IReadOnlyList<PcWaterSurface> water = [];
                try
                {
                    water = PcLevelPlacementReader.ReadWaterSurfaces(ReadLevelPlacementPayload(dataDirectory, level.Id, cancellationToken));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                    ArcFormatException or ArgumentException or OverflowException)
                {
                    pinSummary += $" · Water objects unavailable: {error.Message}";
                }
                return (loaded, mapInfo, loadedPins, water, pinSummary);
            }, cancellationToken);
            status = (info is { HasCollisionBounds: true }
                ? "Level mesh · collision bounds used for playable-area crop"
                : "Level mesh · no useful collision bounds; showing model bounds") + " · " + status;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
            ArcFormatException or ArgumentException or OverflowException)
        {
            status = $"Static level mesh unavailable · {error.Message}";
        }

        if (canvas.IsDisposed || cancellationToken.IsCancellationRequested) return;
        if (surface is not null && info is { } bounds)
            canvas.SetSurface(level.Id, level.Name, surface, bounds, status, pins, waterSurfaces);
        else
            canvas.SetLoading(level.Id, level.Name, status);
    }

    static IReadOnlyList<PcLevelPlacement> ReadLevelPlacements(string dataDirectory, string levelId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string archivePath = Path.Combine(dataDirectory, "levels.arc");
        var archiveInfo = new FileInfo(archivePath);
        string fullArchivePath = archiveInfo.FullName;
        string archiveStamp = $"{archiveInfo.Length}:{archiveInfo.LastWriteTimeUtc.Ticks}";
        lock (placementCacheGate)
        {
            if (!string.Equals(placementCacheArchivePath, fullArchivePath, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(placementCacheArchiveStamp, archiveStamp, StringComparison.Ordinal))
            {
                placementCache.Clear();
                placementCacheArchivePath = fullArchivePath;
                placementCacheArchiveStamp = archiveStamp;
            }
            if (placementCache.TryGetValue(levelId, out IReadOnlyList<PcLevelPlacement>? cached) && cached is not null)
                return cached;
        }

        byte[] bytes = ReadLevelPlacementPayload(dataDirectory, levelId, cancellationToken);
        IReadOnlyList<PcLevelPlacement> placements = PcLevelPlacementReader.Read(bytes);
        archiveInfo.Refresh();
        string confirmedStamp = $"{archiveInfo.Length}:{archiveInfo.LastWriteTimeUtc.Ticks}";
        if (string.Equals(confirmedStamp, archiveStamp, StringComparison.Ordinal))
        {
            lock (placementCacheGate)
            {
                if (string.Equals(placementCacheArchivePath, fullArchivePath, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(placementCacheArchiveStamp, archiveStamp, StringComparison.Ordinal))
                    placementCache[levelId] = placements;
            }
        }
        return placements;
    }

    static byte[] ReadLevelPlacementPayload(string dataDirectory, string levelId, CancellationToken cancellationToken)
    {
        string archivePath = Path.Combine(dataDirectory, "levels.arc");
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("levels.arc");
        ArcEntry[] entries = archive.Entries.Where(entry =>
            string.Equals(entry.Name, levelId, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (entries.Length != 1) throw new InvalidDataException("No unique same-named level resource was found in levels.arc.");
        ArcEntry entry = entries[0];
        if (entry.Size is <= 0 or > 16L * 1024 * 1024)
            throw new InvalidDataException("The level placement resource is outside the bounded read size.");
        using Stream payload = reader.OpenEntry(entry);
        byte[] bytes = new byte[checked((int)entry.Size)];
        payload.ReadExactly(bytes);
        cancellationToken.ThrowIfCancellationRequested();
        return bytes;
    }

    static IReadOnlyList<LocalMapPin> ReadLocalMapPins(string dataDirectory, string levelId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<PcLevelPlacement> placements = ReadLevelPlacements(dataDirectory, levelId, cancellationToken);
        Dictionary<uint, string[]> destinations = ReadLevelLoadCandidates(levelId);
        var pins = new List<LocalMapPin>();
        IReadOnlyDictionary<(string Kind, uint EntityId), LocalMapObjectiveRequirement> objectiveRequirements =
            ReadLocalMapObjectiveRequirements(levelId);
        foreach (PcLevelPlacement placement in placements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (placement.Kind == PcPlacementKind.Effector)
            {
                /* Altar of Huitaca has a named Sling hint effector in the PC
                 * placement stream. It is not a breakable target, so keep its
                 * label explicit while still surfacing the nearby Sling icon
                 * at the game's own hint trigger coordinates. */
                if (placement.Name.Contains("hint_sling", StringComparison.OrdinalIgnoreCase))
                {
                    pins.Add(new(PcPlacementKind.SlingRequirement, placement.Id, placement.Position,
                        $"Sling hint · {placement.Name}", Destination: null, ScriptCrc: placement.ScriptCrc,
                        CandidateOnly: false));
                    continue;
                }
                if (TryGetPcAuthoredItemSkillMarker(placement.Name, out string hintRequirement))
                {
                    var requirementHint = new LocalMapObjectiveRequirement("pc-authored-marker", "parsed",
                        [[hintRequirement]], []);
                    pins.Add(new(PcPlacementKind.RequirementHint, placement.Id, placement.Position,
                        $"PC item/skill marker · {placement.Name}", Destination: null, ScriptCrc: placement.ScriptCrc,
                        CandidateOnly: false, Requirement: requirementHint));
                    continue;
                }
                if (!destinations.TryGetValue(placement.ScriptCrc, out string[]? names)) continue;
                string? destination = names.Length == 1 ? names[0] : string.Join(" / ", names);
                pins.Add(new(PcPlacementKind.Effector, placement.Id, placement.Position, placement.Name,
                    destination, placement.ScriptCrc, CandidateOnly: true));
                continue;
            }
            LocalMapObjectiveRequirement? requirement = placement.Kind switch
            {
                PcPlacementKind.WebTorchRequirement => new LocalMapObjectiveRequirement("pc-web-sensor", "parsed", [["torch"]], []),
                PcPlacementKind.SlingRequirement => new LocalMapObjectiveRequirement("class-derived", "parsed", [["sling"]], []),
                _ => objectiveRequirements.GetValueOrDefault((RequirementKind(placement.Kind), placement.Id))
            };
            pins.Add(new(placement.Kind, placement.Id, placement.Position, placement.Name,
                Destination: null, ScriptCrc: null, CandidateOnly: false, Requirement: requirement));
        }
        return pins;
    }

    static bool TryGetPcAuthoredItemSkillMarker(string name, out string requirement)
    {
        requirement = "";
        bool isAuthoredMarker = name.Contains("hint", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("map", StringComparison.OrdinalIgnoreCase);
        if (!isAuthoredMarker) return false;

        string normalized = name.Replace('_', ' ').Replace('-', ' ');
        if (normalized.Contains("rising strike", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("rise strike", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("risestrike", StringComparison.OrdinalIgnoreCase)) requirement = "rising strike";
        else if (normalized.Contains("down smash", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("down strike", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("downstrike", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("smash strike", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("hint smash", StringComparison.OrdinalIgnoreCase)) requirement = "smash strike";
        else if (normalized.Contains("pickaxe", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("picks", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("ice pick", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("icepick", StringComparison.OrdinalIgnoreCase)) requirement = "pickaxe";
        else if (normalized.Contains("raft", StringComparison.OrdinalIgnoreCase)) requirement = "raft";
        else if (normalized.Contains("gas mask", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("gasmask", StringComparison.OrdinalIgnoreCase)) requirement = "gas mask";
        else if (normalized.Contains("shield", StringComparison.OrdinalIgnoreCase)) requirement = "shield";
        else if (normalized.Contains("sling", StringComparison.OrdinalIgnoreCase)) requirement = "sling";
        else if (normalized.Contains("tnt", StringComparison.OrdinalIgnoreCase)) requirement = "tnt";
        else if (normalized.Contains("torch", StringComparison.OrdinalIgnoreCase)) requirement = "torch";
        else if (normalized.Contains("spiderweb", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("spider web", StringComparison.OrdinalIgnoreCase)) requirement = "torch";
        else if (normalized.Contains("dash", StringComparison.OrdinalIgnoreCase)) requirement = "dash";
        else if (normalized.Contains("super run", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("superrun", StringComparison.OrdinalIgnoreCase)) requirement = "super run";
        else if (normalized.Contains("double jump", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("dbljump", StringComparison.OrdinalIgnoreCase)) requirement = "double jump";
        else if (normalized.Contains("roll", StringComparison.OrdinalIgnoreCase)) requirement = "roll";
        else if (normalized.Contains("dive", StringComparison.OrdinalIgnoreCase)) requirement = "dive";
        else if (normalized.Contains("swim", StringComparison.OrdinalIgnoreCase)) requirement = "swim";
        else if (normalized.Contains("sneak", StringComparison.OrdinalIgnoreCase)) requirement = "sneak";
        return requirement.Length > 0;
    }

    static Dictionary<string, LevelObjectiveTotals> ReadMapObjectiveCounts(string gameDirectory,
        IReadOnlyList<LevelMapNode> nodes)
    {
        string archivePath = Path.Combine(gameDirectory, "data", "levels.arc");
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("levels.arc");
        var entries = archive.Entries.GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, LevelObjectiveTotals>(StringComparer.OrdinalIgnoreCase);
        foreach (LevelMapNode node in nodes.Where(node => node.IsLevel))
        {
            if (!entries.TryGetValue(node.Id, out ArcEntry[]? matches) || matches.Length != 1)
            {
                result[node.Id] = new(0, 0, 0, 0, 0, 0, false, "no unique levels.arc resource", new HashSet<uint>());
                continue;
            }
            ArcEntry entry = matches[0];
            if (entry.Size is <= 0 or > 16L * 1024 * 1024)
            {
                result[node.Id] = new(0, 0, 0, 0, 0, 0, false, "placement resource is outside the bounded read size", new HashSet<uint>());
                continue;
            }
            try
            {
                using Stream payload = reader.OpenEntry(entry);
                byte[] bytes = new byte[checked((int)entry.Size)];
                payload.ReadExactly(bytes);
                IReadOnlyList<PcLevelPlacement> placements = PcLevelPlacementReader.Read(bytes);
                int regular = placements.Count(placement => placement.Kind == PcPlacementKind.Idol);
                int gold = placements.Count(placement => placement.Kind == PcPlacementKind.GoldIdol);
                int explorers = placements.Count(placement => placement.Kind == PcPlacementKind.Explorer);
                int shamans = placements.Count(placement => placement.Kind == PcPlacementKind.Shaman);
                int artifacts = placements.Count(placement => placement.Kind == PcPlacementKind.Artifact);
                HashSet<uint> uniqueIdolPlacementIds = placements
                    .Where(placement => placement.Id != 0 && placement.Kind is PcPlacementKind.Idol or PcPlacementKind.GoldIdol)
                    .GroupBy(placement => placement.Id)
                    .Where(group => group.Count() == 1)
                    .Select(group => group.Key)
                    .ToHashSet();
                result[node.Id] = new(regular + gold * 5, regular, gold, explorers, shamans, artifacts, true,
                    "Counts read from this installed PC level's placements; not a save-file completion flag.", uniqueIdolPlacementIds);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or ArcFormatException or
                ArgumentException or OverflowException)
            {
                result[node.Id] = new(0, 0, 0, 0, 0, 0, false, error.Message, new HashSet<uint>());
            }
        }
        return result;
    }

    static IReadOnlyDictionary<(string Kind, uint EntityId), LocalMapObjectiveRequirement>
        ReadLocalMapObjectiveRequirements(string levelId)
    {
        using Stream resource = typeof(MapData).Assembly.GetManifestResourceStream("Gizmo86.Map.LevelRequirements")
            ?? throw new InvalidDataException("Missing PC per-level item and skill requirement catalog.");
        using JsonDocument document = JsonDocument.Parse(resource);
        JsonElement levels = document.RootElement.GetProperty("levels");
        JsonElement level = levels.EnumerateArray().FirstOrDefault(entry =>
            string.Equals(ReadJsonString(entry, "levelId"), levelId, StringComparison.OrdinalIgnoreCase));
        if (level.ValueKind != JsonValueKind.Object ||
            !level.TryGetProperty("objectives", out JsonElement objectives) || objectives.ValueKind != JsonValueKind.Array)
            return new Dictionary<(string Kind, uint EntityId), LocalMapObjectiveRequirement>();

        var result = new Dictionary<(string Kind, uint EntityId), LocalMapObjectiveRequirement>();
        foreach (JsonElement objective in objectives.EnumerateArray())
        {
            string? kind = ReadJsonString(objective, "kind");
            string? entityText = ReadJsonString(objective, "pcEntityId");
            string joinStatus = objective.TryGetProperty("join", out JsonElement join)
                ? ReadJsonString(join, "status") ?? "unresolved" : "unresolved";
            if (kind is null || entityText is null || !TryReadHexId(entityText, out uint entityId)) continue;

            JsonElement optionsElement = objective.TryGetProperty("requirementOptions", out JsonElement optionContainer) &&
                optionContainer.ValueKind == JsonValueKind.Object && optionContainer.TryGetProperty("options", out JsonElement options)
                ? options : default;
            string parseStatus = optionContainer.ValueKind == JsonValueKind.Object
                ? ReadJsonString(optionContainer, "parseStatus") ?? "unresolved" : "unresolved";
            string[] raw = optionContainer.ValueKind == JsonValueKind.Object && optionContainer.TryGetProperty("raw", out JsonElement rawElement)
                ? ReadRequirementGroups(rawElement).SelectMany(group => group).ToArray() : [];
            var requirement = new LocalMapObjectiveRequirement(joinStatus, parseStatus,
                ReadRequirementGroups(optionsElement), raw);
            result.TryAdd((kind, entityId), requirement);
        }
        return result;
    }

    static string RequirementKind(PcPlacementKind kind) => kind switch
    {
        PcPlacementKind.Idol or PcPlacementKind.GoldIdol => "idol",
        PcPlacementKind.Explorer => "explorer",
        PcPlacementKind.Shaman => "shaman",
        _ => ""
    };

    static bool TryReadHexId(string text, out uint value)
    {
        ReadOnlySpan<char> digits = text.AsSpan().Trim();
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) digits = digits[2..];
        return uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }

    static string? ReadJsonString(JsonElement element, string property)
        => element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
    static IReadOnlyList<string[]> ReadRequirementGroups(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0) return [];
        JsonElement first = value[0];
        if (first.ValueKind == JsonValueKind.String)
            return [value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString()!).ToArray()];
        return value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Array)
            .Select(item => item.EnumerateArray().Where(token => token.ValueKind == JsonValueKind.String)
                .Select(token => token.GetString()!).ToArray())
            .Where(group => group.Length > 0).ToArray();
    }

    static Dictionary<uint, string[]> ReadLevelLoadCandidates(string sourceLevelId)
    {
        using Stream resource = typeof(MapData).Assembly.GetManifestResourceStream("Gizmo86.Map.Entrances")
            ?? throw new InvalidDataException("Missing static PC LoadLevel candidate index.");
        using JsonDocument document = JsonDocument.Parse(resource);
        var candidates = new Dictionary<uint, List<string>>();
        if (!document.RootElement.TryGetProperty("candidates", out JsonElement rows) || rows.ValueKind != JsonValueKind.Array)
            return [];
        foreach (JsonElement row in rows.EnumerateArray())
        {
            if (!row.TryGetProperty("sourceLevelIdFromScriptName", out JsonElement source) ||
                !string.Equals(source.GetString(), sourceLevelId, StringComparison.OrdinalIgnoreCase) ||
                !row.TryGetProperty("scriptStoredCrc", out JsonElement scriptElement)) continue;
            string? scriptText = scriptElement.GetString();
            if (scriptText is null || scriptText.Length != 10 || !scriptText.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                !uint.TryParse(scriptText.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint script)) continue;
            string? destination = row.TryGetProperty("destinationLevelName", out JsonElement destinationElement) &&
                destinationElement.ValueKind == JsonValueKind.String ? destinationElement.GetString() : null;
            if (destination is null && row.TryGetProperty("destinationResourceCrc", out JsonElement crcElement) &&
                crcElement.ValueKind == JsonValueKind.String)
            {
                string? crcText = crcElement.GetString();
                if (crcText is { Length: 10 } && crcText.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                    uint.TryParse(crcText.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint crc))
                {
                    string resolved = PcLevelNames.Resolve(crc);
                    if (!resolved.StartsWith("Unknown level", StringComparison.Ordinal)) destination = resolved;
                }
            }
            destination ??= "Destination unresolved";
            if (!candidates.TryGetValue(script, out List<string>? names)) candidates[script] = names = [];
            if (!names.Contains(destination, StringComparer.OrdinalIgnoreCase)) names.Add(destination);
        }
        return candidates.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }

    static string FormatLocalMapPinSummary(string levelId, IReadOnlyList<LocalMapPin> pins)
    {
        if (pins.Count == 0 && levelId.StartsWith("0-", StringComparison.OrdinalIgnoreCase))
            return "Placed-object reader does not yet support this 0-* test-scene format.";
        int artifacts = pins.Count(pin => pin.Kind == PcPlacementKind.Artifact);
        int idols = pins.Count(pin => pin.Kind == PcPlacementKind.Idol);
        int goldReferences = pins.Count(pin => pin.Kind == PcPlacementKind.GoldIdolReward);
        int explorers = pins.Count(pin => pin.Kind == PcPlacementKind.Explorer);
        int shamans = pins.Count(pin => pin.Kind == PcPlacementKind.Shaman);
        int exits = pins.Count(pin => pin.Kind == PcPlacementKind.Effector);
        int torchWebs = pins.Count(pin => pin.Kind == PcPlacementKind.WebTorchRequirement);
        int slingTargets = pins.Count(pin => pin.Kind == PcPlacementKind.SlingRequirement);
        int authoredMarkers = pins.Count(pin => pin.Kind == PcPlacementKind.RequirementHint);
        int requirementBadges = pins.Count(pin => pin.Requirement is { HasRequirement: true });
        int unknownRequirements = pins.Count(pin =>
            (pin.Requirement is null || !pin.Requirement.HasReliableJoin) &&
            pin.Kind is (PcPlacementKind.Idol or PcPlacementKind.GoldIdol or PcPlacementKind.Explorer or PcPlacementKind.Shaman));
        return $"Map pins: {idols} idols · {artifacts} temple artifacts · {goldReferences} gold-idol reward references · {explorers} explorers · {shamans} shamans · {torchWebs} torch webs · {slingTargets} Sling targets · {authoredMarkers} PC item/skill markers · {exits} exit candidates · {requirementBadges} known requirement badges · {unknownRequirements} unknown";
    }

}

sealed record LevelMapNode(string Id, string Name, uint Crc, bool IsLevel, MapSurveyArrival? Survey = null)
{
    public bool CrashObserved => Survey?.Status == "crash-observed";
    public override string ToString() => CrashObserved ? $"{Name} (crash observed)" : Name;
}

sealed record MapSurveyArrival(string Status, string? OriginName, string? OriginEvidence, string? Coordinates,
    string? ContinuedTo, Vector3? Position)
{
    public string Describe()
    {
        string result = Status switch
        {
            "crash-observed" => "Pitfall exited during the survey load",
            "continued" => $"automatically continued to {ContinuedTo}",
            "arrived" when Coordinates is not null => $"arrival observed · {Coordinates}",
            "arrived" => "level reached · spawn coordinates unresolved",
            _ => "arrival unconfirmed",
        };
        string? origin = OriginEvidence switch
        {
            "natural-load-observed" => $"observed entrance from {OriginName}",
            "mapped-origin" => $"likely entrance from {OriginName} (selector and route agree)",
            "selector-only" => $"selector points to {OriginName}; route unconfirmed",
            _ => null,
        };
        return origin is null ? result : $"{result} · {origin}";
    }
}

sealed record LocalMapAccessNote(string Destination, string Requirements);
sealed record LevelObjectiveTotals(int IdolValueUnits, int RegularIdols, int GoldIdolLocations,
    int Explorers, int Shamans, int Artifacts, bool Readable, string Note, IReadOnlySet<uint> UniqueIdolPlacementIds);

sealed record LevelMapEdge(LevelMapNode From, LevelMapNode To, string Source, bool Directed, string? Requirements)
{
    public bool Community => Source == "archived-community-transition-candidates";
    public bool Reported => Source == "user-reported-route-assertions";
    public bool Observed => Source == "pc-survey-observed";
    public bool Inferred => Source == "pc-survey-inferred";
}

sealed record LevelEntrance(string Id, string Description, uint Destination, string Evidence)
{
    public override string ToString() => Description;
}

sealed record MapData(LevelMapNode[] Nodes, LevelMapEdge[] Edges, LevelEntrance[] Entrances,
    Dictionary<string, string[]> AreaSetsByLevel)
{
    public static MapData Read()
    {
        using var world = ReadResource("Gizmo86.Map.World");
        using var scripts = ReadResource("Gizmo86.Map.Entrances");
        using var atlas = ReadResource("Gizmo86.Map.EntranceAtlas");
        using var survey = ReadResource("Gizmo86.Map.Survey");
        var arrivals = survey.RootElement.GetProperty("levels").EnumerateArray()
            .ToDictionary(entry => String(entry, "id")!, ReadSurveyArrival, StringComparer.OrdinalIgnoreCase);
        var nodes = new Dictionary<string, LevelMapNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in world.RootElement.GetProperty("levels").EnumerateArray())
        {
            string id = String(entry, "levelId")!;
            uint crc = ManualLevelRoute.Defaults.TryGetValue(id, out var fallback)
                ? fallback.Destination : Crc(entry, "currentLevelCrc");
            nodes.Add(id, new(id, String(entry, "pcDisplayName") ?? String(entry, "communitySourceName") ?? id,
                crc, true, arrivals.GetValueOrDefault(id)));
        }
        var areaSets = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement route in world.RootElement.GetProperty("routeAssertions").EnumerateArray())
        {
            if (String(route, "sourceCollection") != "installed-pc-map-pairs" ||
                !route.TryGetProperty("sourceRecord", out JsonElement sourceRecord)) continue;
            string? set = String(sourceRecord, "map_set");
            if (set is not ("A" or "B" or "C" or "S")) continue;
            foreach (string prefix in new[] { "from", "to" })
            {
                string? levelId = String(route, prefix + "LevelId");
                if (levelId is null || !nodes.ContainsKey(levelId)) continue;
                if (!areaSets.TryGetValue(levelId, out HashSet<string>? memberships))
                    areaSets[levelId] = memberships = new(StringComparer.OrdinalIgnoreCase);
                memberships.Add(set);
            }
        }
        LevelMapNode Resolve(JsonElement route, string prefix)
        {
            string? id = String(route, prefix + "LevelId");
            if (id is not null && nodes.TryGetValue(id, out var level)) return level;
            string token = String(route, prefix + "EndpointId")!;
            string key = "point:" + token;
            if (!nodes.TryGetValue(key, out var point))
                nodes.Add(key, point = new(token, String(route, prefix + "EndpointName") ?? token, 0, false));
            return point;
        }
        var edges = world.RootElement.GetProperty("routeAssertions").EnumerateArray().Select(route =>
        {
            JsonElement requirements = route.GetProperty("sourceRequirements");
            return new LevelMapEdge(Resolve(route, "from"), Resolve(route, "to"), String(route, "sourceCollection")!,
                String(route, "directionality") == "directed", FormatRequirements(requirements));
        }).ToList();
        foreach (var trace in survey.RootElement.GetProperty("observedExits").EnumerateArray())
            edges.Add(new(nodes[String(trace, "from")!], nodes[String(trace, "to")!], "pc-survey-observed", true, null));
        foreach (var hint in survey.RootElement.GetProperty("levels").EnumerateArray())
        {
            if (String(hint, "originEvidence") == "mapped-origin" && String(hint, "origin") is { } origin)
                edges.Add(new(nodes[origin], nodes[String(hint, "id")!], "pc-survey-inferred", true, null));
        }
        var entrances = scripts.RootElement.GetProperty("candidates").EnumerateArray()
            .Where(record => String(record, "pairAssessment") == "static-pair-candidate-runtime-unverified")
            .Select(record =>
            {
                string script = String(record, "scriptName")!;
                string origin = String(record, "sourceLevelNameFromScriptName") ?? script;
                string marker = String(record, "singleMarkerResourceCrc") ?? "unknown";
                return new LevelEntrance(String(record, "recordId")!, $"From {origin} (script candidate)",
                    Crc(record, "destinationResourceCrc"), $"{script} · walk marker {marker}");
            })
            .Where(entry => nodes.Values.Any(node => node.IsLevel && node.Crc == entry.Destination))
            .ToList();
        foreach (var entry in atlas.RootElement.GetProperty("specialEntranceCandidates").EnumerateArray())
        {
            var from = nodes[String(entry, "from")!];
            var to = nodes[String(entry, "to")!];
            uint selector = Crc(entry, "selectorCandidate");
            if (ManualLevelRoute.All.Any(route => route.Source == from.Crc &&
                route.Destination == to.Crc && route.Selector == selector)) continue;
            entrances.Add(new($"special:{from.Id}:{to.Id}:{selector:X8}",
                $"From {from.Name} · {String(entry, "label")} (research)", to.Crc,
                $"{String(entry, "scriptName")} · selector candidate 0x{selector:X8}"));
        }
        foreach (var entry in atlas.RootElement.GetProperty("routes").EnumerateArray())
        {
            var from = nodes[String(entry, "from")!];
            var to = nodes[String(entry, "to")!];
            if (ManualLevelRoute.All.Any(route => route.Source == from.Crc && route.Destination == to.Crc)) continue;
            entrances.Add(new($"atlas:{from.Id}:{to.Id}", $"From {from.Name} (route lead)", to.Crc,
                "Directional route in the atlas · doorway selector unknown"));
        }
        foreach (var entry in atlas.RootElement.GetProperty("levels").EnumerateArray())
        {
            var node = nodes[String(entry, "id")!];
            foreach (var marker in entry.GetProperty("defaultLoad").GetProperty("levelScriptStartMarkers").EnumerateArray())
            {
                string id = marker.GetString()!;
                entrances.Add(new($"start:{node.Id}:{id}", $"Start marker {id} (research)", node.Crc,
                    "Referenced by the level's own script · matching marker ID found in the level payload"));
            }
        }
        int NodeAreaOrder(LevelMapNode node) => areaSets.TryGetValue(node.Id, out HashSet<string>? sets)
            ? sets.Select(WorldMapPresentation.AreaOrder).DefaultIfEmpty(WorldMapPresentation.AreaOrder(node.Id)).Min()
            : WorldMapPresentation.AreaOrder(node.Id);
        LevelMapNode[] orderedNodes = nodes.Values.OrderBy(NodeAreaOrder)
            .ThenBy(node => node.Id, StringComparer.OrdinalIgnoreCase)
            .ThenBy(node => node.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        return new(orderedNodes, edges.ToArray(), entrances.ToArray(), areaSets.ToDictionary(
            pair => pair.Key, pair => pair.Value.Order(StringComparer.OrdinalIgnoreCase).ToArray(), StringComparer.OrdinalIgnoreCase));
    }

    static MapSurveyArrival ReadSurveyArrival(JsonElement entry)
    {
        var xyz = entry.GetProperty("xyz");
        string? coordinates = xyz.ValueKind == JsonValueKind.Array
            ? FormattableString.Invariant($"X {xyz[0].GetSingle():0.##}, Y {xyz[1].GetSingle():0.##}, Z {xyz[2].GetSingle():0.##}")
            : null;
        Vector3? position = xyz.ValueKind == JsonValueKind.Array && xyz.GetArrayLength() == 3
            ? new Vector3(xyz[0].GetSingle(), xyz[1].GetSingle(), xyz[2].GetSingle())
            : null;
        return new(String(entry, "status")!, String(entry, "originName"), String(entry, "originEvidence"),
            coordinates, String(entry, "continuedTo"), position);
    }

    static JsonDocument ReadResource(string name)
    {
        using var stream = typeof(MapData).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException($"Missing map resource {name}.");
        return JsonDocument.Parse(stream);
    }

    static string? FormatRequirements(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String) return value.GetString();
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0) return null;
        return string.Join(", ", value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.Array
            ? $"[{FormatRequirements(item)}]" : FormatRequirements(item)));
    }

    static string? String(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    static uint Crc(JsonElement element, string property)
        => String(element, property) is { } text && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint crc) ? crc : 0;
}
