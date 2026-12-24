using Gizmo86.Desktop.ViewModels;
using Gizmo86.Desktop;
using Gizmo86.Core.GameSettings;

sealed partial class Workspace
{
    static PcLaunchCheatSelection DefaultPlayerCheats =>
        new("Pitfall Harry", "Normal (100%)", 100, "Normal", false, false, false, false);
    PcLaunchCheatSelection playerCheats = DefaultPlayerCheats;
    ComboBox? playerCharacterPicker;
    Label? playerCharacterHotkeyStatus;
    bool updatingPlayerCharacterPicker;

    Action AddPlayerControls(TableLayoutPanel table)
    {
        var characters = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(260) };
        playerCharacterPicker = characters;
        characters.FormattingEnabled = true;
        characters.Format += (_, args) =>
        {
            if (args.ListItem is string name)
                args.Value = name.Replace(" (retarget test)", "", StringComparison.Ordinal)
                    .Replace(" (Nicole player path; retarget test)", "", StringComparison.Ordinal);
        };
        characters.Items.AddRange(PcLaunchCheatService.SelectableCharacterNames.Cast<object>().ToArray());
        characters.SelectedItem = playerCheats.Character;
        Field("Character", characters);
        characters.SelectedIndexChanged += async (_, _) =>
        {
            if (updatingPlayerCharacterPicker || characters.SelectedItem is not string character) return;
            await SelectPlayerCharacterAsync(character, "Character swap");
        };

        var speed = new CenteredNumberControl { Minimum = 10, Maximum = 700, Value = playerCheats.SpeedPercent,
            Width = Dips(112), Increment = 5, EmptyValue = 100, Anchor = AnchorStyles.Left };
        Field("Game speed (%)", speed);
        speed.AccessibleName = "Game speed percent";
        var speedApplyTimer = new System.Windows.Forms.Timer { Interval = 150 };
        table.Disposed += (_, _) => speedApplyTimer.Dispose();
        speedApplyTimer.Tick += async (_, _) =>
        {
            if (changingCheats || preparingLaunch) return;
            speedApplyTimer.Stop();
            if (processId is not null) await ApplyPlayerAsync(speedOnly: true);
        };
        speed.ValueChanged += (_, _) =>
        {
            playerCheats = playerCheats with { Speed = "Custom", SpeedPercent = (int)speed.Value };
            PersistProfileSetting("playerCheats", playerCheats);
            speedApplyTimer.Stop();
            if (processId is not null) speedApplyTimer.Start();
        };

        var gravity = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        string[] gravityModes = ["Normal", "Low Gravity Objects", "No Gravity Objects"];
        string[] gravityLabels = ["Normal", "Low", "Off"];
        for (int i = 0; i < gravityModes.Length; i++)
        {
            string mode = gravityModes[i];
            var button = ButtonFor(gravityLabels[i], null, Dips(50));
            button.Tag = mode;
            button.AccessibleName = $"Object gravity: {gravityLabels[i]}";
            V3UiTheme.ApplySubviewButtonState(button, playerCheats.ObjectGravity == mode);
            button.Click += (_, _) =>
            {
                if (changingCheats || preparingLaunch || playerCheats.ObjectGravity == mode) return;
                playerCheats = playerCheats with { ObjectGravity = mode };
                PersistProfileSetting("playerCheats", playerCheats);
                foreach (Button option in gravity.Controls)
                    V3UiTheme.ApplySubviewButtonState(option, Equals(option.Tag, mode));
                _ = ApplyPlayerAsync(gravityOnly: true);
            };
            gravity.Controls.Add(button);
        }
        Field("Object gravity", gravity);
        Action refreshInvincibility = AddInvincibilityControl(table);

        var canteen = Extra("Bottomless canteen", playerCheats.BottomlessCanteen);
        var punch = Extra("Hyperpunch", playerCheats.Hyperpunch);
        AddToggleRow(canteen);
        AddToggleRow(punch);
        canteen.CheckedChanged += (_, _) => ApplyExtra(value => playerCheats with { BottomlessCanteen = value }, canteen.Checked);
        punch.CheckedChanged += (_, _) => ApplyExtra(value => playerCheats with { Hyperpunch = value }, punch.Checked);

        void ApplyExtra(Func<bool, PcLaunchCheatSelection> update, bool enabled)
        {
            playerCheats = update(enabled);
            PersistProfileSetting("playerCheats", playerCheats);
            _ = ApplyPlayerAsync();
        }
        return refreshInvincibility;

        Task ApplyPlayerAsync(bool speedOnly = false, bool gravityOnly = false)
        {
            if (processId is null)
            {
                Set("Edit status", "Selection saved for the next launch from this window.");
                return Task.CompletedTask;
            }
            var selection = playerCheats;
            return RunCheatAsync((pid, path) => PcLaunchCheatService.ApplyLiveCheatsAsync(pid,
                path, ShimSource, selection, speedOnly: speedOnly, gravityOnly: gravityOnly));
        }

        CheckBox Extra(string name, bool enabled)
        {
            var toggle = new V3CheckBox
            {
                Text = name, Checked = enabled, AutoSize = false, Height = Dips(34),
                TextAlign = ContentAlignment.MiddleLeft, Padding = new(Dips(2), 0, 0, 0),
                AccessibleName = name, ForeColor = Ink, BackColor = PanelColor
            };
            return toggle;
        }

        void AddToggleRow(CheckBox toggle)
        {
            int row = table.RowCount++;
            toggle.Dock = DockStyle.Top;
            toggle.Margin = new(0, Dips(4), 0, Dips(4));
            table.Controls.Add(toggle, 0, row);
            table.SetColumnSpan(toggle, 2);
        }

        void Field(string name, Control control)
        {
            control.AccessibleName = name;
            AddV3Field(table, name, control);
        }
    }

    void AddClassicGameControls(TableLayoutPanel table)
    {
        var grid = InventorySectionsLayout.CreateItemGrid("", Surface, Ink, V3UiTheme.CreateFont(10));
        table.Controls.Add(grid, 0, 0);
        table.SetColumnSpan(grid, 2);
        AddClassic("Pitfall I", playerCheats.Pitfall1,
            enabled => playerCheats with { Pitfall1 = enabled });
        AddClassic("Pitfall II", playerCheats.Pitfall2,
            enabled => playerCheats with { Pitfall2 = enabled });

        void AddClassic(string title, bool selected, Func<bool, PcLaunchCheatSelection> update)
        {
            var card = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1,
                MinimumSize = new(Dips(210), Dips(62)), BackColor = Surface, Margin = new(Dips(3)),
                Padding = new(Dips(5)), AccessibleName = title };
            card.ColumnStyles.Add(new(SizeType.Absolute, Dips(48)));
            card.ColumnStyles.Add(new(SizeType.Percent, 100));
            var icon = MakeOverviewImage("pitfall-cartridge.png", Dips(42), Dips(42));
            icon.Anchor = AnchorStyles.None;
            card.Controls.Add(icon, 0, 0);
            var toggle = new V3CheckBox { Text = title, Checked = selected, AutoSize = false,
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AccessibleName = title };
            card.Controls.Add(toggle, 1, 0);
            toggle.CheckedChanged += (_, _) =>
            {
                playerCheats = update(toggle.Checked);
                PersistProfileSetting("playerCheats", playerCheats);
                if (processId is not null)
                {
                    var selection = playerCheats;
                    _ = RunCheatAsync((pid, path) =>
                        PcLaunchCheatService.ApplyLiveCheatsAsync(pid, path, ShimSource, selection));
                }
            };
            InventorySectionsLayout.AddItemCard(grid, card);
        }
    }

    void UpdatePlayerCharacterHotkeyStatus(bool registered)
    {
        if (playerCharacterHotkeyStatus is null || playerCharacterHotkeyStatus.IsDisposed) return;
        playerCharacterHotkeyStatus.Text = registered
            ? "End cycles characters when Pitfall is focused."
            : "End shortcut could not register.";
    }

    void CyclePlayerCharacterFromHotkey()
    {
        if (processId is null)
        {
            Set("Edit status", "Load Pitfall into gameplay before pressing End to swap characters.");
            return;
        }
        if (changingCheats || preparingLaunch)
        {
            Set("Edit status", "Wait for the current game change to finish before swapping characters.");
            return;
        }

        IReadOnlyList<string> choices = PcLaunchCheatService.SelectableCharacterNames;
        if (choices.Count == 0) return;
        int currentIndex = -1;
        for (int i = 0; i < choices.Count; i++)
        {
            if (!string.Equals(choices[i], playerCheats.Character, StringComparison.Ordinal)) continue;
            currentIndex = i;
            break;
        }
        string next = choices[(currentIndex + 1) % choices.Count];
        if (playerCharacterPicker is { IsDisposed: false } picker)
        {
            picker.SelectedItem = next;
            return; // The picker handler applies and records the selection.
        }
        _ = SelectPlayerCharacterAsync(next, "Character swap hotkey");
    }

    async Task SelectPlayerCharacterAsync(string character, string action)
    {
        if (changingCheats || preparingLaunch)
        {
            Set("Edit status", "Wait for the current game change to finish before swapping characters.");
            return;
        }
        if (!PcLaunchCheatService.SelectableCharacterNames.Contains(character, StringComparer.Ordinal)) return;
        if (string.Equals(playerCheats.Character, character, StringComparison.Ordinal)) return;

        playerCheats = playerCheats with { Character = character };
        PersistProfileSetting("playerCheats", playerCheats);
        if (playerCharacterPicker is { IsDisposed: false } picker &&
            !string.Equals(picker.SelectedItem as string, character, StringComparison.Ordinal))
        {
            updatingPlayerCharacterPicker = true;
            try { picker.SelectedItem = character; }
            finally { updatingPlayerCharacterPicker = false; }
        }
        if (processId is null)
        {
            Set("Edit status", "Character selection saved for the next launch.");
            return;
        }

        PcLaunchCheatSelection selection = playerCheats;
        ComboBox? pickerControl = playerCharacterPicker is { IsDisposed: false } activePicker ? activePicker : null;
        if (pickerControl is not null) pickerControl.Enabled = false;
        try
        {
            bool characterChangeApplied = false;
            await RunCheatAsync((pid, path) => PcLaunchCheatService.ApplyLiveCheatsAsync(pid,
                path, ShimSource, selection), action, completion: succeeded => characterChangeApplied = succeeded);
            if (characterChangeApplied)
                await SendCharacterChangeRefreshInputAsync();
        }
        finally
        {
            if (pickerControl is not null && !pickerControl.IsDisposed) pickerControl.Enabled = true;
        }
    }

    async Task SendCharacterChangeRefreshInputAsync()
    {
        int? directInputCode = null;
        ProfileControlsDraft? draft = ReadProfileSetting<ProfileControlsDraft>("controlsDraft");
        if (IsValidProfileControlsDraft(draft))
            directInputCode = draft!.KeyboardBindings[0]; // The game's "up" movement action.
        else
            directInputCode = new AspyrGameSettingsStore().Read().Snapshot?.KeyboardBindings.FirstOrDefault();

        ushort? virtualKey = directInputCode is int code
            ? WindowsCharacterChangePulseTransport.TryGetVirtualKey(code)
            : null;
        if (virtualKey is null)
        {
            LogPitfallEvent("Character refresh input skipped · the active up-movement binding is unavailable.");
            return;
        }

        bool gameplayReady = telemetrySnapshot is { CurrentLevelCrc: not 0 } && !wasGameLoading;
        var pulse = new CharacterChangeInputPulse(new WindowsCharacterChangePulseTransport());
        CharacterChangePulseResult result = await pulse.TrySendAsync(
            processId ?? 0, virtualKey.Value, gameplayReady);
        string detail = result switch
        {
            CharacterChangePulseResult.Sent => "brief up-movement tap sent and released",
            CharacterChangePulseResult.InvalidTarget => "skipped · game process unavailable",
            CharacterChangePulseResult.NotInGameplay => "skipped · no active gameplay level",
            CharacterChangePulseResult.GameNotForeground => "skipped · Pitfall is not the foreground app",
            CharacterChangePulseResult.MovementKeyAlreadyHeld => "skipped · movement key was already held",
            CharacterChangePulseResult.KeyDownRejected => "input rejected before key-down",
            CharacterChangePulseResult.KeyUpRejected => "key-up could not be confirmed; verify controls immediately",
            CharacterChangePulseResult.WaitFailed => "wait failed after key-down; key-up was sent",
            _ => "skipped"
        };
        LogPitfallEvent($"Character refresh input · {detail} · key {virtualKey.Value:X2}");
    }
}
