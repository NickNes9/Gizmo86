using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    PcLaunchCheatSelection playerCheats = new("Pitfall Harry", "Normal (100%)", 100, "Normal", false, false, false, false);
    ComboBox? playerCharacterPicker;
    Label? playerCharacterHotkeyStatus;
    bool updatingPlayerCharacterPicker;

    Action AddPlayerControls(TableLayoutPanel table)
    {
        Row(table, "Active character");
        var characters = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(260) };
        playerCharacterPicker = characters;
        characters.Items.AddRange(PcLaunchCheatService.SelectableCharacterNames.Cast<object>().ToArray());
        characters.SelectedItem = playerCheats.Character;
        Field("Player character", characters);
        playerCharacterHotkeyStatus = new Label { AutoSize = true, ForeColor = Muted,
            Text = playerCharacterHotkeyRegistered
                ? "N cycles characters when Pitfall is focused."
                : "N character shortcut is unavailable." };
        Field("Swap character", playerCharacterHotkeyStatus);
        characters.SelectedIndexChanged += async (_, _) =>
        {
            if (updatingPlayerCharacterPicker || characters.SelectedItem is not string character) return;
            await SelectPlayerCharacterAsync(character, "Character swap");
        };

        var speed = new NumericUpDown { Minimum = 10, Maximum = 700, Value = playerCheats.SpeedPercent,
            Width = Dips(96), Increment = 5 };
        var speedRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        speedRow.Controls.Add(speed);
        speedRow.Controls.Add(ButtonFor("Apply speed", () =>
        {
            int percent = (int)speed.Value;
            playerCheats = playerCheats with { Speed = "Custom", SpeedPercent = percent };
            PersistProfileSetting("playerCheats", playerCheats);
            _ = ApplyPlayerAsync(speedOnly: true);
        }, Dips(135)));
        Field("Game speed (%)", speedRow);
        speed.AccessibleName = "Game speed percent";

        var gravity = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(200) };
        gravity.Items.AddRange(["Normal", "Low Gravity Objects", "No Gravity Objects"]);
        gravity.SelectedItem = playerCheats.ObjectGravity;
        gravity.SelectedIndexChanged += (_, _) =>
        {
            playerCheats = playerCheats with { ObjectGravity = (string)gravity.SelectedItem! };
            PersistProfileSetting("playerCheats", playerCheats);
            _ = ApplyPlayerAsync(gravityOnly: true);
        };
        Field("Object gravity (experimental)", gravity);
        Field("Gravity test", new Label { AutoSize = true, ForeColor = Muted,
            Text = "Try a moving physics object. This setting affects objects, not Harry; fixed world geometry may not react." });
        Action refreshInvincibility = AddInvincibilityControl(table);

        var extras = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        var canteen = Extra("Bottomless canteen", playerCheats.BottomlessCanteen);
        var punch = Extra("Hyperpunch", playerCheats.Hyperpunch);
        var first = Extra("Pitfall I", playerCheats.Pitfall1);
        var second = Extra("Pitfall II", playerCheats.Pitfall2);
        extras.Controls.Add(ButtonFor("Apply extras", () =>
        {
            playerCheats = playerCheats with { BottomlessCanteen = canteen.Checked, Hyperpunch = punch.Checked,
                Pitfall1 = first.Checked, Pitfall2 = second.Checked };
            PersistProfileSetting("playerCheats", playerCheats);
            _ = ApplyPlayerAsync();
        }, Dips(130)));
        Field("Extras", extras);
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
            var check = new CheckBox { Text = name, Checked = enabled, AutoSize = true };
            extras.Controls.Add(check);
            return check;
        }

        void Field(string name, Control control)
        {
            int row = table.RowCount++;
            control.AccessibleName = name;
            table.Controls.Add(new Label { Text = name, ForeColor = Muted, AutoSize = true, Margin = new(0, 7, 9, 7) }, 0, row);
            table.Controls.Add(control, 1, row);
        }
    }

    void UpdatePlayerCharacterHotkeyStatus(bool registered)
    {
        if (playerCharacterHotkeyStatus is null || playerCharacterHotkeyStatus.IsDisposed) return;
        playerCharacterHotkeyStatus.Text = registered
            ? "N cycles characters when Pitfall is focused."
            : "N shortcut could not register.";
    }

    void CyclePlayerCharacterFromHotkey()
    {
        if (processId is null)
        {
            Set("Edit status", "Load Pitfall into gameplay before pressing N to swap characters.");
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
            await RunCheatAsync((pid, path) => PcLaunchCheatService.ApplyLiveCheatsAsync(pid,
                path, ShimSource, selection), action);
        }
        finally
        {
            if (pickerControl is not null && !pickerControl.IsDisposed) pickerControl.Enabled = true;
        }
    }
}
