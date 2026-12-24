using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop;

sealed partial class Workspace
{
    void OpenControls(TableLayoutPanel table)
    {
        var store = new AspyrGameSettingsStore();
        var result = store.Read();
        bool usingFallbackBindings = result.Snapshot is null;
        var snapshot = result.Snapshot ?? new GameSettingsSnapshot(
            ResolutionIndex: 0,
            Resolution: GameSettingsVocabulary.Resolutions[0],
            ResolutionIsKnown: false,
            Options: 0,
            Graphics: GameGraphicsOptions.FromBits(0),
            UndecodedOptionBits: 0,
            Distance: 0,
            KeyboardBindings: GameInputBindings.KeyboardDefaults,
            GamepadBindings: new int[GameSettingsVocabulary.BindingSlotCount]);
        if (usingFallbackBindings)
        {
            var note = new Label
            {
                Text = "Saved controls could not be read. This profile will use Gizmo defaults unless you change its draft.",
                AutoSize = true,
                ForeColor = Muted,
                MaximumSize = new(Dips(760), 0),
                Margin = new(0, 0, 0, Dips(10)),
                AccessibleDescription = result.Reason
            };
            int row = table.RowCount++;
            table.Controls.Add(note, 0, row);
            table.SetColumnSpan(note, 2);
        }
        ProfileControlsDraft? storedDraft = ReadProfileSetting<ProfileControlsDraft>("controlsDraft");
        bool storedDraftIsValid = IsValidProfileControlsDraft(storedDraft);
        var draft = storedDraftIsValid ? storedDraft!.KeyboardBindings.ToArray() : snapshot.KeyboardBindings.ToArray();
        var padDraft = storedDraftIsValid ? storedDraft!.GamepadBindings.ToArray() : snapshot.GamepadBindings.ToArray();
        var directions = storedDraftIsValid
            ? storedDraft!.AxisDirections!.Where(pair => pair.Key is >= 0 and < GameSettingsVocabulary.BindingSlotCount &&
                    pair.Value is "Left" or "Right" or "Up" or "Down" or "Negative" or "Positive")
                .ToDictionary(pair => pair.Key, pair => (string?)pair.Value)
            : new Dictionary<int, string?>();
        bool loadingDevices = false;
        bool loadedDevices = false;
        var keyboard = new Dictionary<int, Button>();
        int capture = -1;
        (string Label, int[] Slots)[] keyGroups = [
            ("Movement", [0, 1, 2, 3]), ("Actions and camera", [8, 9, 10, 11, 12, 13, 14, 15]),
            ("Inventory", [4, 5, 6, 7, 18]), ("Menus", [16, 17])];
        int[] order = keyGroups.SelectMany(group => group.Slots).ToArray();
        CancellationTokenSource? padCapture = null;
        CancellationTokenSource? padPreview = null;
        Task? padPreviewTask = null;
        int previewGeneration = 0;
        IReadOnlyList<DirectInputGamepadInput> previewLayout = [];
        IReadOnlyList<DirectInputGamepadInputReading> previewReadings = [];
        ControllerPreviewInput[] previewInputs = [];
        string? selectedPreviewKey = null;
        bool showGamepad = false;
        ControllerInputDiagram previewDiagram = null!;
        var rawInput = new ListBox { Width = Dips(400), Height = Dips(220), IntegralHeight = false,
            BackColor = Surface, ForeColor = Ink, BorderStyle = BorderStyle.None,
            AccessibleName = "All detected controller inputs", DisplayMember = nameof(ControllerPreviewInput.DisplayLabel) };
        string[] rawInputKeys = [];
        bool refreshingRawInput = false;
        V3Slider previewDeadzone = null!;
        var controlsPage = pageHost;
        int padSlot = -1;
        string originalDevice = storedDraftIsValid && !string.IsNullOrWhiteSpace(storedDraft!.GamepadDevice)
            ? storedDraft.GamepadDevice : snapshot.GamepadDevice;
        string? originalDeviceInstanceId = storedDraftIsValid ? storedDraft!.GamepadInstanceId : null;
        var devices = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(216),
            AccessibleName = "Gamepad device", FormattingEnabled = true,
            DisplayMember = nameof(DirectInputGamepadDevice.Name) };
        devices.Format += (_, e) =>
        {
            if (e.ListItem is not DirectInputGamepadDevice item) return;
            DirectInputGamepadDevice[] sameName = devices.Items.Cast<object>().OfType<DirectInputGamepadDevice>()
                .Where(device => string.Equals(device.Name, item.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
            e.Value = sameName.Length > 1 ? $"{item.Name} · {item.InstanceGuid.ToString("N")[..8]}" : item.Name;
        };
        var captureThreshold = new CenteredNumberControl { Minimum = 1, Maximum = 95,
            Value = storedDraftIsValid ? storedDraft!.DetectionDeadzonePercent : 20, Width = Dips(120),
            AccessibleName = "Capture threshold percent" };
        captureThreshold.ValueChanged += (_, _) => PersistControlDraft();
        previewDeadzone = new V3Slider { Minimum = 0, Maximum = 80,
            Value = storedDraftIsValid ? storedDraft!.PreviewDeadzonePercent : 20,
            Width = Dips(220), AccessibleName = "Preview dead zone percent" };
        var previewDeadzoneLabel = new Label { Text = $"Preview dead zone: {previewDeadzone.Value}% (visualization only)", AutoSize = true, ForeColor = Muted };
        var previewStatus = Note("No controller selected.");
        var assignAction = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(174),
            AccessibleName = "Game action", DisplayMember = nameof(KeyValuePair<int, string>.Value) };
        assignAction.Items.AddRange(GameInputBindings.ActionLabelsFor(gamepad: true)
            .Select((label, slot) => (label, slot))
            .Where(item => item.label is not null && item.slot != 17)
            .Select(item => (object)new KeyValuePair<int, string>(item.slot, ActionLabel(item.label!))).ToArray());
        if (assignAction.Items.Count > 0) assignAction.SelectedIndex = 0;
        var assignSelected = ButtonFor("Use selected input", null, Dips(148));
        assignSelected.AccessibleName = "Assign selected controller input to selected game action";
        assignSelected.Enabled = false;
        var currentBinding = Note("Current binding: —");
        currentBinding.AccessibleName = "Current gamepad binding";
        var selectedInput = Note("No physical input selected.");
        var captureAction = ButtonFor("Detect input", null, Dips(106));
        var clearAction = ButtonFor("Clear binding", null, Dips(106));
        Button? find = null;

        table.Disposed += (_, _) => { padCapture?.Cancel(); padPreview?.Cancel(); };
        devices.SelectedIndexChanged += (_, _) =>
        {
            padCapture?.Cancel();
            if (loadingDevices) return;
            if (devices.SelectedItem is DirectInputGamepadDevice selected)
            {
                originalDevice = selected.Name;
                originalDeviceInstanceId = selected.InstanceGuid.ToString("D");
            }
            PersistControlDraft(markNativeOverride: true);
            RestartPreview();
        };

        var keyGrid = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 2,
            AccessibleName = "Keyboard bindings" };
        keyGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        keyGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        TableLayoutPanel MakeKeyboardColumn(string name)
        {
            var column = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top,
                ColumnCount = 2, AccessibleName = name, Margin = new(0, 0, Dips(12), 0) };
            column.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            column.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            return column;
        }
        var keyboardColumns = new[] { MakeKeyboardColumn("Keyboard bindings, column one"),
            MakeKeyboardColumn("Keyboard bindings, column two") };
        keyGrid.Controls.Add(keyboardColumns[0], 0, 0);
        keyGrid.Controls.Add(keyboardColumns[1], 1, 0);
        keyGrid.RowCount = 1;
        var padGrid = MakeStack("Gamepad bindings");
        var keyMode = ButtonFor("Keyboard", null, Dips(106));
        var padMode = ButtonFor("Gamepad", null, Dips(106));
        AddWide(Inline(keyMode, padMode));
        var keyboardContent = CreateV3SectionContent();
        AddV3Section(table, "Keyboard", keyboardContent);
        Control keyboardCard = table.Controls[table.Controls.Count - 1];
        var controllerContent = CreateV3SectionContent();
        AddV3Section(table, "Controller", controllerContent);
        Control controllerCard = table.Controls[table.Controls.Count - 1];
        keyMode.Click += (_, _) => SelectMode(false);
        padMode.Click += (_, _) => SelectMode(true);
        AddWideTo(keyboardContent, keyGrid);
        AddWideTo(controllerContent, padGrid);

        var resetKeyboard = ButtonFor("Reset keyboard defaults", async () =>
        {
            bool confirmed = await ConfirmInlineAsync(
                "Replace this profile's keyboard draft with the requested Gizmo defaults? The change applies only when you launch Pitfall.",
                "Reset keyboard");
            if (!confirmed) { DismissInlineStatus(); return; }
            Array.Copy(GameInputBindings.KeyboardDefaults.ToArray(), draft, draft.Length);
            capture = -1;
            UpdateBindings();
            PersistControlDraft(markNativeOverride: true);
            Set("Status", "Keyboard defaults restored for this profile's next launch.");
            DismissInlineStatus();
        }, Dips(190));
        AddKeyHeading(resetKeyboard);
        find = ButtonFor("Refresh", () => _ = LoadDevicesAsync(), Dips(94));
        Push(padGrid, Inline(devices, find));
        Push(padGrid, previewStatus);
        Push(padGrid, Heading("Map an action"));
        Push(padGrid, assignAction);
        Push(padGrid, currentBinding);
        Push(padGrid, Inline(captureAction, clearAction));
        previewDiagram = new ControllerInputDiagram { Dock = DockStyle.Top, Height = Dips(168),
            Margin = new(0, Dips(4), 0, Dips(4)) };
        Push(padGrid, previewDiagram);
        Push(padGrid, Heading("Detected input list"));
        Push(padGrid, rawInput);
        Push(padGrid, selectedInput);
        Push(padGrid, assignSelected);
        Push(padGrid, Inline(Note("Capture threshold (%)"), captureThreshold));
        Push(padGrid, previewDeadzoneLabel);
        Push(padGrid, previewDeadzone);
        controllerContent.SizeChanged += (_, _) =>
        {
            if (previewDiagram.IsDisposed) return;
            int available = Math.Max(Dips(400), controllerContent.ClientSize.Width - Dips(16));
            previewDiagram.Width = Math.Min(Dips(1600), available);
            previewDiagram.Height = Math.Max(Dips(168), previewDiagram.Width * 168 / 400);
        };

        previewDiagram.InputSelected += (_, key) => SelectPreviewInput(key);
        rawInput.SelectedIndexChanged += (_, _) =>
        {
            if (!refreshingRawInput && rawInput.SelectedItem is ControllerPreviewInput selected)
                SelectPreviewInput(selected.Key);
        };
        assignAction.SelectedIndexChanged += (_, _) => UpdatePadBinding();
        assignSelected.Click += (_, _) => AssignSelectedInput();
        captureAction.Click += (_, _) =>
        {
            if (assignAction.SelectedItem is KeyValuePair<int, string> action) _ = CapturePad(action.Key, action.Value);
        };
        clearAction.Click += (_, _) =>
        {
            if (assignAction.SelectedItem is not KeyValuePair<int, string> action || padCapture is not null) return;
            ApplyPadDraft(action.Key, GameInputBindings.GamepadNone, null);
            Set("Status", $"{action.Value} cleared for this profile's next launch.");
        };
        previewDeadzone.ValueChanged += (_, _) =>
        {
            previewDeadzoneLabel.Text = $"Preview dead zone: {previewDeadzone.Value}% (visualization only)";
            PersistControlDraft();
            UpdatePreview();
        };
        controlsPage.VisibleChanged += (_, _) =>
        {
            if (table.IsDisposed || table.Disposing) return;
            if (!controlsPage.Visible) padCapture?.Cancel();
            RestartPreview();
        };

        void SelectMode(bool gamepad)
        {
            showGamepad = gamepad;
            padCapture?.Cancel();
            keyboardCard.Visible = !gamepad;
            controllerCard.Visible = gamepad;
            keyMode.BackColor = gamepad ? Surface : PanelColor;
            padMode.BackColor = gamepad ? PanelColor : Surface;
            Set("Status", gamepad ? "Choose an action, then detect or select its input." : "Choose a binding, then press a key.");
            RestartPreview();
            if (gamepad && !loadedDevices) _ = LoadDevicesAsync();
        }

        Label Note(string text) => new() { Text = text, AutoSize = true, ForeColor = Muted,
            MaximumSize = new(Dips(370), 0), Margin = new(0, Dips(3), 0, Dips(5)) };
        Label Heading(string text) => new() { Text = text, AutoSize = true, ForeColor = Ink, Font = Font,
            Margin = new(0, Dips(12), 0, Dips(4)) };
        static string ActionLabel(string label) => System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(label);
        static TableLayoutPanel MakeStack(string name) => new() { AutoSize = true, Dock = DockStyle.Top,
            ColumnCount = 1, AccessibleName = name, Margin = new Padding(0) };
        static void Push(TableLayoutPanel panel, Control control) => panel.Controls.Add(control, 0, panel.RowCount++);
        static FlowLayoutPanel Inline(params Control[] controls)
        {
            var panel = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true, Margin = new(0) };
            panel.Controls.AddRange(controls);
            return panel;
        }
        void AddWide(Control control)
        {
            table.Controls.Add(control, 0, table.RowCount++);
            table.SetColumnSpan(control, 2);
        }
        static void AddWideTo(TableLayoutPanel target, Control control)
        {
            target.Controls.Add(control, 0, target.RowCount++);
            target.SetColumnSpan(control, target.ColumnCount);
        }
        void AddKeyHeading(Control heading)
        {
            keyGrid.Controls.Add(heading, 0, keyGrid.RowCount++);
            keyGrid.SetColumnSpan(heading, 2);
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
                control.ForeColor = conflicts.Contains(slot) ? V3UiTheme.Error : Ink;
            }
            UpdatePadBinding();
        }

        void UpdatePadBinding()
        {
            var boundActions = new Dictionary<int, List<string>>();
            IReadOnlyList<string?> labels = GameInputBindings.ActionLabelsFor(gamepad: true);
            for (int bindingSlot = 0; bindingSlot < Math.Min(labels.Count, padDraft.Length); bindingSlot++)
            {
                int bindingCode = padDraft[bindingSlot];
                if (labels[bindingSlot] is { Length: > 0 } actionName &&
                    bindingCode != GameInputBindings.GamepadNone)
                {
                    if (!boundActions.TryGetValue(bindingCode, out List<string>? actions))
                        boundActions[bindingCode] = actions = [];
                    string? bindingDirection = directions.GetValueOrDefault(bindingSlot);
                    actions.Add(bindingDirection is null ? ActionLabel(actionName) :
                        $"{bindingDirection}: {ActionLabel(actionName)}");
                }
            }
            var actionNames = boundActions.ToDictionary(pair => pair.Key,
                pair => string.Join(" / ", pair.Value.Distinct(StringComparer.OrdinalIgnoreCase)));
            previewDiagram.SetActionNames(actionNames);
            if (assignAction.SelectedItem is not KeyValuePair<int, string> action) return;
            int slot = action.Key;
            int code = padDraft[slot];
            string? direction = directions.GetValueOrDefault(slot);
            bool conflict = (code >= GameInputBindings.GamepadButtonCodeFirst ||
                (code >= GameInputBindings.GamepadAxisCodeFirst && direction is not null)) &&
                GameInputBindings.ActionLabelsFor(gamepad: true).Select((label, i) => (label, i))
                    .Any(item => item.label is not null && item.i != slot && padDraft[item.i] == code &&
                        directions.GetValueOrDefault(item.i) == direction);
            string name = GameInputBindings.GamepadInputName(code);
            currentBinding.Text = $"Current binding: {name}" + (direction is null ? "" : $" ({direction})") +
                (conflict ? " · also assigned to another action" : "");
            currentBinding.ForeColor = conflict ? V3UiTheme.Error : Muted;
            captureAction.Enabled = devices.SelectedItem is DirectInputGamepadDevice;
            captureAction.Text = padSlot >= 0 ? "Cancel" : "Detect input";
            clearAction.Enabled = padCapture is null && code != GameInputBindings.GamepadNone;
            assignAction.Enabled = padCapture is null;
            UpdateAssignmentButton();
        }

        async Task LoadDevicesAsync()
        {
            if (!devices.Enabled) return;
            string previousName = (devices.SelectedItem as DirectInputGamepadDevice)?.Name ?? originalDevice;
            string? previousId = (devices.SelectedItem as DirectInputGamepadDevice)?.InstanceGuid.ToString("D")
                ?? originalDeviceInstanceId;
            devices.Enabled = false;
            if (find is not null) find.Enabled = false;
            try
            {
                var found = await Task.Run(() => DirectInputGamepadDiscovery.EnumerateDevices());
                if (devices.IsDisposed) return;
                loadedDevices = true;
                loadingDevices = true;
                devices.BeginUpdate();
                try
                {
                    devices.Items.Clear();
                    devices.Items.AddRange(found.Cast<object>().ToArray());
                    DirectInputGamepadDevice? match = ControllerInputPreview.ResolveDevice(found, previousId, previousName);
                    devices.SelectedIndex = match is null ? -1 : Enumerable.Range(0, devices.Items.Count)
                        .FirstOrDefault(i => (devices.Items[i] as DirectInputGamepadDevice)?.InstanceGuid == match.InstanceGuid, -1);
                    if (match is not null)
                    {
                        originalDevice = match.Name;
                        originalDeviceInstanceId = match.InstanceGuid.ToString("D");
                        PersistControlDraft();
                    }
                }
                finally
                {
                    devices.EndUpdate();
                    loadingDevices = false;
                }
            }
            catch (Exception error)
            {
                // DirectInput is an optional device-enumeration path. Driver and
                // COM failures must stay local to this page instead of escaping
                // an async event handler and taking down Gizmo.
                LogPitfallEvent($"Gamepad discovery stopped safely · {error.GetType().Name} · {error.Message}");
                if (!devices.IsDisposed)
                    Set("Status", $"Controller discovery failed safely. No settings were changed. {error.Message}");
            }
            finally
            {
                if (!devices.IsDisposed) devices.Enabled = true;
                if (find is { IsDisposed: false }) find.Enabled = true;
                if (!devices.IsDisposed) RestartPreview();
            }
        }

        void SelectPreviewInput(string key)
        {
            selectedPreviewKey = key;
            int index = Array.IndexOf(rawInputKeys, key);
            if (index >= 0 && rawInput.SelectedIndex != index)
            {
                refreshingRawInput = true;
                try { rawInput.SelectedIndex = index; }
                finally { refreshingRawInput = false; }
            }
            previewDiagram.SetInputs(previewInputs, selectedPreviewKey);
            UpdateAssignmentButton();
        }

        void AssignSelectedInput()
        {
            ControllerPreviewInput? selected = previewInputs.FirstOrDefault(input => input.Key == selectedPreviewKey);
            if (!ControllerInputPreview.TryGetAssignment(selected, out int inputCode, out string? direction,
                    out string reason))
            {
                Set("Status", reason);
                return;
            }
            if (padCapture is not null || assignAction.SelectedItem is not KeyValuePair<int, string> action) return;
            ApplyPadDraft(action.Key, inputCode, direction);
            Set("Status", $"{action.Value} mapped for this profile's next launch.");
        }

        void ApplyPadDraft(int slot, int inputCode, string? direction)
        {
            padDraft[slot] = inputCode;
            if (direction is null) directions.Remove(slot);
            else directions[slot] = direction;
            UpdatePadBinding();
            PersistControlDraft(markNativeOverride: true);
        }

        void UpdateAssignmentButton()
        {
            ControllerPreviewInput? selected = previewInputs.FirstOrDefault(input => input.Key == selectedPreviewKey);
            assignSelected.Enabled = padCapture is null && selected is not null &&
                assignAction.SelectedItem is KeyValuePair<int, string> &&
                ControllerInputPreview.TryGetAssignment(selected, out _, out _, out _);
            string inputLabel = selected is null ? "Select a diagram control, or choose from all inputs below."
                : $"Selected input: {selected.Name}" + (selected.DirectionLabel is { } direction ? $" ({direction})" : "");
            if (selectedInput.Text != inputLabel) selectedInput.Text = inputLabel;
        }

        void UpdatePreview()
        {
            previewInputs = ControllerInputPreview.Reclassify(previewLayout, previewReadings, previewDeadzone.Value).ToArray();
            string[] newKeys = previewInputs.Select(input => input.Key).ToArray();
            if (!rawInputKeys.SequenceEqual(newKeys))
            {
                rawInputKeys = newKeys;
                refreshingRawInput = true;
                rawInput.BeginUpdate();
                try
                {
                    rawInput.Items.Clear();
                    rawInput.Items.AddRange(previewInputs.Cast<object>().ToArray());
                    int index = Array.IndexOf(rawInputKeys, selectedPreviewKey);
                    if (index < 0) selectedPreviewKey = null;
                    rawInput.SelectedIndex = index;
                }
                finally { rawInput.EndUpdate(); refreshingRawInput = false; }
            }
            else
            {
                // The control layout stays fixed while its current readings change.
                refreshingRawInput = true;
                try
                {
                    for (int i = 0; i < previewInputs.Length; i++)
                        if (!Equals(rawInput.Items[i], previewInputs[i]))
                            rawInput.Items[i] = previewInputs[i];
                }
                finally { refreshingRawInput = false; }
            }
            rawInput.Enabled = rawInputKeys.Length > 0;
            previewDiagram.SetInputs(previewInputs, selectedPreviewKey);
            UpdateAssignmentButton();
        }

        void RestartPreview()
        {
            int generation = ++previewGeneration;
            Task? previousTask = padPreviewTask;
            padPreview?.Cancel();
            previewLayout = [];
            previewReadings = [];
            UpdatePreview();
            previewStatus.Text = devices.SelectedItem is DirectInputGamepadDevice selectedDevice
                ? $"Connected: {selectedDevice.Name}"
                : devices.Items.Count > 0 ? "Select a detected controller."
                : "No DirectInput controller detected. Connect one or switch its adapter to DirectInput, then refresh.";
            UpdatePadBinding();
            if (!showGamepad || !controlsPage.Visible || padCapture is not null ||
                devices.SelectedItem is not DirectInputGamepadDevice device)
                return;
            _ = StartPreviewAfterStopAsync(device, previousTask, generation);
        }

        async Task StartPreviewAfterStopAsync(DirectInputGamepadDevice device, Task? previousTask, int generation)
        {
            if (previousTask is not null)
            {
                try { await previousTask; }
                catch { /* The monitor reports its own errors. */ }
            }
            if (generation != previewGeneration || table.IsDisposed || !showGamepad || !controlsPage.Visible || padCapture is not null ||
                devices.SelectedItem is not DirectInputGamepadDevice selected || selected.InstanceGuid != device.InstanceGuid)
                return;
            var source = new CancellationTokenSource();
            padPreview = source;
            previewStatus.Text = $"Opening: {device.Name}";
            padPreviewTask = RunPreviewAsync(device, source, generation);
        }

        async Task RunPreviewAsync(DirectInputGamepadDevice device, CancellationTokenSource source, int generation)
        {
            try
            {
                await Task.Run(() => DirectInputGamepadCapture.MonitorInputs(device.InstanceGuid, Handle,
                    layout => PostPreview(generation, () =>
                    {
                        previewLayout = layout;
                        previewStatus.Text = $"Live input: {device.Name}";
                        UpdatePreview();
                    }),
                    readings => PostPreview(generation, () => { previewReadings = readings; UpdatePreview(); }),
                    source.Token, deadzone: 0));
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (!source.IsCancellationRequested)
                    PostPreview(generation, () =>
                    {
                        // A disconnected device must not leave its last pressed
                        // inputs available for assignment.
                        previewLayout = [];
                        previewReadings = [];
                        UpdatePreview();
                        previewStatus.Text = "Input preview stopped. Reconnect the controller and refresh.";
                        LogPitfallEvent($"Gamepad preview stopped safely · {error.GetType().Name} · {error.Message}");
                    });
            }
            finally
            {
                if (ReferenceEquals(padPreview, source)) padPreview = null;
                source.Dispose();
            }
        }

        void PostPreview(int generation, Action update)
        {
            if (table.IsDisposed || IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((Action)(() =>
                { if (generation == previewGeneration && !table.IsDisposed && !IsDisposed) update(); })); }
            catch (InvalidOperationException) { }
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
            UpdatePadBinding();
            padPreview?.Cancel();
            if (padPreviewTask is not null)
            {
                try { await padPreviewTask; }
                catch { /* Preview reports errors independently. */ }
            }
            Set("Status", $"Release the controller, then press or move an input for {label}.");
            IntPtr windowHandle = Handle;
            double threshold = (double)captureThreshold.Value / 100;
            try
            {
                var inputs = await Task.Run(() => DirectInputGamepadCapture.CaptureGamepadInputs(
                    device.InstanceGuid, windowHandle, 1, _ => { }, (_, _) => { }, _ => { },
                    cancellation.Token, threshold), cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                if (table.IsDisposed) return;
                var input = inputs[0];
                ApplyPadDraft(slot, input.GamepadInputCode, ControllerInputPreview.RecognizeDirection(input.DirectionLabel));
                Set("Status", $"{label} mapped for this profile's next launch.");
            }
            catch (OperationCanceledException)
            { if (!table.IsDisposed) Set("Status", "Controller capture ended."); }
            catch (Exception error)
            {
                // Bindings are staged only after CaptureGamepadInputs returns a
                // complete reading. A failed DirectInput call therefore leaves
                // the draft untouched and is reported without an unhandled task.
                LogPitfallEvent($"Gamepad capture stopped safely · {error.GetType().Name} · {error.Message}");
                if (!table.IsDisposed)
                    Set("Status", $"Controller capture failed safely. No bindings were changed. {error.Message}");
            }
            finally
            {
                padCapture = null;
                padSlot = -1;
                if (!table.IsDisposed) RestartPreview();
            }
        }

        for (int groupIndex = 0; groupIndex < keyGroups.Length; groupIndex++)
        {
            var (groupLabel, slots) = keyGroups[groupIndex];
            TableLayoutPanel column = keyboardColumns[groupIndex % keyboardColumns.Length];
            int groupRow = column.RowCount++;
            column.Controls.Add(Heading(groupLabel), 0, groupRow);
            column.SetColumnSpan(column.GetControlFromPosition(0, groupRow)!, 2);
            foreach (int slot in slots) AddKeyBinding(column, slot);
        }
        int characterHotkeyRow = keyGrid.RowCount++;
        keyGrid.Controls.Add(new Label { Text = "Change character", AutoSize = true,
            Anchor = AnchorStyles.Left, ForeColor = Ink, Margin = new(0, 4, Dips(6), 4) }, 0, characterHotkeyRow);
        keyGrid.Controls.Add(new Label { Text = "End", AutoSize = true, ForeColor = Accent,
            Font = new Font(Font, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter,
            MinimumSize = new(Dips(110), Dips(30)), Margin = new(0, 2, 0, 2),
            AccessibleName = "Change character hotkey End" }, 1, characterHotkeyRow);
        playerCharacterHotkeyStatus = Note(playerCharacterHotkeyRegistered
            ? "End cycles characters while Pitfall is focused."
            : "End character hotkey is unavailable in this session.");
        AddKeyHeading(playerCharacterHotkeyStatus);

        void AddKeyBinding(TableLayoutPanel column, int slot)
        {
            int line = column.RowCount++;
            string label = ActionLabel(GameInputBindings.KeyboardActionLabels[slot]!);
            column.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left,
                ForeColor = Ink, Margin = new(0, 4, Dips(6), 4) }, 0, line);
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
            }, Dips(138));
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
                PersistControlDraft(markNativeOverride: true);
                Set("Status", "Keyboard changes saved for the next launch.");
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
            column.Controls.Add(key, 1, line);
            ClearMenu(key, () =>
            {
                draft[slot] = GameInputBindings.Unbound;
                UpdateBindings();
                PersistControlDraft(markNativeOverride: true);
            });
        }

        void ClearMenu(Button target, Action reset)
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Clear binding", null, (_, _) => reset());
            target.ContextMenuStrip = menu;
            target.Disposed += (_, _) => menu.Dispose();
        }

        UpdateBindings();
        SelectMode(false);

        void PersistControlDraft(bool markNativeOverride = false)
        {
            if (activeProfile is null) return;
            var axisDirections = directions.Where(pair => pair.Value is not null)
                .ToDictionary(pair => pair.Key, pair => pair.Value!);
            PersistProfileSetting("controlsDraft", new ProfileControlsDraft(
                draft.ToArray(), padDraft.ToArray(),
                (devices.SelectedItem as DirectInputGamepadDevice)?.Name ?? originalDevice,
                (int)captureThreshold.Value, axisDirections,
                (devices.SelectedItem as DirectInputGamepadDevice)?.InstanceGuid.ToString("D") ?? originalDeviceInstanceId,
                previewDeadzone.Value));
            if (markNativeOverride) MarkNativeLaunchOverride(controls: true);
        }
    }

    static bool IsValidProfileControlsDraft(ProfileControlsDraft? draft) =>
        draft?.KeyboardBindings is { Length: GameSettingsVocabulary.BindingSlotCount } &&
        draft.GamepadBindings is { Length: GameSettingsVocabulary.BindingSlotCount } &&
        draft.AxisDirections is not null && draft.GamepadDevice is not null &&
        draft.KeyboardBindings.All(GameInputBindings.IsSupportedKeyboardValue) &&
        draft.GamepadBindings.All(GameInputBindings.IsSupportedGamepadValue) &&
        draft.DetectionDeadzonePercent is >= 1 and <= 95 &&
        draft.GamepadDevice.Length <= 256 &&
        (draft.GamepadInstanceId is null || draft.GamepadInstanceId.Length <= 64) &&
        draft.PreviewDeadzonePercent is >= 0 and <= 80;

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static extern uint MapVirtualKey(uint key, uint type);
}

