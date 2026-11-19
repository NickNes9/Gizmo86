using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    bool changingCheats;
    Action? displayCheats;

    void OpenCheats(TableLayoutPanel table)
    {
        Row(table, "Live readout");
        Row(table, "Edit status");
        var hp = Number(0, 10, "Current health");
        var maxHp = Number(1, 10, "Maximum health");
        var water = Number(0, 10, "Current canteen");
        var maxWater = Number(1, 10, "Maximum canteen");
        var idols = Number(0, 255, "Idols");
        NumericUpDown[] inputs = [hp, maxHp, water, maxWater, idols];
        var changed = new HashSet<NumericUpDown>();
        bool filling = false;
        foreach (var input in inputs) input.ValueChanged += (_, _) => { if (!filling) changed.Add(input); };
        var apply = ButtonFor("Apply edits", () => _ = RunCheatAsync(async (pid, path) =>
        {
            var requested = changed.ToHashSet();
            if (requested.Count == 0) return "Make an edit first.";
            var entered = inputs.ToDictionary(input => input, input => (int)input.Value);
            var messages = new List<string>();
            if (requested.Any(input => input != idols))
            {
                var live = await PcLiveResourceAmountService.ReadAsync(pid, path);
                if (live.Amounts is not { } latest) return live.Message;
                var edits = new PcLiveResourceAmounts(
                    Read(hp, latest.HealthCurrent), Read(maxHp, latest.HealthMaximum),
                    Read(water, latest.CanteenCurrent), Read(maxWater, latest.CanteenMaximum));
                if (!edits.IsValid) return "Current values must fit within their maximum.";
                var result = await PcLiveResourceAmountService.ApplyAsync(pid, path, ShimSource, edits);
                messages.Add(result.Message);
                if (result.Success)
                {
                    foreach (var input in requested.Where(input => input != idols))
                        if (input.Value == entered[input]) changed.Remove(input);
                }
                if (!result.Success) return result.Message;
            }
            if (requested.Contains(idols))
            {
                var result = await PcLiveResourceAmountService.SetIdolCountAsync(pid, path, (byte)entered[idols]);
                messages.Add(result.Message);
                if (result.Success && idols.Value == entered[idols]) changed.Remove(idols);
            }
            return string.Join(" ", messages);
            int Read(NumericUpDown input, int current) => requested.Contains(input) ? entered[input] : current;
        }), Dips(125));
        table.Controls.Add(apply, 1, table.RowCount++);
        AddPlayerControls(table);
        AddMessageInput(table);

        displayCheats = () =>
        {
            Set("Active character", telemetrySnapshot?.ActiveCharacter ?? "-");
            Set("Live readout", processId is null ? "Pitfall is closed." :
                amountsSnapshot is null ? "Waiting for gameplay values." : "Connected");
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
                foreach (var input in inputs)
                    input.Enabled = !changingCheats && (input == idols ? telemetrySnapshot?.IdolCount is not null : amountsSnapshot is not null);
                apply.Enabled = !changingCheats && processId is not null;
            }
            finally { filling = false; }
        };
        table.Disposed += (_, _) => displayCheats = null;
        displayCheats();

        NumericUpDown Number(int minimum, int maximum, string label)
        {
            int row = table.RowCount++;
            var input = new NumericUpDown { Minimum = minimum, Maximum = maximum, Width = Dips(88),
                AccessibleName = label };
            table.Controls.Add(new Label { Text = label, ForeColor = Muted, AutoSize = true }, 0, row);
            table.Controls.Add(input, 1, row);
            return input;
        }
        void SetValue(NumericUpDown input, int value)
        {
            if (!changingCheats && !changed.Contains(input) && !input.ContainsFocus)
                input.Value = Math.Clamp(value, (int)input.Minimum, (int)input.Maximum);
        }
    }

    void AddInventoryActions(TableLayoutPanel table, bool inventory)
    {
        Row(table, "Edit status");
        if (inventory)
        {
            foreach (var item in PcLiveResourceAmountService.InventoryItems)
                AddActions(item.Name, "Add", "Remove", async (pid, path, enabled) =>
                    (await PcLiveInventoryGrantService.ApplyAsync(pid, path, ShimSource, item.Id, enabled)).Message);
            Row(table, "Item selector");
            AddActions("Item selector", "Unlock", "Progression", async (pid, path, enabled) =>
                (await PcLiveInventoryGrantService.SetItemSelectorAsync(pid, path, ShimSource, enabled)).Message);
        }
        else
        {
            foreach (var move in PcLiveResourceAmountService.MoveUnlocks)
                AddActions(move.Name, "Unlock", "Lock", async (pid, path, enabled) =>
                    (await PcLiveResourceAmountService.SetMoveUnlockAsync(pid, path, move.Id, enabled)).Message);
        }

        void AddActions(string key, string yes, string no, Func<int, string, bool, Task<string>> edit)
        {
            var status = values[key];
            int row = table.GetRow(status);
            var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top, Margin = new(0) };
            table.Controls.Remove(status);
            status.Dock = DockStyle.None;
            status.MinimumSize = new(Dips(100), 0);
            actions.Controls.Add(status);
            var first = ButtonFor(yes, () => _ = RunCheatAsync((pid, path) => edit(pid, path, true)), Dips(100));
            var second = ButtonFor(no, () => _ = RunCheatAsync((pid, path) => edit(pid, path, false)), Dips(100));
            first.AccessibleName = $"{yes} {key}";
            second.AccessibleName = $"{no} {key}";
            actions.Controls.AddRange([first, second]);
            table.Controls.Add(actions, 1, row);
        }
    }

    async Task RunCheatAsync(Func<int, string, Task<string>> edit)
    {
        if (changingCheats || preparingLaunch) return;
        if (install?.IsPlausible != true)
        {
            Set("Edit status", "Choose your Pitfall folder first.");
            return;
        }
        string path = Path.Combine(install.GameDirectory, GameInstallLocation.ExecutableName);
        if (FindGameProcess(path) is not int pid)
        {
            Set("Edit status", "Start Pitfall and load into gameplay first.");
            return;
        }
        string page = route;
        changingCheats = true;
        Set("Edit status", "Applying...");
        DisplayLive();
        try
        {
            string result = await edit(pid, path);
            if (!IsDisposed && route == page) Set("Edit status", result);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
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
