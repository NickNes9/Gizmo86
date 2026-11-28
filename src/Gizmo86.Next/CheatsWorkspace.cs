using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    bool changingCheats;
    long inventoryMutationGeneration;
    Action? displayCheats;
    Action? displayPogo;
    Action? displayInventoryOwnership;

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
        int? editProcessId = processId;
        Button? apply = null;
        foreach (var input in inputs) input.ValueChanged += (_, _) =>
        {
            if (filling || processId is null || changingCheats) return;
            ResetEditsForSession();
            changed.Add(input);
            UpdateApplyAvailability();
        };
        apply = ButtonFor("Apply edits", () => _ = RunCheatAsync(async (pid, path) =>
        {
            ResetEditsForSession();
            if (editProcessId != pid) return "Pitfall changed sessions. Enter the values again.";
            var requested = changed.ToHashSet();
            if (requested.Count == 0) return "Make an edit first.";
            var entered = inputs.ToDictionary(input => input, input => (int)input.Value);
            var messages = new List<string>();
            if (requested.Any(input => input != idols))
            {
                var live = await PcLiveResourceAmountService.ReadAsync(pid, path);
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
        var heal = ButtonFor("Heal to full", () => _ = RunCheatAsync(async (pid, path) =>
        {
            var live = await PcLiveResourceAmountService.ReadAsync(pid, path);
            if (live.Amounts is not { } amounts) return live.Message;
            if (amounts.HealthCurrent == amounts.HealthMaximum) return "Health is already full.";
            return (await PcLiveResourceAmountService.ApplyAsync(pid, path, ShimSource,
                amounts with { HealthCurrent = amounts.HealthMaximum })).Message;
        }, "Heal to full"), Dips(125));
        table.Controls.Add(heal, 1, table.RowCount++);
        Action refreshInvincibility = AddPlayerControls(table);
        Action refreshInfiniteJump = AddInfiniteJumpControl(table);

        AddMessageInput(table);
        int combatRow = table.RowCount++;
        table.Controls.Add(new Label { Text = "Combat tools", ForeColor = Muted, AutoSize = true }, 0, combatRow);
        var killAll = ButtonFor("Kill all enemies", () =>
        {
            uint levelCrc = telemetrySnapshot?.CurrentLevelCrc ?? 0;
            if (processId is null || levelCrc == 0)
            {
                Set("Edit status", "Load into gameplay before using this action.");
                return;
            }
            _ = RunCheatAsync((pid, path) => PcLaunchCheatService.RequestKillAllEnemiesAsync(
                pid, path, levelCrc), "Kill all enemies");
        }, Dips(170));
        killAll.AccessibleName = "Defeat recognized non-boss combat enemies in the current level";
        table.Controls.Add(killAll, 1, combatRow);

        displayCheats = () =>
        {
            ResetEditsForSession();
            refreshInvincibility();
            refreshInfiniteJump();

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
                UpdateApplyAvailability();
                heal.Enabled = !changingCheats && processId is not null && amountsSnapshot is not null;
                killAll.Enabled = !changingCheats && processId is not null &&
                    (telemetrySnapshot?.CurrentLevelCrc ?? 0) != 0;
            }
            finally { filling = false; }
        };
        table.Disposed += (_, _) => displayCheats = null;
        displayCheats();

        void ResetEditsForSession()
        {
            if (editProcessId == processId) return;
            changed.Clear();
            editProcessId = processId;
        }

        void UpdateApplyAvailability()
        {
            if (apply is null) return;
            apply.Enabled = !changingCheats && processId is not null && changed.Count > 0 &&
                (amountsSnapshot is not null || changed.All(input => input == idols));
        }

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
            var ownershipRefresh = new List<Action>();
            foreach (var item in PcLiveResourceAmountService.InventoryItems)
            {
                var status = values[item.Name];
                int row = table.GetRow(status);
                table.Controls.Remove(status);
                var ownedBox = new CheckBox { AutoSize = true, AutoCheck = false, ThreeState = true,
                    ForeColor = Ink, AccessibleName = $"{item.Name} ownership" };
                table.Controls.Add(ownedBox, 1, row);

                bool? Ownership()
                {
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
                    bool? owned = Ownership();
                    bool stinkRemovalPending = StinkBombRemovalIsPending(owned);
                    ownedBox.CheckState = owned switch
                    {
                        true => CheckState.Checked,
                        false => CheckState.Unchecked,
                        _ => CheckState.Indeterminate
                    };
                    ownedBox.Text = stinkRemovalPending ? "Not owned" :
                        owned switch { true => "Owned", false => "Not owned", _ => "Unknown" };
                    ownedBox.AccessibleDescription = stinkRemovalPending
                        ? "Stink Bomb is disabled in Gizmo. Pitfall may briefly re-add its hidden inventory row; the helper clears it on its next safe poll."
                        : "Changes live ownership through Pitfall's native inventory routine.";
                    ownedBox.Enabled = owned.HasValue && !changingCheats && !preparingLaunch;
                });
                ownedBox.Click += (_, _) =>
                {
                    if (Ownership() is not bool owned) return;
                    _ = RunCheatAsync(async (pid, path) =>
                    {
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
                        if (result.Success && result.State is { } state)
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
                            ownedBox.Text = state.Owned ? "Owned" : "Not owned";
                            ownedBox.Enabled = !changingCheats && !preparingLaunch;
                        }
                        return result.Message;
                    }, $"{(owned ? "Remove" : "Add")} {item.Name}");
                };
            }
            displayInventoryOwnership = () => ownershipRefresh.ForEach(update => update());
            Row(table, "Item selector");
            AddActions("Item selector", "Unlock", "Progression", async (pid, path, enabled) =>
                (await PcLiveInventoryGrantService.SetItemSelectorAsync(pid, path, ShimSource, enabled)).Message);
            displayPogo = AddPogoControl(table);
            refreshMagicCrystal = AddMagicCrystalControl(table);
            table.Disposed += (_, _) => refreshMagicCrystal = null;
            table.Disposed += (_, _) => displayPogo = null;
            table.Disposed += (_, _) => displayInventoryOwnership = null;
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

    async Task RunCheatAsync(Func<int, string, Task<string>> edit, string action = "Cheat action")
    {
        if (changingCheats || preparingLaunch) return;
        if (install?.IsPlausible != true)
        {
            Set("Edit status", "Choose your Pitfall folder first.");
            return;
        }
        string path = PitfallExecutablePath;
        if (FindGameProcess(path) is not int pid)
        {
            Set("Edit status", "Start Pitfall and load into gameplay first.");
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
            if (!IsDisposed && route == page) Set("Edit status", result);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            LogPitfallEvent($"{action} error · {error.Message}");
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
