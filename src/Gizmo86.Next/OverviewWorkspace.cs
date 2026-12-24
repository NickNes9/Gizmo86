using System.Reflection;
using System.Diagnostics;
using System.Globalization;
using System.Drawing;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    readonly PitfallFrameCounterReader overviewFrameReader = new();
    readonly List<(long At, long Frames)> overviewFrameSamples = [];
    readonly System.Windows.Forms.Timer overviewFramePulse = new() { Interval = 1000 };
    long? overviewPreviousFrames;
    long overviewPreviousAt;
    int? overviewFrameProcessId;
    OverviewBanner? overviewHero;
    string? overviewBackdropSet;
    IReadOnlyDictionary<uint, string> overviewAreaSetsByCrc = new Dictionary<uint, string>();
    long overviewArrival;
    Label? overviewLevelId, overviewCharacter;
    Label? overviewPosition;
    Label? overviewHeading;
    Label? overviewPlayerState;
    Label? overviewIdols;
    Label? overviewHealth;
    Label? overviewCanteen;
    Label? overviewOxygen;

    Label? overviewCpu;
    Label? overviewGpu;
    Label? overviewMemory;
    Label? overviewFps;
    Panel? overviewFpsGraph;
    FlowLayoutPanel? overviewItems;
    FlowLayoutPanel? overviewAbilities;
    PictureBox? overviewCanteenSlot;
    PictureBox? overviewTorchSlot;
    PictureBox? overviewSlingSlot;
    PictureBox? overviewStinkSlot;

    void OpenOverview()
    {
        pageHost.Controls.Clear();
        overviewAreaSetsByCrc = ReadOverviewAreaSetsByCrc();
        overviewBackdropSet = "A";
        var root = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, RowCount = 0,
            BackColor = Surface, Margin = new(0) };
        root.ColumnStyles.Add(new(SizeType.Percent, 100));
        pageHost.Controls.Add(root);
        var hero = new OverviewBanner { Dock = DockStyle.Top, Height = Dips(156),
            BackColor = Surface, Margin = new(0, 0, 0, Dips(12)),
            BackgroundImage = LoadOverviewImage(OverviewAreaResource("A")) };
        overviewHero = hero;
        hero.Disposed += (_, _) => hero.BackgroundImage?.Dispose();
        AddOverviewRow(root, hero);
        var body = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1,
            BackColor = Surface, Margin = Padding.Empty };
        body.ColumnStyles.Add(new(SizeType.Percent, 100));
        void InsetOverviewBody()
        {
            int inset = ResponsivePagePadding().Left;
            body.Padding = new Padding(inset, 0, inset, inset);
        }
        root.SizeChanged += (_, _) => InsetOverviewBody();
        InsetOverviewBody();
        AddOverviewRow(root, body);
        root = body;

        var telemetry = new Gizmo86.Next.OverviewTelemetryStrip(Surface);
        overviewPosition = TelemetryStat(telemetry, "POSITION:", "—");
        overviewHeading = TelemetryStat(telemetry, "HEADING", "—");
        overviewPlayerState = TelemetryStat(telemetry, "PLAYER STATE:", "N/A");
        overviewIdols = TelemetryStat(telemetry, "IDOLS:", "0");
        AddOverviewRow(root, telemetry);
        AddOverviewRow(root, OverviewSeparator());
        var lower = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
            BackColor = Surface, Margin = new(0, 0, 0, 12) };
        lower.ColumnStyles.Add(new(SizeType.Percent, 54));
        lower.ColumnStyles.Add(new(SizeType.Percent, 46));
        var vitals = OverviewCard("");
        vitals.Dock = DockStyle.None;
        vitals.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        var vitalsFlow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1,
            BackColor = Surface, Padding = new(Dips(22), 0, 0, 0) };
        vitalsFlow.ColumnStyles.Add(new(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++) vitalsFlow.RowStyles.Add(new(SizeType.AutoSize));
        vitalsFlow.RowCount = 3;
        AddPipMeter(vitalsFlow, 0, "Health", "pip-health.png", true);
        AddPipMeter(vitalsFlow, 1, "Canteen", "pip-canteen.png", false);
        AddPipMeter(vitalsFlow, 2, "Oxygen", "pip-oxygen.png", null);
        vitals.Controls.Add(vitalsFlow, 0, 1);
        lower.Controls.Add(vitals, 0, 0);

        var wheelCard = OverviewCard("");
        var wheel = MakeOverviewImage("inventory-wheel.png", Dips(235), Dips(235));
        wheel.SizeMode = PictureBoxSizeMode.Zoom;
        var wheelCanvas = new Panel { Width = wheel.Width, Height = wheel.Height, BackColor = Surface, Margin = new(0, 2, 0, 4), Anchor = AnchorStyles.None };
        wheelCanvas.Controls.Add(wheel);
        wheel.Location = Point.Empty;
        overviewCanteenSlot = WheelSlot(wheel, "Canteen", 50, 23, "icon_inv_canteen.png");
        overviewTorchSlot = WheelSlot(wheel, "Torch", 76, 50, "icon_inv_torch.png");
        overviewSlingSlot = WheelSlot(wheel, "Sling", 50, 76, "icon_inv_sling.png");
        overviewStinkSlot = WheelSlot(wheel, "Stink Bomb", 24, 50, "icon-bomb.png");
        wheelCard.Controls.Add(wheelCanvas, 0, 1);
        lower.Controls.Add(wheelCard, 1, 0);

        var performance = OverviewCard("SYSTEM USAGE");
        var perfBody = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
            BackColor = Surface, Padding = new(12, 0, 12, 10) };
        perfBody.ColumnStyles.Add(new(SizeType.Percent, 58));
        perfBody.ColumnStyles.Add(new(SizeType.Percent, 42));
        var perfReadings = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
            BackColor = Surface, Margin = new(0, 0, 0, 8) };
        perfReadings.ColumnStyles.Add(new(SizeType.Percent, 50)); perfReadings.ColumnStyles.Add(new(SizeType.Percent, 50));
        overviewCpu = MiniStat(perfReadings, 0, "CPU", "—");
        overviewGpu = MiniStat(perfReadings, 1, "GPU", "—");
        overviewMemory = MiniStat(perfReadings, 2, "MEMORY", "—");
        overviewFps = MiniStat(perfReadings, 3, "GAME FPS", "—");
        perfBody.Controls.Add(perfReadings, 0, 0);
        var fpsColumn = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1,
            RowCount = 2, BackColor = Surface, Margin = new(0) };
        fpsColumn.RowStyles.Add(new(SizeType.Absolute, Dips(84)));
        fpsColumn.RowStyles.Add(new(SizeType.AutoSize));
        overviewFpsGraph = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Margin = new(0) };
        overviewFpsGraph.AccessibleName = "Game FPS history";
        overviewFpsGraph.AccessibleDescription = "Successful game Present count converted to frames per second over the past 30 seconds; requires the Gizmo helper.";
        overviewFpsGraph.Paint += PaintOverviewFps;
        fpsColumn.Controls.Add(overviewFpsGraph, 0, 0);
        var fpsAxis = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
            BackColor = Surface, Margin = new(0) };
        fpsAxis.ColumnStyles.Add(new(SizeType.Percent, 50)); fpsAxis.ColumnStyles.Add(new(SizeType.Percent, 50));
        fpsAxis.Controls.Add(OverviewLabel("−30s"), 0, 0);
        var now = OverviewLabel("Now"); now.Anchor = AnchorStyles.Right;
        fpsAxis.Controls.Add(now, 1, 0);
        fpsColumn.Controls.Add(fpsAxis, 0, 1);
        perfBody.Controls.Add(fpsColumn, 1, 0);
        performance.Controls.Add(perfBody, 0, 1);
        AddOverviewRow(root, lower);
        AddOverviewRow(root, OverviewSeparator());

        var itemsCard = OverviewCard("ITEMS");
        var header = (Label)itemsCard.GetControlFromPosition(0, 0)!;
        itemsCard.Controls.Remove(header);
        var bar = new Panel { Dock = DockStyle.Top, Height = Dips(24), Margin = Padding.Empty };
        header.Anchor = AnchorStyles.Left;
        header.Location = new Point(0, Math.Max(0, (bar.Height - header.PreferredSize.Height) / 2));
        bar.Controls.Add(header);
        itemsCard.Controls.Add(bar, 0, 0);
        overviewItems = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = false, WrapContents = true,
            BackColor = Surface, Padding = new(0), Margin = new(0) };
        itemsCard.Controls.Add(overviewItems, 0, 1);
        void FitLine(FlowLayoutPanel line, int maxColumns)
        {
            int available = line.ClientSize.Width - line.Padding.Horizontal;
            if (available < 1) return;
            int tileGap = Dips(6);
            int minimumTileWidth = Dips(62);
            int columns = Math.Clamp((available + tileGap) / (minimumTileWidth + tileGap), 1, maxColumns);
            int index = 0;
            foreach (Control tile in line.Controls)
            {
                int column = index++ % columns;
                tile.Width = (column + 1) * available / columns - column * available / columns;
            }
            int rows = Math.Max(1, (line.Controls.Count + columns - 1) / columns);
            line.Height = rows * (Dips(86) + 6) + line.Padding.Vertical;
        }
        overviewItems.SizeChanged += (sender, _) => FitLine((FlowLayoutPanel)sender!, 9);
        overviewItems.ControlAdded += (sender, _) => FitLine((FlowLayoutPanel)sender!, 9);
        var abilitiesCard = OverviewCard("ABILITIES");
        overviewAbilities = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = false, WrapContents = true,
            BackColor = Surface, Padding = new(0), Margin = new(0) };
        overviewAbilities.SizeChanged += (sender, _) => FitLine((FlowLayoutPanel)sender!, 5);
        overviewAbilities.ControlAdded += (sender, _) => FitLine((FlowLayoutPanel)sender!, 5);
        abilitiesCard.Controls.Add(overviewAbilities, 0, 1);

        AddOverviewRow(root, itemsCard);
        AddOverviewRow(root, OverviewSeparator());
        AddOverviewRow(root, abilitiesCard);
        AddOverviewRow(root, OverviewSeparator());
        var links = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty };
        links.ColumnStyles.Add(new(SizeType.Percent, 100));
        var placeInfo = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true,
            WrapContents = true, BackColor = Surface, Margin = Padding.Empty };
        overviewLevelId = OverviewValue("", muted: true);
        overviewCharacter = OverviewValue("", muted: true);
        placeInfo.Controls.AddRange([overviewLevelId, overviewCharacter]);
        links.Controls.Add(placeInfo, 0, 0);
        AddOverviewRow(root, links);
        performance.Margin = new(0);
        AddOverviewRow(root, performance);

        UpdateOverview();

    }

    void StopOverview()
    {
        overviewFramePulse.Stop();
        overviewPreviousFrames = null;
        overviewPreviousAt = 0;
        overviewFrameProcessId = null;
        overviewFrameSamples.Clear();
    }

    void AddOverviewRow(TableLayoutPanel table, Control control)
    {
        int row = table.RowCount++;
        table.RowStyles.Add(new(SizeType.AutoSize));
        table.Controls.Add(control, 0, row);
    }

    Label OverviewLabel(string text) => new() { Text = text, AutoSize = true, ForeColor = Muted,
        Font = V3UiTheme.CreateFont(9f, FontStyle.Bold), Margin = new(0, 0, 0, 3) };

    Label OverviewValue(string text, bool muted = false) => new() { Text = text, AutoSize = true,
        ForeColor = muted ? Muted : Ink, Font = V3UiTheme.CreateFont(10, clean: true), Margin = new(0, 0, 10, 0) };

    Label TelemetryStat(Gizmo86.Next.OverviewTelemetryStrip parent, string title, string value)
    {
        var caption = OverviewLabel(title);
        var label = OverviewValue(value);
        label.Font = V3UiTheme.CreateFont(10, clean: true);
        parent.AddReadout(caption, label);
        return label;
    }

    Control OverviewSeparator() => new Panel { Dock = DockStyle.Top, Height = Math.Max(1, Dips(1)),
        BackColor = Color.FromArgb(45, Muted), Margin = new(0, 0, 0, Dips(8)) };

    TableLayoutPanel OverviewCard(string title)
    {
        var card = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1,
            RowCount = 2, BackColor = Surface, Padding = new(0, 0, 0, 10), Margin = new(0, 0, 0, 8) };
        card.ColumnStyles.Add(new(SizeType.Percent, 100));
        if (title.Length > 0) card.Controls.Add(new Label { Text = title, AutoSize = true, ForeColor = Muted,
            Font = V3UiTheme.CreateFont(8.5f, FontStyle.Bold, clean: true), Margin = new(0, 0, 0, 10) }, 0, 0);
        return card;
    }

    Label MiniStat(TableLayoutPanel parent, int index, string title, string value)
    {
        int row = index / 2, col = index % 2;
        while (parent.RowCount <= row) { parent.RowCount++; parent.RowStyles.Add(new(SizeType.AutoSize)); }
        var cell = new TableLayoutPanel { Anchor = AnchorStyles.Left | AnchorStyles.Right, AutoSize = true, ColumnCount = 1,
            BackColor = Surface, Margin = new(0, 0, 0, 6) };
        cell.Controls.Add(OverviewLabel(title), 0, 0);
        var label = OverviewValue(value); label.Font = V3UiTheme.CreateFont(10, FontStyle.Bold);
        cell.Controls.Add(label, 0, 1); parent.Controls.Add(cell, col, row); return label;
    }

    void AddPipMeter(TableLayoutPanel parent, int col, string name, string imageName, bool? health)
    {
        var block = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1,
            BackColor = Surface, Margin = new(0, Dips(5), 0, Dips(5)) };
        block.ColumnCount = 3;
        block.RowCount = 1;
        block.ColumnStyles.Add(new(SizeType.Absolute, Dips(82)));
        block.ColumnStyles.Add(new(SizeType.AutoSize));
        block.ColumnStyles.Add(new(SizeType.AutoSize));
        var caption = OverviewValue(name);
        caption.Anchor = AnchorStyles.Left;
        block.Controls.Add(caption, 0, 0);
        var count = OverviewValue("– / –"); count.Font = V3UiTheme.CreateFont(12, FontStyle.Bold);
        count.Anchor = AnchorStyles.Left;
        block.Controls.Add(count, 2, 0);
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Surface,
            Margin = new(0, 4, 0, 0), Padding = new(0) };
        row.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        row.Visible = true;
        row.Anchor = AnchorStyles.Left;
        row.BackgroundImage = LoadOverviewImage("bar-centre.png");
        row.BackgroundImageLayout = ImageLayout.Tile;
        row.Disposed += (_, _) => row.BackgroundImage?.Dispose();
        row.Controls.Add(MakeOverviewImage("bar-left.png", Dips(8), Dips(24)));
        for (int i = 0; i < 6; i++)
        {
            // Keep the correct resource color visible while its live amount is
            // unknown. The crossed box is reserved for a verified depleted pip.
            var pip = MakeOverviewImage(imageName, Dips(24), Dips(24));
            pip.Name = $"overview-{name.ToLowerInvariant()}-pip-{i}";
            row.Controls.Add(pip);
        }
        row.Controls.Add(MakeOverviewImage("bar-right.png", Dips(8), Dips(24)));
        row.Margin = new Padding(0, 0, Dips(10), 0);
        block.Controls.Add(row, 1, 0);
        parent.Controls.Add(block, 0, col);
        if (health == true) overviewHealth = count; else if (health == false) overviewCanteen = count;
        else
        {
            overviewOxygen = count;
            count.AccessibleDescription = "Oxygen capacity follows maximum health. Live oxygen remaining is unavailable.";
        }
    }

    PictureBox WheelSlot(Control parent, string name, float xPercent, float yPercent, string icon)
    {
        var slot = new PictureBox { Name = $"overview-slot-{name}", Size = new Size(Dips(34), Dips(34)),
            SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent,
            AccessibleName = name, AccessibleDescription = $"Item: {name}; ownership unknown." };
        slot.Location = new Point((int)(parent.ClientSize.Width * xPercent / 100f) - slot.Width / 2,
            (int)(parent.ClientSize.Height * yPercent / 100f) - slot.Height / 2);
        slot.Disposed += (_, _) => slot.Image?.Dispose();

        slot.Tag = (name, icon, (bool?)null);
        parent.Controls.Add(slot); slot.BringToFront(); return slot;
    }

    PictureBox MakeOverviewImage(string name, int width, int height,
        bool mirrorHorizontally = false, bool mirrorVertically = false)
    {
        Image image = LoadOverviewImage(name) ?? LoadOverviewImage("missing-icon.png") ?? CreateMissingIcon(width, height);
        if (mirrorHorizontally) image.RotateFlip(RotateFlipType.RotateNoneFlipX);
        if (mirrorVertically) image.RotateFlip(RotateFlipType.RotateNoneFlipY);
        var box = new PictureBox()
    { Image = image, Size = new(width, height), SizeMode = PictureBoxSizeMode.Zoom,
      BackColor = Color.Transparent, Margin = new(0) };
        box.Disposed += (_, _) => box.Image?.Dispose();
        return box;
    }

    static Bitmap CreateMissingIcon(int width, int height)
    {
        var bitmap = new Bitmap(width, height);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float edge = Math.Min(width, height) * .26f;
        using var pen = new Pen(V3UiTheme.Error, Math.Max(2, edge / 4));
        float x = width / 2f, y = height / 2f;
        graphics.DrawLine(pen, x - edge, y - edge, x + edge, y + edge);
        graphics.DrawLine(pen, x - edge, y + edge, x + edge, y - edge);
        return bitmap;
    }

    static Image? LoadOverviewImage(string fileName)
    {
        string name = fileName switch
        {
            "missing-ability.png" or "missing-icon.png" => "Gizmo86.Overview.missing-icon.png",
            "icon_inv_torch.png" => "Gizmo.Map.Inventory.Torch",
            "icon_inv_sling.png" => "Gizmo.Map.Inventory.Sling",
            "icon_inv_canteen.png" => "Gizmo.Map.Inventory.Canteen",
            "icon_inv_shield.png" => "Gizmo.Map.Inventory.Shield",
            "icon_inv_tnt.png" => "Gizmo.Map.Inventory.Tnt",
            "icon_inv_gasmask.png" => "Gizmo.Map.Inventory.GasMask",
            "icon_inv_pickaxe.png" => "Gizmo.Map.Inventory.Pickaxe",
            "icon_inv_raft.png" => "Gizmo.Map.Inventory.Raft",
            "icon_inv_downsmash.png" => "Gizmo.Map.Inventory.SmashStrike",
            "icon_inv_risingstrike.png" => "Gizmo.Map.Inventory.RisingStrike",
            "icon_inv_superrun.png" => "Gizmo.Map.Inventory.SuperRun",
            _ => $"Gizmo86.Overview.{fileName}"
        };
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream is null) return null;
        using var image = Image.FromStream(stream);
        var bitmap = new Bitmap(image);
        return bitmap;
    }

    void UpdateOverview()
    {
        if (route != "Overview" || overviewHero is null) return;
        var telemetry = telemetrySnapshot;
        uint levelCrc = telemetry?.CurrentLevelCrc ?? 0;
        UpdateOverviewBackdrop(levelCrc);
        if (overviewLevelId is not null)
            overviewLevelId.Text = levelCrc != 0 ? $"Level ID  0x{levelCrc:X8}" : "";
        if (overviewCharacter is not null)
            overviewCharacter.Text = telemetry?.ActiveCharacter is { Length: > 0 } character ? $"·  {character}" : "";
        UpdateOverviewBanner();
        if (overviewPosition is not null) overviewPosition.Text = telemetry is null ? "—" : $"{telemetry.HarryX:0.00}　{telemetry.HarryY:0.00}　{telemetry.HarryZ:0.00}";
        if (overviewHeading is not null) overviewHeading.Text = telemetry?.HeadingRadians is float heading ? $"{heading * (180d / Math.PI):0.0}°" : "—";
        if (overviewPlayerState is not null) overviewPlayerState.Text = telemetry?.PlayerStateName is { Length: > 0 } state ? state : "N/A";
        if (overviewIdols is not null) overviewIdols.Text = telemetry?.IdolCount is byte idols ? idols.ToString(CultureInfo.InvariantCulture) : "0";
        var amounts = amountsSnapshot;
        if (overviewHealth is not null) overviewHealth.Text = amounts is { IsValid: true } ? $"{amounts.HealthCurrent} / {amounts.HealthMaximum}" : "– / –";
        if (overviewCanteen is not null) overviewCanteen.Text = amounts is { IsValid: true } ? $"{amounts.CanteenCurrent} / {amounts.CanteenMaximum}" : "– / –";
        if (overviewCpu is not null) overviewCpu.Text = CpuValue(usage);
        if (overviewGpu is not null) overviewGpu.Text = GpuValue(usage);
        if (overviewMemory is not null) overviewMemory.Text = MemoryValue(usage);
        UpdateOverviewLoadout();
        UpdateOverviewPips("health", amounts is { IsValid: true } ? amounts.HealthCurrent : null, amounts is { IsValid: true } ? amounts.HealthMaximum : null);
        UpdateOverviewPips("canteen", amounts is { IsValid: true } ? amounts.CanteenCurrent : null, amounts is { IsValid: true } ? amounts.CanteenMaximum : null);
        int? oxygenCapacity = amounts is { IsValid: true } ? amounts.HealthMaximum : null;
        if (overviewOxygen is not null)
            overviewOxygen.Text = oxygenCapacity is int capacity ? $"– / {capacity}" : "– / –";
        UpdateOverviewPips("oxygen", null, oxygenCapacity);
    }

    IReadOnlyDictionary<uint, string> ReadOverviewAreaSetsByCrc()
    {
        try
        {
            MapData map = MapData.Read();
            return OverviewAreaBackdropIndex.Build(map.Nodes.Where(node => node.IsLevel).Select(node =>
                new OverviewLevelArea(node.Id, node.Crc,
                    map.AreaSetsByLevel.TryGetValue(node.Id, out string[]? sets) ? sets : Array.Empty<string>())));
        }
        catch
        {
            return new Dictionary<uint, string>();
        }
    }

    void UpdateOverviewBackdrop(uint levelCrc)
    {
        if (overviewHero is null) return;
        string? mapSet = overviewAreaSetsByCrc.TryGetValue(levelCrc, out string? resolved) ? resolved : null;
        // Menus, loading gaps, and unknown CRCs keep the last/default scenery;
        // only a resolved live level is allowed to change the backdrop.
        if (mapSet is null || string.Equals(overviewBackdropSet, mapSet, StringComparison.OrdinalIgnoreCase)) return;
        Image? replacement = LoadOverviewImage(OverviewAreaResource(mapSet));
        Image? previous = overviewHero.BackgroundImage;
        overviewHero.BackgroundImage = replacement;
        previous?.Dispose();
        overviewBackdropSet = mapSet;
    }

    void UpdateOverviewBanner()
    {
        if (overviewHero is not { } hero) return;
        var telemetry = telemetrySnapshot;
        if (processId is null || telemetry is null || telemetry.CurrentLevelCrc == 0 || wasGameLoading)
        {
            hero.UpdateReadout("", "", "", "");
            return;
        }

        string level = PcLevelNames.Resolve(telemetry.CurrentLevelCrc);
        string visitTime = overviewArrival > 0 && lastLoggedLevel != 0
            ? Stopwatch.GetElapsedTime(overviewArrival).ToString(@"hh\:mm\:ss") : "";
        hero.UpdateReadout(OverviewAreaName(overviewBackdropSet ?? "A").ToUpperInvariant(), level,
            visitTime, session.Elapsed.ToString(@"hh\:mm\:ss"));
    }

    static string OverviewAreaResource(string mapSet) => mapSet switch
    {
        "A" => "area-heart.png",
        "B" => "area-native.png",
        "C" => "area-caverns.png",
        "S" => "area-mountains.png",
        _ => "area-heart.png"
    };

    static string OverviewAreaName(string mapSet) => mapSet switch
    {
        "A" => "Heart of the Jungle",
        "B" => "Native Territory",
        "C" => "Lost Caverns",
        "S" => "Mountains",
        _ => "Unknown area"
    };

    void UpdateOverviewPips(string resource, int? current, int? maximum)
    {
        if (pageHost is null) return;
        int i = 0;
        foreach (Control control in FindControls(pageHost, $"overview-{resource}-pip-"))
        {
            bool active = current is int value && i < value;
            bool inRange = i < (maximum ?? 6);
            if (i == 0 && control.Parent is Control strip) strip.Visible = maximum is null or > 0;
            control.Visible = inRange;
            if (control.Tag is ValueTuple<int?, int?, bool, bool> state &&
                state.Item1 == current && state.Item2 == maximum && state.Item3 == active && state.Item4 == inRange)
            { i++; continue; }
            string file = current is null || maximum is null
                ? ResourcePipImage(resource)
                : active ? ResourcePipImage(resource)
                : inRange ? "box-hit.png" : ResourcePipImage(resource);
            if (control is PictureBox pip)
            {
                Image? replacement = LoadOverviewImage(file);
                var old = pip.Image; pip.Image = replacement; old?.Dispose();
                pip.Tag = (current, maximum, active, inRange);
            }
            i++;
        }
    }

    static string ResourcePipImage(string resource) => resource switch
    {
        "health" => "pip-health.png",
        "canteen" => "pip-canteen.png",
        "oxygen" => "pip-oxygen.png",
        _ => "pip-health.png"
    };

    static IEnumerable<Control> FindControls(Control root, string namePrefix)
    {
        foreach (Control child in root.Controls)
        {
            if (child.Name.StartsWith(namePrefix, StringComparison.Ordinal)) yield return child;
            foreach (Control nested in FindControls(child, namePrefix)) yield return nested;
        }
    }

    static string CpuValue(string text) => ExtractUsage(text, "CPU ");
    static string GpuValue(string text) => ExtractUsage(text, "GPU ");
    static string MemoryValue(string text) => ExtractUsage(text, "RAM ");
    static string ExtractUsage(string source, string prefix)
    {
        int start = source.IndexOf(prefix, StringComparison.Ordinal);
        if (start < 0) return "—";
        start += prefix.Length;
        int end = source.IndexOf("   ·", start, StringComparison.Ordinal);
        return (end < 0 ? source[start..] : source[start..end]).Trim();
    }

    void UpdateOverviewLoadout()
    {
        bool verified = CurrentInventorySessionAvailability == InventorySessionAvailability.Verified && processId != null;
        var owned = verified && inventorySnapshot is { Success: true, OwnedItems: { } data }
            ? new Dictionary<string, bool>(data, StringComparer.OrdinalIgnoreCase) : null;
        if (owned != null && inventoryOwnershipOverridePid == processId)
            foreach (var pair in inventoryOwnershipOverrides) owned[pair.Key] = pair.Value;

        var equipped = new Dictionary<int, OverviewEquipmentItem>();
        if (verified && inventorySnapshot is { Success: true, EquippedSlots: { } originalSlots })
        {
            foreach ((int slot, string itemId) in originalSlots)
            {
                PcLiveInventoryItem? item = PcLiveResourceAmountService.InventoryItems
                    .FirstOrDefault(candidate => string.Equals(candidate.Id, itemId, StringComparison.OrdinalIgnoreCase));
                if (item is not null) equipped[slot] = new(item.Id, item.Name, ItemIcon(item.Id));
            }
        }
        if (verified && processId is int pid)
        {
            foreach ((int slot, OverviewEquipmentItem item) in OverviewEquipmentReadback.Read(pid))
                equipped[slot] = item;
        }
        SetWheelSlot(overviewCanteenSlot, 0, equipped);
        SetWheelSlot(overviewTorchSlot, 1, equipped);
        SetWheelSlot(overviewSlingSlot, 2, equipped);
        SetWheelSlot(overviewStinkSlot, 3, equipped);
        RebuildOverviewListing(overviewItems, owned?.Select(kv => (kv.Key, kv.Value, ItemIcon(kv.Key))).ToArray(),
            PcLiveResourceAmountService.InventoryItems.Select(i => (i.Id, i.Name)));
        var moves = verified && abilitiesSnapshot is { Success: true } ? abilitiesSnapshot.UnlockedMoves : null;
        RebuildOverviewListing(overviewAbilities, moves?.Select(kv => (kv.Key, kv.Value ?? false, AbilityIcon(kv.Key))).ToArray(),
            new[] { ("heroic-dash", "Dash"), ("heroic-dive", "Heroic Dive"), ("super-sling", "Super Sling"), ("rising-strike", "Rising Strike"), ("smash-strike", "Smash Strike") }, unknownValues: moves is null ? null : moves.Where(kv => kv.Value is null).Select(kv => kv.Key).ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    void SetWheelSlot(PictureBox? slot, int wheelSlot, IReadOnlyDictionary<int, OverviewEquipmentItem> equipped)
    {
        if (slot is null) return;
        equipped.TryGetValue(wheelSlot, out var item);
        string? title = item?.Name;
        string? iconResource = item?.IconResource;
        if (slot.Tag is ValueTuple<int, string?, string?, ToolTip> previous &&
            previous.Item1 == wheelSlot && previous.Item2 == item?.Id && previous.Item3 == title) return;

        Image? replacement = null;
        if (item is not null)
        {
            if (iconResource == "Gizmo86.Inventory.MagicCrystal")
            {
                using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(iconResource);
                if (stream is not null)
                {
                    using var image = Image.FromStream(stream);
                    replacement = new Bitmap(image);
                }
            }
            replacement ??= iconResource is null ? null : LoadOverviewImage(iconResource);
            if (replacement is null)
            {
                int size = Dips(32);
                replacement = LoadOverviewImage("missing-icon.png") ?? CreateMissingIcon(size, size);
            }
            if (ShouldFlipIconVertically(item.Id))
                replacement.RotateFlip(RotateFlipType.RotateNoneFlipY);
        }
        Image? old = slot.Image;
        slot.Image = replacement;
        old?.Dispose();
        string detail = title is null
            ? $"Wheel slot {wheelSlot + 1}: no supported item slot readback."
            : $"Wheel slot {wheelSlot + 1}: {title}.";
        slot.AccessibleName = $"Wheel slot {wheelSlot + 1}";
        slot.AccessibleDescription = detail;
        ToolTip? tooltip = slot.Tag is ValueTuple<int, string?, string?, ToolTip> existing ? existing.Item4 : null;
        if (tooltip is null)
        {
            tooltip = new ToolTip();
            var ownedTooltip = tooltip;
            slot.Disposed += (_, _) => ownedTooltip.Dispose();
        }
        tooltip.SetToolTip(slot, detail);
        slot.Tag = (wheelSlot, item?.Id, title, tooltip);
        slot.Invalidate();
    }

    void RebuildOverviewListing(FlowLayoutPanel? parent, IEnumerable<(string Id, bool IsOwned, string Icon)>? known,
        IEnumerable<(string Id, string Name)> catalog, HashSet<string>? unknownValues = null)
    {
        if (parent is null) return;
        var signature = known is null ? "offline" : string.Join(",", known.Select(x => $"{x.Id}:{x.IsOwned}:{unknownValues?.Contains(x.Id)}"));
        if (parent.Tag as string == signature) return;
        parent.Tag = signature;
        parent.SuspendLayout();
        try
        {
            while (parent.Controls.Count > 0) parent.Controls[0].Dispose();
            var statuses = known?.ToDictionary(x => x.Id, x => (x.IsOwned, x.Icon), StringComparer.OrdinalIgnoreCase)
                ?? new Dictionary<string, (bool, string)>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in catalog)
            {
                bool has = statuses.TryGetValue(item.Id, out var status) && status.IsOwned;
                bool unknown = unknownValues?.Contains(item.Id) == true || !statuses.ContainsKey(item.Id);

                string icon = unknown ? (statuses.TryGetValue(item.Id, out status) ? status.Icon : parent == overviewAbilities ? AbilityIcon(item.Id) : ItemIcon(item.Id)) : status.Icon;
                var card = new TableLayoutPanel { Width = Dips(item.Id == "heroic-dive" ? 104 : 84), Height = Dips(86), ColumnCount = 1, RowCount = 2,
                    BackColor = Surface, Margin = new(0, 0, 0, 6), AccessibleName = item.Name,
                    AccessibleDescription = unknown ? $"{item.Name}: live status unknown." : has ? $"{item.Name}: unlocked." : $"{item.Name}: locked." };
                var image = MakeOverviewImage(icon, Dips(54), Dips(54),
                    mirrorVertically: ShouldFlipIconVertically(item.Id)); image.Anchor = AnchorStyles.None;
                if (!has && icon is not ("missing-ability.png" or "missing-icon.png") && image.Image is Bitmap mask)
                {
                    int shade = unknown ? 95 : 48;
                    for (int y = 0; y < mask.Height; y++)
                        for (int x = 0; x < mask.Width; x++)
                            mask.SetPixel(x, y, Color.FromArgb(mask.GetPixel(x, y).A, shade, shade, shade));
                }
                var label = new Label { Text = item.Name, AutoSize = true,
                    ForeColor = unknown ? Muted : Ink, Font = V3UiTheme.CreateFont(9.5f, clean: true),
                    TextAlign = ContentAlignment.MiddleCenter, Anchor = AnchorStyles.None, Margin = new(0) };
                card.Controls.Add(image, 0, 0); card.Controls.Add(label, 0, 1); parent.Controls.Add(card);
            }
        }
        finally { parent.ResumeLayout(true); }
    }

    static string ItemIcon(string id) => id switch
    {
        "canteen" => "icon_inv_canteen.png", "torch" => "icon_inv_torch.png", "sling" => "icon_inv_sling.png",
        "shield" => "icon_inv_shield.png", "gas-mask" => "icon_inv_gasmask.png", "raft" => "icon_inv_raft.png",
        "pickaxes" => "icon_inv_pickaxe.png", "tnt" => "icon_inv_tnt.png", "stink-bomb" => "icon-bomb.png", _ => "missing-icon.png"
    };

    static bool ShouldFlipIconVertically(string id) =>
        !id.Equals("stink-bomb", StringComparison.OrdinalIgnoreCase) &&
        !id.Equals("heroic-dive", StringComparison.OrdinalIgnoreCase);

    static string AbilityIcon(string id) => id switch
    {
        "rising-strike" => "icon_inv_risingstrike.png", "super-sling" => "icon_inv_sling.png",
        "smash-strike" => "icon_inv_downsmash.png", "heroic-dash" => "icon_inv_superrun.png", "heroic-dive" => "heroic-dive.png",
        _ => "missing-ability.png"
    };

    void SampleOverviewFrames(object? sender, EventArgs e)
    {
        long now = Stopwatch.GetTimestamp();
        if (overviewFrameProcessId != processId)
        {
            overviewFrameProcessId = processId;
            overviewPreviousFrames = null;
            overviewPreviousAt = 0;
            overviewFrameSamples.Clear();
        }
        long? count = processId is int pid && overviewFrameReader.TryRead(pid, out long frames) ? frames : null;
        if (count is long current && overviewPreviousFrames is long previous && current >= previous && overviewPreviousAt > 0)
        {
            double seconds = Stopwatch.GetElapsedTime(overviewPreviousAt, now).TotalSeconds;
            if (seconds > 0) overviewFrameSamples.Add((now, (long)Math.Round((current - previous) / seconds)));
            if (route == "Overview" && overviewFps is not null) overviewFps.Text = $"{(current - previous) / seconds:0}";
        }
        else if (route == "Overview" && overviewFps is not null) overviewFps.Text = count is null ? "—" : "…";
        overviewPreviousFrames = count;
        overviewPreviousAt = now;
        while (overviewFrameSamples.Count > 0 && Stopwatch.GetElapsedTime(overviewFrameSamples[0].At, now).TotalSeconds > 30)
            overviewFrameSamples.RemoveAt(0);
        if (route == "Overview")
        {
            overviewFpsGraph?.Invalidate();
            UpdateOverviewBanner();
        }
    }

    void PaintOverviewFps(object? sender, PaintEventArgs e)
    {
        var graph = overviewFpsGraph;
        if (graph is null) return;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int left = Dips(34), top = Dips(5), right = Math.Max(left + 1, graph.ClientSize.Width - Dips(3));
        int bottom = Math.Max(top + 1, graph.ClientSize.Height - Dips(5));
        long max = Math.Max(60, overviewFrameSamples.Count == 0 ? 60 : overviewFrameSamples.Max(p => p.Frames));
        using var grid = new Pen(Color.FromArgb(58, Muted));
        using var labelFont = V3UiTheme.CreateFont(7.5f, clean: true);
        for (int i = 0; i <= 3; i++)
        {
            float fraction = i / 3f;
            int y = bottom - (int)Math.Round((bottom - top) * fraction);
            e.Graphics.DrawLine(grid, left, y, right, y);
            string tick = ((long)Math.Round(max * fraction)).ToString(CultureInfo.InvariantCulture);
            TextRenderer.DrawText(e.Graphics, tick, labelFont,
                new Rectangle(0, y - Dips(7), left - Dips(4), Dips(14)), Muted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
        for (int seconds = 0; seconds <= 30; seconds += 10)
        {
            int x = right - (int)Math.Round((right - left) * seconds / 30d);
            e.Graphics.DrawLine(grid, x, top, x, bottom);
        }
        if (overviewFrameSamples.Count < 2) return;
        using var line = new Pen(Accent, 2);
        using var markerBrush = new SolidBrush(Accent);
        var points = overviewFrameSamples.Select(sample => new PointF(
            left + (float)((right - left) * Math.Clamp(1 - Stopwatch.GetElapsedTime(sample.At, Stopwatch.GetTimestamp()).TotalSeconds / 30, 0, 1)),
            bottom - (float)((bottom - top) * Math.Clamp(sample.Frames / (double)max, 0, 1)))).ToArray();
        if (points.Length > 1) e.Graphics.DrawLines(line, points);
        foreach (PointF point in points)
            e.Graphics.FillEllipse(markerBrush, point.X - Dips(2), point.Y - Dips(2), Dips(4), Dips(4));
    }
}
 
sealed class OverviewBanner : Control
{
    (string Area, string Level, string Visit, string Total) readout = ("", "", "", "");
    // The bundled file is Jost Medium. Use its medium face directly instead of
    // asking GDI to synthesize a heavier bold face for the live banner.
    readonly Font captionFont = V3UiTheme.CreateFont(10);
    readonly Font valueFont = V3UiTheme.CreateFont(23);
    readonly Font compactTitleFont = V3UiTheme.CreateFont(17);

    public OverviewBanner()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        AccessibleName = "Current level banner";
    }

    public void UpdateReadout(string area, string level, string visit, string total)
    {
        var next = (area, level, visit, total);
        if (readout == next) return;
        readout = next;
        AccessibleDescription = level.Length == 0 ? "" : $"{level}, {area}. Time in level {visit}. Total time {total}.";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (readout.Level.Length == 0) return;
        int pad = V3UiTheme.Dips(this, 20);
        int y = V3UiTheme.Dips(this, 24);
        int innerWidth = Math.Max(3, Width - 2 * pad);
        int nameWidth = innerWidth * 54 / 100;
        int timingWidth = (innerWidth - nameWidth) / 2;
        int valueTop = y + V3UiTheme.Dips(this, 24);
        const TextFormatFlags textFlags = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;
        DrawColumn(readout.Area, readout.Level, pad, nameWidth, true);
        DrawColumn("TIME IN LEVEL", readout.Visit, pad + nameWidth, timingWidth, false);
        DrawColumn("TOTAL PLAY TIME", readout.Total, pad + nameWidth + timingWidth, timingWidth, false);

        void DrawColumn(string caption, string value, int x, int width, bool isLevel)
        {
            var labelBounds = new Rectangle(x, y, Math.Max(1, width), V3UiTheme.Dips(this, 24));
            TextRenderer.DrawText(e.Graphics, caption, captionFont, labelBounds, V3UiTheme.Accent,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            var valueBounds = new Rectangle(x, valueTop, Math.Max(1, width - V3UiTheme.Dips(this, 10)),
                Math.Max(1, Height - valueTop - pad));
            Font font = isLevel && TextRenderer.MeasureText(e.Graphics, value, valueFont, valueBounds.Size, textFlags).Height > valueBounds.Height
                ? compactTitleFont : valueFont;
            TextRenderer.DrawText(e.Graphics, value, font, valueBounds, V3UiTheme.Text, textFlags);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            captionFont.Dispose();
            valueFont.Dispose();
            compactTitleFont.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var area = ClientRectangle;
        if (area.Width < 1 || area.Height < 1) return;
        using var surface = new SolidBrush(BackColor);
        e.Graphics.FillRectangle(surface, area);
        if (BackgroundImage is not { } image) return;

        float scale = Math.Max((float)area.Width / image.Width, (float)area.Height / image.Height);
        float w = area.Width / scale, h = area.Height / scale;
        var source = new RectangleF((image.Width - w) / 2, (image.Height - h) / 2, w, h);
        e.Graphics.DrawImage(image, (RectangleF)area, source, GraphicsUnit.Pixel);
        using (var horizontal = new System.Drawing.Drawing2D.LinearGradientBrush(
            new Point(0, 0), new Point(area.Width, 0),
            Color.FromArgb(222, 20, 24, 29), Color.FromArgb(156, 22, 26, 31)))
        {
            horizontal.InterpolationColors = new System.Drawing.Drawing2D.ColorBlend
            {
                Positions = [0f, .46f, 1f],
                Colors = [Color.FromArgb(222, 20, 24, 29), Color.FromArgb(136, 22, 24, 27), Color.FromArgb(203, 22, 24, 27)]
            };
            e.Graphics.FillRectangle(horizontal, area);
        }
        using var fade = new System.Drawing.Drawing2D.LinearGradientBrush(
            new Point(0, 0), new Point(0, area.Height), Color.Transparent, BackColor);
        fade.InterpolationColors = new System.Drawing.Drawing2D.ColorBlend
        {
            Positions = [0f, .52f, .72f, 1f],
            Colors = [Color.Transparent, Color.Transparent, Color.FromArgb(170, BackColor), BackColor]
        };
        e.Graphics.FillRectangle(fade, area);
    }
}
