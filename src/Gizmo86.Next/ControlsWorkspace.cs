using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop;

sealed partial class Workspace
{
    void OpenControls(TableLayoutPanel table)
    {
        var store = new AspyrGameSettingsStore();
        var result = store.Read();
        Row(table, "Status");
        if (result.Snapshot is not { } snapshot)
        {
            Set("Status", result.Reason);
            return;
        }
        var draft = snapshot.KeyboardBindings.ToArray();
        var padDraft = snapshot.GamepadBindings.ToArray();
        var directions = new Dictionary<int, string?>();
        var padButtons = new Dictionary<int, Button>();
        CancellationTokenSource? padCapture = null;
        var controlsPage = pageHost;
        controlsPage.VisibleChanged += (_, _) => { if (!controlsPage.Visible) padCapture?.Cancel(); };
        int padSlot = -1;
        string originalDevice = snapshot.GamepadDevice;
        var devices = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(216),
            DisplayMember = nameof(DirectInputGamepadDevice.Name), AccessibleName = "Gamepad device" };
        var deadzone = new NumericUpDown { Minimum = 1, Maximum = 95, Value = 20, Width = Dips(70),
            AccessibleName = "Detection deadzone percent" };
        Button? find = null;

        table.Disposed += (_, _) => padCapture?.Cancel();
        devices.SelectedIndexChanged += (_, _) => padCapture?.Cancel();
        _ = LoadDevicesAsync();

        var keyboard = new Dictionary<int, Button>();
        int capture = -1;
        int row = table.RowCount++;
        var tabs = new TabControl { Width = Dips(468), Height = Dips(496), Dock = DockStyle.Top };
        var keyPage = new TabPage("Keyboard") { BackColor = Surface, ForeColor = Ink, AutoScroll = true };
        var padPage = new TabPage("Gamepad") { BackColor = Surface, ForeColor = Ink, AutoScroll = true };
        tabs.TabPages.AddRange([keyPage, padPage]);
        var keyGrid = MakeGrid(keyPage);
        var padGrid = MakeGrid(padPage);
        int[] left = [0, 1, 2, 3, 4, 5, 6, 7, 18];
        int[] right = [8, 9, 10, 11, 12, 13, 14, 15, 16, 17];
        int[] order = [..left, ..right];
        var resetKeyboard = ButtonFor("Reset keyboard defaults", () =>
        {
            Array.Copy(GameInputBindings.KeyboardDefaults.ToArray(), draft, draft.Length);
            capture = -1;
            UpdateBindings();
            Set("Status", "Keyboard defaults restored in the draft. Select Apply controls to save them.");
        }, Dips(190));
        keyGrid.Controls.Add(resetKeyboard, 0, 0);
        keyGrid.SetColumnSpan(resetKeyboard, 4);
        table.Controls.Add(tabs, 0, row);
        table.SetColumnSpan(tabs, 2);
        for (int column = 0; column < 4; column++)
        {
            keyGrid.ColumnStyles.Add(new(SizeType.AutoSize));
            padGrid.ColumnStyles.Add(new(SizeType.AutoSize));
        }
        AddField(padGrid, "Controller", devices, 0);
        AddField(padGrid, "Deadzone (%)", deadzone, 1);
        find = ButtonFor("Find controllers", () => _ = LoadDevicesAsync(), Dips(142));
        padGrid.Controls.Add(find, 2, 1);
        padGrid.SetColumnSpan(find, 2);
        tabs.SelectedIndexChanged += (_, _) => padCapture?.Cancel();

        TableLayoutPanel MakeGrid(TabPage page)
        {
            var grid = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 4 };
            page.Controls.Add(grid);
            return grid;
        }

        void UpdateBindings()
        {
            var conflicts = order.Where(slot => draft[slot] > 0)
                .GroupBy(slot => draft[slot])
                .Where(group => group.Count() > 1 && !(group.Count() == 2 && group.Contains(16) && group.Contains(17)))
                .SelectMany(group => group).ToHashSet();
            foreach (var (slot, control) in keyboard)
            {
                control.Text = slot == capture ? "Press a key…" : GameInputBindings.KeyboardKeyName(draft[slot]);
                control.ForeColor = conflicts.Contains(slot) ? Color.LightSalmon : Ink;
            }
            var padConflicts = padButtons.Keys.Where(slot => padDraft[slot] >= GameInputBindings.GamepadButtonCodeFirst ||
                    (padDraft[slot] >= GameInputBindings.GamepadAxisCodeFirst && directions.GetValueOrDefault(slot) is not null))
                .GroupBy(slot => (padDraft[slot], directions.GetValueOrDefault(slot))).Where(group => group.Count() > 1)
                .SelectMany(group => group).ToHashSet();
            foreach (var (slot, control) in padButtons)
            {
                string input = GameInputBindings.GamepadInputName(padDraft[slot]);
                control.Text = slot == padSlot ? "Detecting..." :
                    directions.GetValueOrDefault(slot) is { Length: > 0 } direction ? $"{input} ({direction})" : input;
                control.ForeColor = padConflicts.Contains(slot) ? Color.LightSalmon : Ink;
            }
        }

        void AddField(TableLayoutPanel grid, string label, Control control, int line)
        {
            grid.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Muted,
                Anchor = AnchorStyles.Left, Margin = new(0, 4, Dips(6), 4) }, 0, line);
            grid.Controls.Add(control, 1, line);
            if (line == 0) grid.SetColumnSpan(control, 3);
        }

        async Task LoadDevicesAsync()
        {
            string previous = (devices.SelectedItem as DirectInputGamepadDevice)?.Name ?? originalDevice;
            devices.Enabled = false;
            if (find is not null) find.Enabled = false;
            try
            {
                var found = await Task.Run(() => DirectInputGamepadDiscovery.EnumerateDevices());
                if (devices.IsDisposed) return;
                devices.BeginUpdate();
                try
                {
                    devices.Items.Clear();
                    devices.Items.AddRange(found.Cast<object>().ToArray());
                devices.SelectedIndex = Enumerable.Range(0, devices.Items.Count)
                    .FirstOrDefault(i => (devices.Items[i] as DirectInputGamepadDevice)?.Name == previous,
                        devices.Items.Count == 1 ? 0 : -1);
                }
                finally { devices.EndUpdate(); }
            }
            catch (Exception error) when (error is System.Runtime.InteropServices.COMException or InvalidOperationException)
            { if (!devices.IsDisposed) Set("Status", error.Message); }
            finally
            {
                if (!devices.IsDisposed) devices.Enabled = true;
                if (find is { IsDisposed: false }) find.Enabled = true;
            }
        }

        async Task CapturePad(int slot, string label)
        {
            if (padCapture is not null)
            {
                padCapture.Cancel();
                return;
            }
            if (devices.SelectedItem is not DirectInputGamepadDevice device)
            {
                Set("Status", "Select a detected controller first.");
                return;
            }
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            padCapture = cancellation;
            padSlot = slot;
            UpdateBindings();
            Set("Status", $"Release the controller, then press or move an input for {label}.");
            IntPtr windowHandle = Handle;
            double threshold = (double)deadzone.Value / 100;
            try
            {
                var inputs = await Task.Run(() => DirectInputGamepadCapture.CaptureGamepadInputs(
                    device.InstanceGuid, windowHandle, 1, _ => { }, (_, _) => { }, _ => { },
                    cancellation.Token, threshold), cancellation.Token);
                if (table.IsDisposed) return;
                var input = inputs[0];
                padDraft[slot] = input.GamepadInputCode;
                directions[slot] = input.DirectionLabel;
                Set("Status", "Controller changes are ready to apply.");
            }
            catch (OperationCanceledException)
            { if (!table.IsDisposed) Set("Status", "Controller capture ended."); }
            catch (Exception error) when (error is System.Runtime.InteropServices.COMException or InvalidOperationException or ArgumentException)
            { if (!table.IsDisposed) Set("Status", error.Message); }
            finally
            {
                padCapture = null;
                padSlot = -1;
                if (!table.IsDisposed) UpdateBindings();
            }
        }

        foreach (int slot in order)
        {
            int index = Array.IndexOf(left, slot);
            int column = index >= 0 ? 0 : 2;
            int line = index >= 0 ? index : Array.IndexOf(right, slot);
            string label = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(GameInputBindings.KeyboardActionLabels[slot]!);
            Label BindingLabel() => new() { Text = label, AutoSize = true, Anchor = AnchorStyles.Left,
                Margin = new(column == 2 ? Dips(12) : 0, 4, Dips(6), 4) };
            keyGrid.Controls.Add(BindingLabel(), column, line + 1);
            bool suppressSpaceActivation = false;
            var key = ButtonFor("", () =>
            {
                // A Space/Enter used as the new binding also activates a focused
                // WinForms button on key-up. Consume that one synthetic click so
                // capture does not immediately restart and show “Press a key…”.
                if (suppressSpaceActivation)
                {
                    suppressSpaceActivation = false;
                    return;
                }
                capture = slot;
                UpdateBindings();
                Set("Status", $"Press a key for {label}.");
            }, Dips(110));
            key.Height = Dips(30);
            key.AccessibleName = $"Change {label}";
            key.PreviewKeyDown += (_, e) => { if (capture == slot) e.IsInputKey = true; };
            key.KeyDown += (_, e) =>
            {
                if (capture != slot) return;
                e.SuppressKeyPress = true;
                e.Handled = true;
                suppressSpaceActivation = e.KeyCode is Keys.Space or Keys.Enter;
                uint scan = MapVirtualKey((uint)e.KeyCode, 4);
                int code = GameInputBindings.KeyboardScanCodeFromVirtualKey((int)e.KeyCode, scan);
                if (!GameInputBindings.IsSupportedKeyboardValue(code) || scan == 0) return;
                draft[slot] = code;
                capture = -1;
                UpdateBindings();
                Set("Status", "Keyboard changes are ready to apply.");
            };
            key.KeyUp += (_, e) =>
            {
                if (!suppressSpaceActivation || e.KeyCode is not (Keys.Space or Keys.Enter)) return;
                e.SuppressKeyPress = true;
                e.Handled = true;
                // Allow any ButtonBase click generated by this key release to
                // reach the guarded Click handler, then clear the one-shot guard.
                if (!key.IsDisposed && key.IsHandleCreated)
                    key.BeginInvoke((Action)(() => suppressSpaceActivation = false));
            };
            key.LostFocus += (_, _) =>
            {
                if (capture != slot) return;
                capture = -1;
                UpdateBindings();
                Set("Status", "Key capture cancelled.");
            };
            keyboard.Add(slot, key);
            keyGrid.Controls.Add(key, column + 1, line + 1);
            ClearMenu(key, () => { draft[slot] = GameInputBindings.Unbound; UpdateBindings(); });
            if (slot == 17) continue;
            var pad = ButtonFor("", () => _ = CapturePad(slot, label), Dips(126));
            pad.Height = Dips(30);
            pad.AccessibleName = $"Change gamepad {label}";
            padButtons.Add(slot, pad);
            padGrid.Controls.Add(BindingLabel(), column, line + 2);
            padGrid.Controls.Add(pad, column + 1, line + 2);
            ClearMenu(pad, () => { padDraft[slot] = GameInputBindings.GamepadNone; directions.Remove(slot); UpdateBindings(); });
        }

        void ClearMenu(Button target, Action reset)
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Clear binding", null, (_, _) => reset());
            target.ContextMenuStrip = menu;
            target.Disposed += (_, _) => menu.Dispose();
        }

        row = table.RowCount++;
        table.Controls.Add(ButtonFor("Apply controls", () =>
        {
            if (padCapture is not null || preparingLaunch) return;
            var running = System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(GameInstallLocation.ExecutableName));
            bool active = running.Length > 0;
            foreach (var game in running) game.Dispose();
            if (active) { Set("Status", "Close Pitfall before applying."); return; }
            var mode = new DisplayModeChoice("Current", 640, 480, "4:3", false);
            Set("Status", GameSettingsApplication.ApplyControls(new AspyrGameSettingsWriter(store),
                new GameSettingsDraft(snapshot.Graphics, snapshot.Distance, mode, VideoScalingMode.Fit,
                    KeyboardBindings: draft.SequenceEqual(snapshot.KeyboardBindings) ? null : draft,
                    GamepadBindings: padDraft.SequenceEqual(snapshot.GamepadBindings) ? null : padDraft,
                    GamepadDevice: (devices.SelectedItem as DirectInputGamepadDevice)?.Name)).Message);
        }, Dips(166)), 0, row);
        table.SetColumnSpan(table.GetControlFromPosition(0, row)!, 2);
        UpdateBindings();
        Set("Status", "Click a binding, then press the new input.");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static extern uint MapVirtualKey(uint key, uint type);
}
