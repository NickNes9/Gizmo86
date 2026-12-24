using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop.ViewModels;
using Gizmo86.Next;

sealed partial class Workspace
{
    void AddModdedOwnership(TableLayoutPanel grid, string name, FlowLayoutPanel controls, Action? activateItem = null, string iconFile = "missing-icon.png")
    {
        var row = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, RowCount = 1,
            MinimumSize = new Size(0, Dips(52)), BackColor = Surface, Margin = new Padding(Dips(3)) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Dips(48)));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        controls.Anchor = AnchorStyles.Left;
        controls.Margin = Padding.Empty;
        foreach (Control child in controls.Controls) child.Margin = new Padding(0, 0, Dips(4), 0);
        controls.Dock = DockStyle.None;
        controls.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        controls.MaximumSize = new Size(Dips(110), 0);
        int controlsWidth = Math.Max(Dips(1), controls.GetPreferredSize(Size.Empty).Width);
        var controlsHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(controlsWidth, Dips(52)),
            Margin = Padding.Empty,
            BackColor = Surface
        };
        controlsHost.Controls.Add(controls);
        void CenterControls()
        {
            if (controls.IsDisposed || controlsHost.IsDisposed) return;
            controls.Location = new Point(0, Math.Max(0, (controlsHost.ClientSize.Height - controls.Height) / 2));
        }
        controlsHost.SizeChanged += (_, _) => CenterControls();
        controls.SizeChanged += (_, _) => CenterControls();
        row.Controls.Add(controlsHost, 0, 0);
        var icon = MakeOverviewImage(iconFile, Dips(42), Dips(42),
            mirrorVertically: iconFile is "missing-icon.png" or "icon_inv_pogostilt.png");
        icon.Anchor = AnchorStyles.None;
        icon.AccessibleName = name == "PogoStilt" ? "PogoStilt" : $"{name} icon";
        if (activateItem is not null)
        {
            row.Cursor = icon.Cursor = Cursors.Hand;
            icon.Click += (_, _) => activateItem();
        }
        row.Controls.Add(icon, 1, 0);
        var label = new Label { Text = name, ForeColor = Ink, AutoSize = false, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Margin = Padding.Empty, AccessibleName = name };
        if (activateItem is not null)
        {
            label.Cursor = Cursors.Hand;
            label.Click += (_, _) => activateItem();
            row.Click += (_, _) => activateItem();
        }
        row.Controls.Add(label, 2, 0);
        InventorySectionsLayout.AddItemCard(grid, row);
    }

    static Bitmap CreateInventoryItemIcon(string name, bool flipVertically)
    {
        using Image source = LoadOverviewImage(name) ??
            LoadOverviewImage("missing-icon.png") ?? CreateMissingIcon(54, 54);
        var bitmap = new Bitmap(source);
        if (flipVertically) bitmap.RotateFlip(RotateFlipType.RotateNoneFlipY);
        return bitmap;
    }

    bool changingCheats;
    long inventoryMutationGeneration;
    Action? displayCheats;
    Action? displayPogo;
    Action? displayInventoryOwnership;
    Action? displayAbilityActions;
    readonly record struct ResourceEditContext(int ProcessId, string Executable, string? ProfileId, uint Level, int Visit);

    ResourceEditContext? CurrentResourceEditContext() =>
        processId is int pid && !preparingLaunch && !mapFrontEnd && !wasGameLoading &&
        telemetrySnapshot is { CurrentLevelCrc: not 0 } snapshot
            ? new(pid, PitfallExecutablePath, activeProfile?.Id, snapshot.CurrentLevelCrc, visit)
            : null;

    void OpenCheats(TableLayoutPanel table)
    {
        var page = table;
        table = CreateV3SectionContent();
        AddV3Section(page, "", table);
        var cardColumns = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = Padding.Empty,
            BackColor = V3UiTheme.Surface, AccessibleName = "Gameplay settings cards"
        };
        cardColumns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        cardColumns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var leftCards = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2, RowCount = 0, Margin = new Padding(0, 0, Dips(8), 0),
            BackColor = V3UiTheme.Surface
        };
        leftCards.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        leftCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var rightCards = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2, RowCount = 0, Margin = new Padding(Dips(8), 0, 0, 0),
            BackColor = V3UiTheme.Surface
        };
        rightCards.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rightCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cardColumns.Controls.Add(leftCards, 0, 0);
        cardColumns.Controls.Add(rightCards, 1, 0);
        page.Controls.Add(cardColumns, 0, page.RowCount++);
        page.SetColumnSpan(cardColumns, 2);

        var hp = Number(0, 10, "Current health");
        var maxHp = Number(1, 10, "Maximum health");
        var water = Number(0, 10, "Current canteen");
        var maxWater = Number(1, 10, "Maximum canteen");
        var idols = Number(0, 255, "Idols");
        var amountsGrid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 3, Margin = Padding.Empty };
        amountsGrid.ColumnStyles.Add(new(SizeType.Percent, 50));
        amountsGrid.ColumnStyles.Add(new(SizeType.Percent, 50));
        AddAmount(hp, 0, 0);
        AddAmount(maxHp, 1, 0);
        AddAmount(water, 0, 1);
        AddAmount(maxWater, 1, 1);
        AddAmount(idols, 0, 2);
        table.Controls.Add(amountsGrid, 0, table.RowCount++);
        table.SetColumnSpan(amountsGrid, 2);
        void AddAmount(CenteredNumberControl input, int column, int row)
        {
            var field = CreateV3SectionContent();
            field.ColumnStyles[0].SizeType = SizeType.Absolute;
            field.ColumnStyles[0].Width = Dips(132);
            AddV3Field(field, input.AccessibleName ?? "", input);
            amountsGrid.Controls.Add(field, column, row);
        }
        CenteredNumberControl[] inputs = [hp, maxHp, water, maxWater, idols];
        var changed = new HashSet<CenteredNumberControl>();
        bool filling = false;
        bool applyingEdits = false;
        ResourceEditContext? editContext = CurrentResourceEditContext();
        var editDebounce = new System.Windows.Forms.Timer { Interval = 450 };
        editDebounce.Tick += async (_, _) =>
        {
            editDebounce.Stop();
            if (applyingEdits || changed.Count == 0) return;
            var queuedContext = editContext;
            if (queuedContext is null || queuedContext != CurrentResourceEditContext())
            {
                ResetEditsForSession();
                displayCheats?.Invoke();
                Set("Edit status", "Pitfall changed levels or sessions. Enter the values again.");
                return;
            }
            applyingEdits = true;
            try { await RunCheatAsync((pid, path) => ApplyValuesAsync(pid, path, queuedContext.Value), "Apply resource edits"); }
            finally { applyingEdits = false; }
        };
        foreach (var input in inputs) input.ValueChanged += (_, _) =>
        {
            if (filling || changingCheats || CurrentResourceEditContext() is null) return;
            ResetEditsForSession();
            changed.Add(input);
            editDebounce.Stop();
            editDebounce.Start();
        };
        async Task<string> ApplyValuesAsync(int pid, string path, ResourceEditContext expected)
        {
            ResetEditsForSession();
            const string stale = "Pitfall changed levels or sessions. Enter the values again.";
            bool IsCurrent() => !table.IsDisposed && expected.ProcessId == pid &&
                string.Equals(expected.Executable, path, StringComparison.OrdinalIgnoreCase) &&
                expected == CurrentResourceEditContext();
            if (!IsCurrent()) return stale;
            var requested = changed.ToHashSet();
            if (requested.Count == 0) return "Make an edit first.";
            var entered = inputs.ToDictionary(input => input, input => (int)input.Value);
            var messages = new List<string>();
            if (requested.Any(input => input != idols))
            {
                var live = await PcLiveResourceAmountService.ReadAsync(pid, path);
                if (!IsCurrent()) return stale;
                if (live.Amounts is not { } latest) return live.Message;
                int healthMaximum = Read(maxHp, latest.HealthMaximum);
                int canteenMaximum = Read(maxWater, latest.CanteenMaximum);
                // Lowering just the cap can also lower the live current amount.
                // Explicit current edits are validated so typos remain visible.
                int healthCurrent = requested.Contains(hp) ? entered[hp] :
                    Math.Min(latest.HealthCurrent, healthMaximum);
                int canteenCurrent = requested.Contains(water) ? entered[water] :
                    Math.Min(latest.CanteenCurrent, canteenMaximum);
                var edits = new PcLiveResourceAmounts(healthCurrent, healthMaximum,
                    canteenCurrent, canteenMaximum);
                if (healthCurrent > healthMaximum) return "Current health exceeds maximum health.";
                if (canteenCurrent > canteenMaximum) return "Current canteen exceeds maximum canteen.";
                if (!edits.IsValid) return "The selected amounts are outside the supported range.";
                var result = await PcLiveResourceAmountService.ApplyAsync(pid, path, ShimSource, edits);
                messages.Add(result.Message);
                if (!IsCurrent()) return result.Message;
                if (result.Success)
                {
                    foreach (var input in requested.Where(input => input != idols))
                        if (input.Value == entered[input]) changed.Remove(input);
                }
                if (!result.Success) return result.Message;
            }
            if (requested.Contains(idols))
            {
                if (!IsCurrent()) return stale;
                var result = await PcLiveResourceAmountService.SetIdolCountAsync(pid, path, (byte)entered[idols]);
                messages.Add(result.Message);
                if (result.Success && idols.Value == entered[idols]) changed.Remove(idols);
            }
            return string.Join(" ", messages);
            int Read(CenteredNumberControl input, int current) => requested.Contains(input) ? entered[input] : current;
        }
        var heal = ButtonFor("Heal to full", () => _ = RunCheatAsync(async (pid, path) =>
        {
            var expected = CurrentResourceEditContext();
            if (expected is null || expected.Value.ProcessId != pid)
                return "Load into gameplay before healing.";
            var live = await PcLiveResourceAmountService.ReadAsync(pid, path);
            if (table.IsDisposed || expected != CurrentResourceEditContext())
                return "Pitfall changed levels or sessions. Try again after loading.";
            if (live.Amounts is not { } amounts) return live.Message;
            if (amounts.HealthCurrent == amounts.HealthMaximum) return "Health is already full.";
            return (await PcLiveResourceAmountService.ApplyAsync(pid, path, ShimSource,
                amounts with { HealthCurrent = amounts.HealthMaximum })).Message;
        }, "Heal to full"), Dips(125));
        var playerTable = CreateV3SectionContent();
        AddV3Section(leftCards, "Player and gameplay", playerTable, showBottomRule: false);
        Action refreshInvincibility = AddPlayerControls(playerTable);
        Action refreshInfiniteJump = AddInfiniteJumpControl(playerTable);
        Action refreshInfiniteOxygen = AddInfiniteOxygenControl(playerTable);

        var combatTable = CreateV3SectionContent();
        AddV3Section(rightCards, "Gameplay toggles and combat", combatTable, showBottomRule: false);
        combatTable.Controls.Add(heal, 0, combatTable.RowCount++);
        combatTable.SetColumnSpan(heal, 2);

        var messageTable = CreateV3SectionContent();
        AddV3Section(rightCards, "Custom message", messageTable);
        AddMessageInput(messageTable);
        var killAll = ButtonFor("Kill all enemies", () =>
        {
            uint levelCrc = telemetrySnapshot?.CurrentLevelCrc ?? 0;
            if (processId is null || levelCrc == 0)
            {
                Set("Edit status", "Load into gameplay before using this action.");
                return;
            }
            Guid expectedRun = runId;
            Guid commandId = Guid.NewGuid();
            int? expectedVisit = visit > 0 ? visit : null;
            _ = RunCheatAsync((pid, path) => PcLaunchCheatService.RequestKillAllEnemiesAsync(
                pid, path, levelCrc, affected => QueueKillAllCommandObservation(
                    expectedRun, commandId, levelCrc, expectedVisit, affected)), "Kill all enemies");
        }, Dips(170));
        killAll.AccessibleName = "Defeat recognized non-boss combat enemies in the current level";
        int combatRow = combatTable.RowCount++;
        combatTable.Controls.Add(killAll, 0, combatRow);
        combatTable.SetColumnSpan(killAll, 2);

        displayCheats = () =>
        {
            ResetEditsForSession();
            refreshInvincibility();
            refreshInfiniteJump();
            refreshInfiniteOxygen();

            filling = true;
            try
            {
                if (amountsSnapshot is { } amount)
                {
                    SetValue(hp, amount.HealthCurrent);
                    SetValue(maxHp, amount.HealthMaximum);
                    SetValue(water, amount.CanteenCurrent);
                    SetValue(maxWater, amount.CanteenMaximum);
                }
                if (telemetrySnapshot?.IdolCount is byte count) SetValue(idols, count);
                bool readyForEdit = !changingCheats && editContext is not null;
                foreach (var input in inputs)
                    input.Enabled = readyForEdit && (input == idols ? telemetrySnapshot?.IdolCount is not null : amountsSnapshot is not null);
                heal.Enabled = readyForEdit && amountsSnapshot is not null;
                killAll.Enabled = !changingCheats && processId is not null &&
                    (telemetrySnapshot?.CurrentLevelCrc ?? 0) != 0;
            }
            finally { filling = false; }
        };
        table.Disposed += (_, _) =>
        {
            displayCheats = null;
            editDebounce.Stop();
            editDebounce.Dispose();
        };
        displayCheats();

        void ResetEditsForSession()
        {
            ResourceEditContext? current = CurrentResourceEditContext();
            if (editContext == current) return;
            editDebounce.Stop();
            changed.Clear();
            editContext = current;
        }

        CenteredNumberControl Number(int minimum, int maximum, string label)
        {
            var input = new CenteredNumberControl { Minimum = minimum, Maximum = maximum, Width = Dips(112),
                AccessibleName = label };
            return input;
        }
        void SetValue(CenteredNumberControl input, int value)
        {
            if (!changingCheats && !changed.Contains(input) && !input.ContainsFocus)
                input.Value = Math.Clamp(value, (int)input.Minimum, (int)input.Maximum);
        }
    }

    void SetInventoryStatus(Label label, string detail)
    {
        label.AccessibleDescription = detail;
        launchStatusToolTip.SetToolTip(label, detail);
        string compact = detail switch
        {
            // Normal ownership is already represented by the checkbox.
            "Active" or "Inactive" or "Not owned." or "Not owned" or "Owned" => "",
            "In flight" => "In flight",
            "Not owned." or "Not owned" or "Owned · not owned" => "Not owned",
            "Stand on the ground to mount." => "Owned · ready",
            "Aiming · waiting for Pitfall to release the projectile" => "Aiming",
            "Inventory change failed. Load into gameplay and try again." or "Action failed · see helper log" => "Action failed",
            "Selected · aim and throw with Pitfall's item controls" => "Equipped",
            _ when detail.StartsWith("Assigned to wheel slot ", StringComparison.Ordinal) =>
                "Wheel slot " + detail["Assigned to wheel slot ".Length..],
            _ when detail.StartsWith("Wheel slot ", StringComparison.Ordinal) => detail,
            _ when detail.StartsWith("Boost ", StringComparison.Ordinal) => detail,
            _ when detail.StartsWith("Owned · open ", StringComparison.Ordinal) ||
                   detail.StartsWith("Owned · assign ", StringComparison.Ordinal) => "Owned · no slot",
            _ when detail.StartsWith("Dismounted.", StringComparison.Ordinal) => "Owned",
            _ when detail.Contains("· not owned", StringComparison.OrdinalIgnoreCase) => "",
            _ when detail.StartsWith("Launch Pitfall", StringComparison.Ordinal) ||
                   detail.StartsWith("PogoStilt needs", StringComparison.Ordinal) => "Unavailable",
            // The ownership control beside this status already displays Unknown.
            // Keep the full reason available to accessibility and hover users, but
            // do not repeat a long session-mismatch paragraph for every custom item.
            _ when detail.StartsWith("Unknown ·", StringComparison.Ordinal) => "",
            _ when detail.StartsWith("Pitfall is not running from the selected game folder", StringComparison.Ordinal) => "",
            _ when detail.StartsWith("Checking whether the Pitfall session", StringComparison.Ordinal) => "",
            _ when detail.StartsWith("Projectile unavailable", StringComparison.Ordinal) => "Unavailable",
            _ when detail.Contains("pending", StringComparison.OrdinalIgnoreCase) ||
                   detail.StartsWith("Waiting", StringComparison.Ordinal) => "Pending",
            _ when detail.Contains("unavailable", StringComparison.OrdinalIgnoreCase) => "Unavailable",
            _ when detail.Contains("failed", StringComparison.OrdinalIgnoreCase) => "Action failed",
            _ when detail.StartsWith("Owned", StringComparison.Ordinal) => "Owned",
            _ when detail.StartsWith("UseText", StringComparison.Ordinal) => "Not owned",
            _ => detail
        };
        if (label.Text != compact) label.Text = compact;
    }

    void AddInventoryActions(TableLayoutPanel table, bool inventory, TableLayoutPanel? moddedSection = null)
    {
        if (inventory)
        {
            var catalog = PcLiveResourceAmountService.InventoryItems;
            // Program.cs adds the source-mapped item rows before this method is called.
            // Move their presentation into two provenance groups; ownership still comes
            // from the same live inventory snapshot and native grant/remove service.
            foreach (var item in catalog)
            {
                if (!values.TryGetValue(item.Name, out var status)) continue;
                int oldRow = table.GetRow(status);
                Control? name = table.GetControlFromPosition(0, oldRow);
                if (name is not null) table.Controls.Remove(name);
                table.Controls.Remove(status);
            }

            // Replace the source-mapped status placeholders with one grouped
            // ownership view, preserving the original/modded divider.
            table.RowCount = 0;
            while (table.RowStyles.Count > table.RowCount)
                table.RowStyles.RemoveAt(table.RowStyles.Count - 1);

            var originalGroup = InventorySectionsLayout.CreateItemGrid("Original items", Surface, Ink,
                V3UiTheme.CreateFont(10f, FontStyle.Bold));
            var customGroup = InventorySectionsLayout.CreateItemGrid("", Surface, Ink,
                V3UiTheme.CreateFont(10f, FontStyle.Bold));
            ArgumentNullException.ThrowIfNull(moddedSection);
            var chooser = new ItemPickerIconButton { Size = new Size(Dips(46), Dips(46)), Cursor = Cursors.Hand };
            chooser.Height = Dips(46);
            chooser.Padding = Padding.Empty;
            chooser.AccessibleName = "Item chooser progression";
            var chooserTip = V3UiTheme.CreateToolTip();
            int? confirmedPid = null;
            bool unlocked = false;
            bool applying = false;

            Bitmap DrawWheel(bool outline)
            {
                int size = Dips(38);
                var image = new Bitmap(size, size);
                using var graphics = Graphics.FromImage(image);
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.ScaleTransform(size / 38f, size / 38f);
                using var stroke = new Pen(Accent, 1.5f);
                using var fill = new SolidBrush(Muted);
                foreach (Point center in new Point[] { new(19, 9), new(29, 19), new(19, 29), new(9, 19) })
                {
                    Point[] diamond = [new(center.X, center.Y - 6), new(center.X + 6, center.Y),
                        new(center.X, center.Y + 6), new(center.X - 6, center.Y)];
                    if (outline) graphics.DrawPolygon(stroke, diamond);
                    else graphics.FillPolygon(fill, diamond);
                }
                return image;
            }

            var silhouette = DrawWheel(false);
            var outline = DrawWheel(true);
            chooser.Disposed += (_, _) => { chooserTip.Dispose(); silhouette.Dispose(); outline.Dispose(); };

            void RefreshChooser()
            {
                bool verified = CurrentInventorySessionAvailability == InventorySessionAvailability.Verified;
                if (!verified || processId != confirmedPid) unlocked = false;
                chooser.Enabled = verified && !applying && !changingCheats && !preparingLaunch;
                chooser.Image = unlocked ? outline : silhouette;
                string action = unlocked ? "Restore item chooser progression" : "Unlock item chooser slots";
                chooser.AccessibleDescription = action;
                if (chooserTip.GetToolTip(chooser) != action) chooserTip.SetToolTip(chooser, action);
            }

            chooser.Click += async (_, _) =>
            {
                if (!chooser.Enabled || processId is not int expectedPid) return;
                bool requested = !unlocked;
                applying = true;
                RefreshChooser();
                try
                {
                    await RunCheatAsync(async (pid, path) =>
                    {
                        if (pid != expectedPid) throw new InvalidOperationException("Pitfall changed sessions.");
                        var result = await PcLiveInventoryGrantService.SetItemSelectorAsync(pid, path, ShimSource, requested);
                        // APPLIED verifies the requested mode. Restoring automatic
                        // progression can leave the selector unlocked at five items.
                        if (result.Success && result.State?.ItemSelectorUnlocked is bool)
                        {
                            confirmedPid = pid;
                            unlocked = requested;
                        }
                        return result.Message;
                    }, requested ? "Unlock item chooser" : "Restore item chooser progression");
                }
                finally
                {
                    applying = false;
                    if (!chooser.IsDisposed) RefreshChooser();
                }
            };
            int chooserRow = table.RowCount++;
            var pickerRow = new FlowLayoutPanel
            {
                AutoSize = true, WrapContents = false, BackColor = Surface, Margin = Padding.Empty
            };
            pickerRow.Controls.Add(chooser);
            pickerRow.Controls.Add(new Label { Text = "Item Picker", AutoSize = false,
                Width = Dips(110), Height = chooser.Height, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Ink, Margin = Padding.Empty });
            table.Controls.Add(pickerRow, 0, chooserRow);
            table.SetColumnSpan(pickerRow, 2);
            RefreshChooser();
            int groupRow = table.RowCount++;
            table.Controls.Add(originalGroup, 0, groupRow);
            table.SetColumnSpan(originalGroup, 2);
            moddedSection.Controls.Add(customGroup, 0, 0);
            moddedSection.SetColumnSpan(customGroup, 2);

            var ownershipRefresh = new List<Action> { RefreshChooser };
            var equippedItemIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in catalog)
            {
                var section = InventorySectionsLayout.IsCustomItem(item.Id, item.IsCandidate) ? customGroup : originalGroup;
                var ownedBox = new V3CheckBox { AutoSize = false, Width = Dips(42), Height = Dips(36),
                    TextAlign = ContentAlignment.MiddleLeft, Padding = new(Dips(12), 0, 0, 0),
                    AutoCheck = false, ThreeState = true, ForeColor = Ink, BackColor = Surface,
                    Cursor = Cursors.Hand, TickOnly = true,
                    AccessibleName = $"{item.Name} ownership" };
                ownedBox.Dock = DockStyle.Fill;
                ownedBox.Visible = true;
                var ownershipStatus = new Label
                {
                    Dock = DockStyle.Fill,
                    ForeColor = Muted,
                    BackColor = Surface,
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true,
                    Margin = new(Dips(5), 0, 0, 0),
                    AccessibleName = $"{item.Name} ownership"
                };
                var itemCard = new TableLayoutPanel
                {
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    ColumnCount = 3,
                    RowCount = 1,
                    MinimumSize = new(Dips(210), Dips(62)),
                    Margin = new(Dips(3)),
                    Padding = new(Dips(5)),
                    BackColor = Surface,
                    CellBorderStyle = TableLayoutPanelCellBorderStyle.None,
                    AccessibleName = $"{item.Name} inventory item"
                };
                itemCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Dips(42)));
                itemCard.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Dips(58)));
                itemCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                var stateCell = new Panel { Dock = DockStyle.Fill, Margin = new(0), BackColor = Surface };
                stateCell.Controls.Add(ownershipStatus);
                stateCell.Controls.Add(ownedBox);
                string itemIcon = ItemIcon(item.Id);
                bool flipVertically = ShouldFlipIconVertically(item.Id);
                var icon = MakeOverviewImage(itemIcon, Dips(54), Dips(54), mirrorVertically: flipVertically);
                icon.Anchor = AnchorStyles.None;
                icon.Margin = new(Dips(2));
                var iconHost = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Margin = Padding.Empty,
                    Cursor = Cursors.Hand,
                    AccessibleName = $"{item.Name} item icon" };
                void CenterIcon() => icon.Location = new Point(Math.Max(0, (iconHost.ClientSize.Width - icon.Width) / 2),
                    Math.Max(0, (iconHost.ClientSize.Height - icon.Height) / 2));
                iconHost.SizeChanged += (_, _) => CenterIcon();
                CenterIcon();
                iconHost.Controls.Add(icon);
                void UpdateItemIcon(bool? isOwned, bool isEquipped)
                {
                    bool placeholder = itemIcon is "missing-icon.png" or "missing-ability.png";
                    if (icon.Tag is ValueTuple<bool?, bool> oldState && oldState.Item1 == isOwned && oldState.Item2 == isEquipped)
                        return;
                    if (!placeholder)
                    {
                        Image replacement = CreateInventoryItemIcon(itemIcon, flipVertically);
                        Image? previous = icon.Image;
                        icon.Image = replacement;
                        previous?.Dispose();
                    }
                    icon.Tag = (isOwned, isEquipped);
                    icon.AccessibleDescription = isOwned switch
                    {
                        true when isEquipped => "Owned and equipped in Pitfall.",
                        true => "Owned.",
                        false => "Not owned. The item icon remains visible.",
                        _ => "Ownership is unknown. The item icon remains visible."
                    };
                }
                var name = new Label
                {
                    Text = item.Name,
                    Dock = DockStyle.Fill,
                    ForeColor = Ink,
                    BackColor = Surface,
                    Cursor = Cursors.Hand,
                    Font = V3UiTheme.CreateFont(10f),
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true,
                    AccessibleName = item.Name
                };
                itemCard.Controls.Add(stateCell, 0, 0);
                itemCard.Controls.Add(iconHost, 1, 0);
                itemCard.Controls.Add(name, 2, 0);
                InventorySectionsLayout.AddItemCard(section, itemCard);

                bool? Ownership()
                {
                    if (CurrentInventorySessionAvailability != InventorySessionAvailability.Verified) return null;
                    if (processId is int pid && inventoryOwnershipOverridePid == pid &&
                        inventoryOwnershipOverrides.TryGetValue(item.Id, out bool requestedOwned))
                        return requestedOwned;
                    return processId is not null && inventorySnapshot is { Success: true, OwnedItems: { } items } &&
                        items.TryGetValue(item.Id, out bool owned) ? owned : null;
                }

                bool StinkBombRemovalIsPending(bool? requestedOwnership)
                {
                    return item.Id.Equals("stink-bomb", StringComparison.OrdinalIgnoreCase) &&
                        requestedOwnership == false && inventorySnapshot is
                            { Success: true, OwnedItems: { } observedItems } &&
                        observedItems.TryGetValue(item.Id, out bool observedOwned) && observedOwned;
                }

                ownershipRefresh.Add(() =>
                {
                    InventorySessionAvailability availability = CurrentInventorySessionAvailability;
                    bool? owned = Ownership();
                    bool stinkRemovalPending = StinkBombRemovalIsPending(owned);
                    UpdateItemIcon(owned, equippedItemIds.Contains(item.Id));
                    ownedBox.CheckState = owned switch
                    {
                        true => CheckState.Checked,
                        false => CheckState.Unchecked,
                        // Keep unknown ownership visually empty; the accessible description explains why.
                        _ => CheckState.Unchecked
                    };
                    string ownershipText = stinkRemovalPending ? "Not owned" :
                        InventorySessionPresentation.OwnershipText(availability, owned);
                    ownedBox.Text = string.Empty;
                    ownedBox.BackColor = Surface;
                    ownedBox.ForeColor = availability == InventorySessionAvailability.Verified
                        ? Ink : Muted;
                    ownedBox.AccessibleDescription = availability != InventorySessionAvailability.Verified
                        ? $"{item.Name} ownership is unknown. {InventorySessionPresentation.UnavailableMessage(availability)}"
                        : stinkRemovalPending
                        ? "Stink Bomb is disabled in Gizmo. Pitfall may briefly re-add its hidden inventory row; the helper clears it on its next safe poll."
                        : "Changes live ownership through Pitfall's native inventory routine.";
                    bool canEdit = InventorySessionPresentation.CanEdit(availability, true,
                        changingCheats, preparingLaunch);
                    ownershipStatus.Text = ownedBox.Text;
                    ownershipStatus.BackColor = Surface;
                    ownershipStatus.ForeColor = owned == true ? V3UiTheme.Good :
                        availability == InventorySessionAvailability.Verified ? Ink : Muted;
                    ownershipStatus.AccessibleDescription = ownedBox.AccessibleDescription;
                    ownershipStatus.Visible = false;
                    ownedBox.Visible = true;
                    ownedBox.Enabled = canEdit;
                });
                void ToggleOwnership()
                {
                    if (changingCheats || preparingLaunch ||
                        CurrentInventorySessionAvailability != InventorySessionAvailability.Verified) return;
                    bool? displayedOwnership = Ownership();
                    _ = RunCheatAsync(async (pid, path) =>
                    {
                        // Read the clicked item when its background snapshot is absent.
                        // A different unreadable row must not block this request.
                        bool? current = displayedOwnership;
                        if (current is null)
                        {
                            var readback = await PcLiveResourceAmountService.ReadInventoryAsync(pid, path);
                            if (readback.Success && readback.OwnedItems?.TryGetValue(item.Id, out bool observed) == true)
                                current = observed;
                            else
                                throw new InvalidOperationException($"{item.Name}: {readback.Message}");
                        }
                        bool owned = current.Value;
                        // Invalidate any background inventory sample started before
                        // this native Add/Remove request. Otherwise a stale "Owned"
                        // read can repaint the checkbox after Pitfall confirmed removal.
                        Interlocked.Increment(ref inventoryMutationGeneration);
                        PcLiveInventoryGrantResult result;
                        try
                        {
                            result = await PcLiveInventoryGrantService.ApplyAsync(
                                pid, path, ShimSource, item.Id, !owned);
                        }
                        finally
                        {
                            // Also invalidate reads that began while the game-thread
                            // mutation was still in progress. Those may otherwise land
                            // after changingCheats is cleared and restore stale state.
                            Interlocked.Increment(ref inventoryMutationGeneration);
                        }
                        if (!result.Success) throw new InvalidOperationException(result.Message);
                        if (result.State is { } state)
                        {
                            inventoryOwnershipOverridePid = pid;
                            inventoryOwnershipOverrides[item.Id] = state.Owned;
                            inventoryOwnershipOverrideAt[item.Id] = DateTimeOffset.UtcNow;
                            inventoryOwnershipMismatchLogged.Remove(item.Id);
                            if (inventorySnapshot is
                                { Success: true, OwnedItems: { } currentItems } currentSnapshot)
                            {
                                var updatedItems = currentItems.ToDictionary(pair => pair.Key, pair => pair.Value,
                                    StringComparer.OrdinalIgnoreCase);
                                updatedItems[item.Id] = state.Owned;
                                inventorySnapshot = currentSnapshot with { OwnedItems = updatedItems };
                                displayInventoryOwnership?.Invoke();
                            }

                            // The helper's response is a game-thread readback of this
                            // item's ownership. Show it even if the page has not yet
                            // received a complete inventory snapshot for this session.
                            ownedBox.CheckState = state.Owned ? CheckState.Checked : CheckState.Unchecked;
                            displayInventoryOwnership?.Invoke();
                        }
                        return result.Message;
                    }, displayedOwnership is bool owned ? $"{(owned ? "Remove" : "Add")} {item.Name}" : $"Toggle {item.Name}");
                }
                // Keep the circular control as the visual affordance, but make
                // the row behave like a normal one-click selectable inventory
                // item. A tiny checkbox target was easy to miss in the live grid.
                ownedBox.Click += (_, _) => ToggleOwnership();
                stateCell.Click += (_, _) => ToggleOwnership();
                iconHost.Click += (_, _) => ToggleOwnership();
                icon.Click += (_, _) => ToggleOwnership();
                name.Click += (_, _) => ToggleOwnership();
                itemCard.Cursor = Cursors.Hand;
                itemCard.Click += (_, _) => ToggleOwnership();
            }
            displayInventoryOwnership = () =>
            {
                equippedItemIds.Clear();
                if (processId is int pid && CurrentInventorySessionAvailability == InventorySessionAvailability.Verified)
                {
                    if (inventorySnapshot?.EquippedSlots is { } slots)
                        equippedItemIds.UnionWith(slots.Values);
                    equippedItemIds.UnionWith(OverviewEquipmentReadback.Read(pid).Values.Select(item => item.Id));
                }
                ownershipRefresh.ForEach(update => update());
            };
            displayPogo = AddPogoControl(customGroup);
            refreshMagicCrystal = AddMagicCrystalControl(customGroup);
            refreshPuscaAttacks = AddPuscaAttacksControl(customGroup);
            table.Disposed += (_, _) => refreshMagicCrystal = null;
            table.Disposed += (_, _) => refreshPuscaAttacks = null;
            table.Disposed += (_, _) => displayPogo = null;
            table.Disposed += (_, _) => displayInventoryOwnership = null;
        }
        else
        {
            var refreshActions = new List<Action>();
            var abilityGrid = InventorySectionsLayout.CreateItemGrid("", Surface, Ink,
                V3UiTheme.CreateFont(10f, FontStyle.Bold));
            var abilityStatuses = PcLiveResourceAmountService.MoveUnlocks
                .Select(move => (Move: move, Status: values[move.Name])).ToArray();
            foreach (Control control in table.Controls.Cast<Control>().ToArray())
            {
                table.Controls.Remove(control);
                if (!abilityStatuses.Any(entry => ReferenceEquals(entry.Status, control))) control.Dispose();
            }
            table.RowCount = 0;
            table.RowStyles.Clear();
            table.Controls.Add(abilityGrid, 0, 0);
            table.SetColumnSpan(abilityGrid, 2);
            foreach (var (move, status) in abilityStatuses)
            {
                bool? CurrentAbilityState() => InventorySessionPresentation.AbilityState(
                    CurrentInventorySessionAvailability, abilitiesSnapshot?.Success == true,
                    abilitiesSnapshot?.UnlockedMoves, move.Id);
                var toggle = new V3CheckBox { AutoSize = false, Width = Dips(42), Height = Dips(42),
                    AutoCheck = false, Enabled = false, TickOnly = true, Padding = new(Dips(12), 0, 0, 0),
                    Cursor = Cursors.Hand,
                    AccessibleName = $"{move.Name} unlock state" };
                var card = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, AutoSize = true,
                    MinimumSize = new(Dips(280), Dips(62)), BackColor = Surface,
                    Margin = new Padding(Dips(3)), Padding = new Padding(Dips(5)) };
                card.ColumnStyles.Add(new(SizeType.Absolute, Dips(42)));
                card.ColumnStyles.Add(new(SizeType.Absolute, Dips(58)));
                card.ColumnStyles.Add(new(SizeType.Percent, 100));
                card.ColumnStyles.Add(new(SizeType.Absolute, Dips(76)));
                toggle.Dock = DockStyle.Fill;
                card.Controls.Add(toggle, 0, 0);
                var icon = MakeOverviewImage(AbilityIcon(move.Id), Dips(54), Dips(54),
                    mirrorVertically: ShouldFlipIconVertically(move.Id));
                icon.Anchor = AnchorStyles.None;
                card.Controls.Add(icon, 1, 0);
                card.Controls.Add(new Label { Text = move.Name, Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft, ForeColor = Ink, AutoEllipsis = true,
                    Font = V3UiTheme.CreateFont(10f), AccessibleName = move.Name }, 2, 0);
                var stateLabel = new Label { Dock = DockStyle.Fill, AutoEllipsis = true,
                    TextAlign = ContentAlignment.MiddleRight, ForeColor = Muted,
                    Font = V3UiTheme.CreateFont(9f), AccessibleName = $"{move.Name} live state" };
                card.Controls.Add(stateLabel, 3, 0);
                InventorySectionsLayout.AddItemCard(abilityGrid, card);
                async Task ToggleMoveAsync()
                {
                    if (changingCheats || preparingLaunch ||
                        CurrentInventorySessionAvailability != InventorySessionAvailability.Verified) return;
                    bool? displayedState = CurrentAbilityState();
                    ResetAbilityObservationBaseline();
                    bool writeVerified = false;
                    await RunCheatAsync(async (pid, path) =>
                    {
                        // Resolve the actual player and flag on demand. Background
                        // observation can be delayed by the normal telemetry pulse.
                        var fresh = await PcLiveResourceAmountService.ReadMoveUnlocksAsync(pid, path);
                        if (!fresh.Success || fresh.UnlockedMoves?.TryGetValue(move.Id, out bool? current) != true ||
                            current is not bool unlocked)
                            throw new InvalidOperationException($"{move.Name}: {fresh.Message}");
                        bool unlock = !unlocked;
                        PcLiveMoveUnlockResult result = await PcLiveResourceAmountService.SetMoveUnlockAsync(
                            pid, path, move.Id, unlock);
                        if (!result.Success || result.Unlocked != unlock)
                            throw new InvalidOperationException(result.Message);

                        // Also invalidate reads that may have started between the initial
                        // guard and the moment RunCheatAsync marked the session busy.
                        ResetAbilityObservationBaseline();
                        var moves = fresh.UnlockedMoves is { } previous
                            ? new Dictionary<string, bool?>(previous, StringComparer.Ordinal)
                            : PcLiveResourceAmountService.MoveUnlocks.ToDictionary(
                                entry => entry.Id, _ => (bool?)null, StringComparer.Ordinal);
                        moves[move.Id] = result.Unlocked;
                        abilitiesSnapshot = new PcLiveMoveUnlockResult(true, result.Message, moves,
                            result.Unlocked, fresh.PlayerAddress);
                        writeVerified = true;
                        return result.Message;
                    }, displayedState is bool unlocked ? $"{(unlocked ? "Lock" : "Unlock")} {move.Name}" : $"Toggle {move.Name}",
                    completion: succeeded => writeVerified = writeVerified && succeeded);

                    // The game-thread writer already confirmed the exact value. Display
                    // that immediately, then start a fresh read to confirm the session.
                    if (writeVerified) displayAbilityActions?.Invoke();
                    QueueBackgroundAbilityObservation(force: true);
                }
                toggle.Click += async (_, _) => await ToggleMoveAsync();
                icon.Cursor = Cursors.Hand;
                icon.Click += async (_, _) => await ToggleMoveAsync();
                card.Controls[2].Cursor = Cursors.Hand;
                card.Controls[2].Click += async (_, _) => await ToggleMoveAsync();
                stateLabel.Cursor = Cursors.Hand;
                stateLabel.Click += async (_, _) => await ToggleMoveAsync();
                card.Cursor = Cursors.Hand;
                card.Click += async (_, _) => await ToggleMoveAsync();
                refreshActions.Add(() =>
                {
                    bool? unlocked = CurrentAbilityState();
                    bool known = unlocked.HasValue;
                    toggle.Checked = unlocked == true;
                    toggle.Enabled = InventorySessionPresentation.CanEdit(CurrentInventorySessionAvailability,
                        true, changingCheats, preparingLaunch);
                    toggle.AccessibleDescription = known ? InventorySessionPresentation.AbilityText(unlocked) :
                        abilitiesSnapshot?.Message ?? "Click to read and toggle the live ability.";
                    stateLabel.Text = known ? InventorySessionPresentation.AbilityText(unlocked) : string.Empty;
                    stateLabel.ForeColor = unlocked == true ? V3UiTheme.Good : unlocked == false ? Ink : Muted;
                });
                card.Disposed += (_, _) => status.Dispose();
            }
            displayAbilityActions = () => refreshActions.ForEach(refresh => refresh());
            table.Disposed += (_, _) => displayAbilityActions = null;
        }

    }

    async Task RunCheatAsync(Func<int, string, Task<string>> edit, string action = "Cheat action",
        Action<bool>? completion = null)
    {
        if (changingCheats || preparingLaunch) return;
        if (install?.IsPlausible != true)
        {
            Set("Edit status", "Choose your Pitfall folder first.");
            completion?.Invoke(false);
            return;
        }
        string path = PitfallExecutablePath;
        PitfallProcessLookup lookup = InspectGameProcess(path);
        if (lookup.State == PitfallProcessLookupState.Unknown)
        {
            Set("Edit status", lookup.Message);
            completion?.Invoke(false);
            return;
        }
        if (lookup.State != PitfallProcessLookupState.Running || lookup.ProcessId is not int pid)
        {
            Set("Edit status", "Start Pitfall and load into gameplay first.");
            completion?.Invoke(false);
            return;
        }
        string page = route;
        LogPitfallEvent($"{action} requested · PID {pid} · level {telemetrySnapshot?.CurrentLevelCrc:X8}");
        changingCheats = true;
        Set("Edit status", "Applying...");
        DisplayLive();
        try
        {
            string result = await edit(pid, path);
            LogPitfallEvent($"{action} result · {result}");
            completion?.Invoke(true);
            if (!IsDisposed && route == page) Set("Edit status", result);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            LogPitfallEvent($"{action} error · {error.Message}");
            completion?.Invoke(false);
            if (!IsDisposed && route == page) Set("Edit status", error.Message);
        }
        finally
        {
            ResetObservationBaseline();
            changingCheats = false;
            if (!IsDisposed) displayCheats?.Invoke();
        }
        if (!IsDisposed) await RefreshLive(true);
    }
}

sealed class ItemPickerIconButton : Button
{
    public ItemPickerIconButton() => DoubleBuffered = true;

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? V3UiTheme.Surface);
        if (Image is { } icon)
            e.Graphics.DrawImageUnscaled(icon, (Width - icon.Width) / 2, (Height - icon.Height) / 2);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -2, -2));
    }
}
