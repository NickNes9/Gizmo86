using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    PcLaunchCheatSelection playerCheats = new("Pitfall Harry", "Normal (100%)", 100, "Normal", false, false, false, false);

    void AddPlayerControls(TableLayoutPanel table)
    {
        Row(table, "Active character");
        var characters = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(260) };
        characters.Items.AddRange(PcLaunchCheatService.SelectableCharacterNames.Cast<object>().ToArray());
        characters.SelectedItem = playerCheats.Character;
        Field("Player character", characters);
        characters.SelectedIndexChanged += async (_, _) =>
        {
            if (characters.SelectedItem is not string character) return;
            playerCheats = playerCheats with { Character = character };
            Set("Edit status", "Character selected for the next launch.");
            if (processId is null) return;
            characters.Enabled = false;
            try { await ApplyPlayerAsync(); }
            finally { if (!characters.IsDisposed) characters.Enabled = true; }
        };

        var speed = new NumericUpDown { Minimum = 10, Maximum = 700, Value = playerCheats.SpeedPercent,
            Width = Dips(96), Increment = 5 };
        var speedRow = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        speedRow.Controls.Add(speed);
        speedRow.Controls.Add(ButtonFor("Apply speed", () =>
        {
            int percent = (int)speed.Value;
            playerCheats = playerCheats with { Speed = "Custom", SpeedPercent = percent };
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
            _ = ApplyPlayerAsync(gravityOnly: true);
        };
        Field("Object gravity (experimental)", gravity);

        var extras = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        var canteen = Extra("Bottomless canteen", playerCheats.BottomlessCanteen);
        var punch = Extra("Hyperpunch", playerCheats.Hyperpunch);
        var first = Extra("Pitfall I", playerCheats.Pitfall1);
        var second = Extra("Pitfall II", playerCheats.Pitfall2);
        extras.Controls.Add(ButtonFor("Apply extras", () =>
        {
            playerCheats = playerCheats with { BottomlessCanteen = canteen.Checked, Hyperpunch = punch.Checked,
                Pitfall1 = first.Checked, Pitfall2 = second.Checked };
            _ = ApplyPlayerAsync();
        }, Dips(130)));
        Field("Extras", extras);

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
}
