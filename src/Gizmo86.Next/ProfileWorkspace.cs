using System.Globalization;
using System.Text.Json;
using Gizmo86.Core.GameProfiles;
using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop.ViewModels;
using Microsoft.Win32;

sealed partial class Workspace
{
    sealed record ProfileGameRegistryCapture(Dictionary<string, ProfileRegistryValue> Values);
    sealed record ProfileRegistryValue(string Type, string? Text, int? Kind);

    void OpenProfiles(TableLayoutPanel table)
    {
        Action refreshProfile = () => { };
        Action showSave = () => { };
        Row(table, "Active profile");
        var profiles = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(280),
            BackColor = PanelColor, ForeColor = Ink };
        Field("Profile", profiles);

        var name = new TextBox { Width = Dips(300), BackColor = PanelColor, ForeColor = Ink };
        Field("Name", name);
        var launcher = new Label { AutoSize = true, ForeColor = Ink, MaximumSize = new(Dips(800), 0) };
        Field("Game executable", launcher);

        var profileActions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top, Margin = new(0) };
        profileActions.Controls.Add(ButtonFor("New profile", () => RunProfileAction(() =>
        {
            string? newName = PromptProfileName("New profile", "Profile name:", "New profile");
            if (newName is null) return;
            CaptureActiveProfileGameSettings();
            string? sourceProfileId = activeProfile?.Id;
            string? executable = install?.IsPlausible == true
                ? Path.Combine(install.GameDirectory, GameInstallLocation.ExecutableName) : null;
            string? seedSave = executable is null ? null : GameSavePathFor(executable);
            var created = profileStore.CreateProfile(newName, executable, seedSave);
            if (sourceProfileId is not null)
            {
                foreach (string key in new[] { "gameRegistry", "displayDraft", "playerCheats" })
                    if (profileStore.GetSettingJson(sourceProfileId, key) is { } setting)
                        profileStore.SetSettingJson(created.Id, key, setting);
            }
            SwitchProfile(created.Id);
            refreshProfile();
        }), Dips(112)));
        profileActions.Controls.Add(ButtonFor("Rename", () => RunProfileAction(() =>
        {
            if (activeProfile is null) return;
            string? newName = PromptProfileName("Rename profile", "Profile name:", activeProfile.Name);
            if (newName is null) return;
            profileStore.RenameProfile(activeProfile.Id, newName);
            activeProfile = profileStore.ActiveProfile;
            refreshProfile();
        }), Dips(90)));
        profileActions.Controls.Add(ButtonFor("Choose launcher…", () => RunProfileAction(() =>
        {
            if (activeProfile is null) return;
            using var picker = new OpenFileDialog
            {
                Title = "Choose the PC game executable for this profile",
                Filter = "Pitfall executable (PITFALL The Lost Expedition.exe)|PITFALL The Lost Expedition.exe",
                FileName = GameInstallLocation.ExecutableName,
                CheckFileExists = true
            };
            if (install?.IsPlausible == true) picker.InitialDirectory = install.GameDirectory;
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            if (!string.Equals(Path.GetFileName(picker.FileName), GameInstallLocation.ExecutableName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Choose PITFALL The Lost Expedition.exe from the game folder.");
            profileStore.SetLauncherPath(activeProfile.Id, picker.FileName);
            activeProfile = profileStore.ActiveProfile;
            install = GameInstallLocation.FromRoot(Path.GetDirectoryName(picker.FileName)!);
            SaveInstallPreference();
            displayDraft = null;
            UpdateInstall();
            refreshProfile();
        }), Dips(145)));
        Field("Profile actions", profileActions);

        var saves = new ListBox { Width = Dips(430), Height = Dips(190), BackColor = PanelColor, ForeColor = Ink,
            IntegralHeight = false, DisplayMember = nameof(GizmoSaveSnapshot.Name) };
        saves.SelectedIndexChanged += (_, _) => showSave();
        Field("Saved copies", saves);
        var saveDetails = new Label { AutoSize = true, ForeColor = Muted, MaximumSize = new(Dips(900), 0) };
        Field("Save contents", saveDetails);

        var saveActions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top, Margin = new(0) };
        saveActions.Controls.Add(ButtonFor("Use on next launch", () => RunProfileAction(() =>
        {
            if (activeProfile is null || saves.SelectedItem is not GizmoSaveSnapshot selected) return;
            profileStore.SelectSave(activeProfile.Id, selected.Id);
            activeProfile = profileStore.ActiveProfile;
            refreshProfile();
        }), Dips(158)));
        saveActions.Controls.Add(ButtonFor("Capture current save", () => RunProfileAction(() =>
        {
            if (activeProfile is null || install?.IsPlausible != true || processId is not null) return;
            var saved = profileStore.CaptureCurrentGameSave(activeProfile.Id, GameSavePathFor(PitfallExecutablePath));
            if (saved is null) throw new FileNotFoundException("The game has not created Save\\save.dat yet.");
            activeProfile = profileStore.ActiveProfile;
            refreshProfile();
        }), Dips(150)));
        saveActions.Controls.Add(ButtonFor("Import save…", () => RunProfileAction(() =>
        {
            if (activeProfile is null) return;
            using var picker = new OpenFileDialog { Title = "Import a PC save.dat copy", Filter = "Pitfall save (save.dat)|save.dat|All files (*.*)|*.*", CheckFileExists = true };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            string defaultName = Path.GetFileName(Path.GetDirectoryName(picker.FileName)) is { Length: > 0 } folder
                ? $"{folder} · {Path.GetFileNameWithoutExtension(picker.FileName)}" : Path.GetFileNameWithoutExtension(picker.FileName);
            string? label = PromptProfileName("Name this save", "Saved copy name:", defaultName);
            if (label is null) return;
            profileStore.ImportSave(activeProfile.Id, picker.FileName, label);
            activeProfile = profileStore.ActiveProfile;
            refreshProfile();
        }), Dips(115)));
        saveActions.Controls.Add(ButtonFor("Export selected…", () => RunProfileAction(() =>
        {
            if (activeProfile is null || saves.SelectedItem is not GizmoSaveSnapshot selected) return;
            using var picker = new SaveFileDialog { Title = "Export save copy", Filter = "Pitfall save (save.dat)|save.dat|All files (*.*)|*.*", FileName = "save.dat", AddExtension = false };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            profileStore.ExportSave(activeProfile.Id, selected.Id, picker.FileName);
        }), Dips(120)));
        Field("Save actions", saveActions);

        profiles.SelectedIndexChanged += (_, _) =>
        {
            if (profiles.SelectedItem is not GizmoProfileSummary choice || choice.Id == activeProfile?.Id) return;
            if (processId is not null || preparingLaunch)
            {
                MessageBox.Show(this, "Close Pitfall before changing profiles.", "Profile is in use",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                refreshProfile();
                return;
            }
            try { SwitchProfile(choice.Id); refreshProfile(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
            {
                MessageBox.Show(this, error.Message, "Could not switch profile", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                refreshProfile();
            }
        };

        Row(table, "Profile storage");
        Set("Profile storage", profileStore.RootDirectory);
        Row(table, "Save handling");
        Set("Save handling", "A copy is backed up before launch. The profile gets a new auto-save after Pitfall exits.");
        Row(table, "Decoded fields");
        Set("Decoded fields", "PC save slot presence and play time are readable. Remaining slot fields and gameplay payload are preserved byte-for-byte, not guessed.");

        refreshProfile = () =>
        {
            if (IsDisposed) return;
            var entries = profileStore.Profiles.ToArray();
            profiles.BeginUpdate();
            profiles.Items.Clear();
            foreach (var entry in entries) profiles.Items.Add(entry);
            profiles.DisplayMember = nameof(GizmoProfileSummary.Name);
            profiles.SelectedItem = entries.FirstOrDefault(entry => entry.Id == activeProfile?.Id);
            profiles.Enabled = processId is null && !preparingLaunch;
            profiles.EndUpdate();
            activeProfile = profileStore.ActiveProfile;
            name.Text = activeProfile?.Name ?? "";
            launcher.Text = activeProfile?.LauncherPath is { Length: > 0 } path ? path : "Choose a Pitfall executable";
            saves.BeginUpdate();
            saves.Items.Clear();
            var savedCopies = activeProfile is null ? [] : profileStore.GetSaves(activeProfile.Id).ToArray();
            foreach (var saved in savedCopies) saves.Items.Add(saved);
            saves.SelectedItem = savedCopies.FirstOrDefault(saved => saved.Id == activeProfile?.SelectedSaveId);
            saves.Enabled = activeProfile is not null;
            saves.EndUpdate();
            foreach (Control control in profileActions.Controls) control.Enabled = processId is null && !preparingLaunch;
            foreach (Control control in saveActions.Controls)
            {
                string label = (control as Button)?.Text ?? "";
                control.Enabled = (processId is null && !preparingLaunch) || label == "Export selected…";
            }
            showSave();
        };

        showSave = () =>
        {
            if (activeProfile is null || saves.SelectedItem is not GizmoSaveSnapshot selected)
            {
                saveDetails.Text = "Choose a saved copy to inspect its four in-game slots.";
                return;
            }
            string? path = profileStore.GetSavePath(activeProfile.Id, selected.Id);
            if (path is null)
            {
                saveDetails.Text = "Saved copy is missing.";
                return;
            }
            PcSaveContainerRead decoded = PcSaveContainerReader.Read(path);
            if (!decoded.IsValid)
            {
                saveDetails.Text = decoded.Message;
                return;
            }
            string slots = string.Join("   ·   ", decoded.Slots.Select(slot =>
                slot.HasSave ? $"Slot {slot.SlotNumber}: {slot.PlayTimeText}" : $"Slot {slot.SlotNumber}: Empty"));
            string unknown = string.Join(" | ", decoded.Slots.Where(slot => slot.HasSave)
                .Select(slot => $"slot {slot.SlotNumber} raw={string.Join(',', slot.UndecodedHeaderWords.Select(value => value.ToString("X8", CultureInfo.InvariantCulture)))}"));
            saveDetails.Text = $"{slots}\n{decoded.Length:N0} bytes · SHA-256 {decoded.Sha256}\nOther header words (unmapped): {unknown}";
        };

        refreshProfile();

        void RunProfileAction(Action action)
        {
            try { action(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException)
            {
                MessageBox.Show(this, error.Message, "Profile action failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void Field(string label, Control control)
        {
            int row = table.RowCount++;
            table.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Muted, Margin = new(0, 7, 10, 7) }, 0, row);
            control.Margin = new(0, 3, 0, 3);
            table.Controls.Add(control, 1, row);
        }
    }

    static string? PromptProfileName(string title, string prompt, string initial)
    {
        using var dialog = new Form { Text = title, Width = 390, Height = 155, StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false };
        var label = new Label { Text = prompt, Left = 14, Top = 14, AutoSize = true };
        var input = new TextBox { Text = initial, Left = 14, Top = 40, Width = 345, Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right };
        var ok = new Button { Text = "Save", DialogResult = DialogResult.OK, Left = 190, Top = 78, Width = 80 };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Left = 279, Top = 78, Width = 80 };
        dialog.Controls.AddRange([label, input, ok, cancel]);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        return dialog.ShowDialog() == DialogResult.OK ? input.Text : null;
    }

    string GameSavePathFor(string executable) => Path.Combine(Path.GetDirectoryName(executable)!, "Save", "save.dat");

    void SwitchProfile(string profileId)
    {
        if (processId is not null || preparingLaunch) throw new InvalidOperationException("Close Pitfall before changing profiles.");
        CaptureActiveProfileGameSettings();
        if (activeProfile is not null && install?.IsPlausible == true)
        {
            string currentSave = GameSavePathFor(PitfallExecutablePath);
            profileStore.CaptureCurrentGameSave(activeProfile.Id, currentSave);
        }
        profileStore.SetActiveProfile(profileId);
        activeProfile = profileStore.ActiveProfile;
        install = activeProfile?.LauncherPath is { Length: > 0 } path && File.Exists(path)
            ? GameInstallLocation.FromRoot(Path.GetDirectoryName(path)!) : null;
        displayDraft = null;
        displayNotice = "";
        RestoreActiveProfileGameSettings();
        SaveInstallPreference();
        foreach (string page in pageCache.Keys.Where(page => page != "Profiles").ToArray()) InvalidatePage(page);
        UpdateInstall();
    }

    void CaptureActiveProfileGameSettings()
    {
        if (activeProfile is null || !OperatingSystem.IsWindows()) return;
        try
        {
            var capture = new AspyrGameSettingsWriter(new AspyrGameSettingsStore()).Capture();
            var values = capture.Values.ToDictionary(pair => pair.Key, pair => ToProfileValue(pair.Value), StringComparer.Ordinal);
            PersistProfileSetting("gameRegistry", new ProfileGameRegistryCapture(values));
            if (displayDraft is not null) PersistProfileSetting("displayDraft", displayDraft);
            PersistProfileSetting("playerCheats", playerCheats);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
        {
            LogPitfallEvent($"Profile settings capture failed · {error.Message}");
        }
    }

    void RestoreActiveProfileGameSettings()
    {
        if (activeProfile is null || !OperatingSystem.IsWindows()) return;
        playerCheats = ReadProfileSetting<PcLaunchCheatSelection>("playerCheats") ?? playerCheats;
        string? json = profileStore.GetSettingJson(activeProfile.Id, "gameRegistry");
        if (string.IsNullOrWhiteSpace(json))
        {
            CaptureActiveProfileGameSettings();
            return;
        }
        try
        {
            var saved = JsonSerializer.Deserialize<ProfileGameRegistryCapture>(json);
            if (saved is null) return;
            var values = saved.Values.ToDictionary(pair => pair.Key, pair => FromProfileValue(pair.Value), StringComparer.Ordinal);
            var result = new AspyrGameSettingsWriter(new AspyrGameSettingsStore())
                .RestoreCaptured(new GameRegistryCapture(values));
            if (!result.Success) LogPitfallEvent($"Profile settings restore failed · {result.Message}");
            displayDraft = ReadProfileSetting<GameSettingsDraft>("displayDraft");
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
        {
            LogPitfallEvent($"Profile settings restore failed · {error.Message}");
        }
    }

    static ProfileRegistryValue ToProfileValue(GameRegistryValue value) => value.Value switch
    {
        null => new("null", null, value.Kind is null ? null : (int)value.Kind.Value),
        int number => new("int", number.ToString(CultureInfo.InvariantCulture), value.Kind is null ? null : (int)value.Kind.Value),
        long number => new("long", number.ToString(CultureInfo.InvariantCulture), value.Kind is null ? null : (int)value.Kind.Value),
        string text => new("string", text, value.Kind is null ? null : (int)value.Kind.Value),
        _ => throw new InvalidDataException($"Registry value type {value.Value.GetType().Name} is not supported in a profile.")
    };

    static GameRegistryValue FromProfileValue(ProfileRegistryValue value)
    {
        RegistryValueKind? kind = value.Kind is int raw && Enum.IsDefined(typeof(RegistryValueKind), raw)
            ? (RegistryValueKind)raw : null;
        object? item = value.Type switch
        {
            "null" => null,
            "int" when int.TryParse(value.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) => parsed,
            "long" when long.TryParse(value.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed) => parsed,
            "string" => value.Text ?? "",
            _ => throw new InvalidDataException("A profile contains an unknown game-settings value type.")
        };
        return new GameRegistryValue(item, kind);
    }

    T? ReadProfileSetting<T>(string key)
    {
        if (activeProfile is null) return default;
        string? json = profileStore.GetSettingJson(activeProfile.Id, key);
        return string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json);
    }

    void PersistProfileSetting<T>(string key, T value)
    {
        if (activeProfile is null) return;
        profileStore.SetSettingJson(activeProfile.Id, key, JsonSerializer.Serialize(value));
    }

    void SaveInstallPreference()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Preference)!);
            File.WriteAllText(Preference, install?.Root ?? "");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    void RecoverPendingProfileSave()
    {
        PendingProfileSaveCapture? pending = profileStore.PendingCapture;
        if (pending is null) return;
        GizmoProfileSummary? pendingProfile = profileStore.Profiles.FirstOrDefault(profile => profile.Id == pending.ProfileId);
        string? executable = pendingProfile?.LauncherPath;
        if (string.IsNullOrWhiteSpace(executable) || FindGameProcess(executable) is not null) return;
        try
        {
            string? captured = profileStore.CaptureAfterExit(pending.ProfileId, pending.GameSavePath);
            if (captured is not null) LogPitfallEvent($"Recovered profile save after Pitfall had exited · {pendingProfile!.Name} · {captured}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            LogPitfallEvent($"Profile save recovery failed · {error.Message}");
        }
    }
}
