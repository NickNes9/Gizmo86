using Gizmo86.Core.GameProfiles;
using Gizmo86.Core.GameSettings;
using Gizmo86.Desktop.ViewModels;
using Gizmo86.Next;

sealed partial class Workspace
{
    void OpenProfiles(TableLayoutPanel table)
    {
        TableLayoutPanel? sectionContent = null;
        Action refreshProfile = () => { };
        Action showSave = () => { };
        bool? lastProfileGameRunning = null;
        BeginSection("Profile");
        // Keep the selector and all profile actions on one line at compact widths.
        var profiles = new V3ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(154),
            BackColor = PanelColor, ForeColor = Ink, AccessibleName = "Active profile" };
        var profileActions = new FlowLayoutPanel { AutoSize = true, WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight, Dock = DockStyle.Top, Margin = new(0) };
        var profileButtons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false, Margin = Padding.Empty };
        profileActions.Controls.Add(profiles);
        profileActions.Controls.Add(profileButtons);
        Field("Profile", profileActions);

        var launcher = new Label { AutoSize = true, ForeColor = Ink, MaximumSize = new(Dips(900), 0) };
        Field("Game install", launcher);
        var launchPlan = ProfileLaunchPlanPresentation.CreateLaunchPlanLabel(Muted, Dips(900));
        Field("At launch", launchPlan);
        var profileStatus = new Label { AutoSize = true, ForeColor = Muted, MaximumSize = new(Dips(900), 0),
            AccessibleName = "Profile action status", UseMnemonic = false, Visible = false };
        profileStatus.TextChanged += (_, _) => profileStatus.Visible = profileStatus.Text.Length > 0;
        AddWide(profileStatus);

        var deleteConfirmation = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top,
            Margin = new(0, Dips(4), 0, Dips(6)), Visible = false, AccessibleName = "Delete profile confirmation" };
        var deletePrompt = new Label { AutoSize = true, ForeColor = V3UiTheme.Error, MaximumSize = new(Dips(680), 0),
            Margin = new(0, Dips(7), Dips(8), Dips(7)), UseMnemonic = false };
        var nameEditor = new InlineProfileNameEditor(Dips, (text, action, width) => ButtonFor(text, action, width),
            Ink, PanelColor, V3UiTheme.Error);
        var createProfile = ButtonFor("New", () =>
        {
            nameEditor.Begin("New profile", "Create", "", newName =>
            {
                if (IsPitfallRunningForAnyProfile()) throw new InvalidOperationException("Close Pitfall before creating a profile.");
                PersistActiveProfilePreferences();
                // A new profile is a clean start by design: no save snapshot,
                // gameplay history, or observations are inherited from the active profile.
                var created = profileStore.CreateProfile(newName, launcherPath: null);
                SwitchProfile(created.Id);
                profileStatus.Text = "Profile created. It starts a new game with a fresh save and no history.";
                profileStatus.ForeColor = Muted;
                refreshProfile();
            });
        }, Dips(48));
        createProfile.AccessibleName = "Create profile";
        createProfile.AccessibleDescription = "Create a separate profile with its own save, settings, cheats and statistics.";
        profileButtons.Controls.Add(createProfile);
        var renameProfile = ButtonFor("Rename", () =>
        {
            if (activeProfile is not { } profile) return;
            nameEditor.Begin("Rename profile", "Save", profile.Name, newName =>
            {
                if (IsPitfallRunningForAnyProfile()) throw new InvalidOperationException("Close Pitfall before renaming profiles.");
                if (activeProfile?.Id != profile.Id) throw new InvalidOperationException("The active profile changed. Reopen Rename to continue.");
                profileStore.RenameProfile(profile.Id, newName);
                activeProfile = profileStore.ActiveProfile;
                refreshProfile();
            });
        }, Dips(58));
        renameProfile.AccessibleName = "Rename profile";
        profileButtons.Controls.Add(renameProfile);
        var deleteProfile = ButtonFor("Delete", () =>
        {
            if (activeProfile is not { } profile) return;
            if (IsPitfallRunningForAnyProfile())
            {
                profileStatus.Text = "Close Pitfall before deleting a profile.";
                profileStatus.ForeColor = V3UiTheme.Error;
                return;
            }
            if (profileStore.Profiles.Count <= 1)
            {
                profileStatus.Text = "Keep at least one profile.";
                profileStatus.ForeColor = V3UiTheme.Error;
                return;
            }
            deletePrompt.Text = $"Delete profile “{profile.Name}”? Choose what to do with its profile data and saved copies. The save currently in the game folder is not deleted.";
            deleteConfirmation.Visible = true;
            deleteConfirmation.BringToFront();
        }, Dips(52));
        deleteProfile.AccessibleName = "Delete profile";
        deleteProfile.AccessibleDescription = "Choose whether to permanently delete this profile's saved copies or keep them in the archive.";
        profileButtons.Controls.Add(deleteProfile);
        deleteConfirmation.Controls.Add(deletePrompt);
        var deleteProfileAndData = ButtonFor("Permanently delete data", () => DeleteActiveProfile(deleteSavedData: true), Dips(202));
        deleteProfileAndData.AccessibleName = "Delete profile and permanently remove its Gizmo data and saved copies";
        deleteProfileAndData.BackColor = V3UiTheme.Danger;
        deleteProfileAndData.FlatAppearance.BorderColor = V3UiTheme.DangerBorder;
        deleteProfileAndData.FlatAppearance.MouseOverBackColor = V3UiTheme.DangerHover;
        deleteConfirmation.Controls.Add(deleteProfileAndData);
        var archiveProfileData = ButtonFor("Keep data in archive", () => DeleteActiveProfile(deleteSavedData: false), Dips(170));
        archiveProfileData.AccessibleName = "Delete profile but keep its Gizmo data and saved copies in ArchivedProfiles";
        deleteConfirmation.Controls.Add(archiveProfileData);
        var cancelDelete = ButtonFor("Cancel", () => deleteConfirmation.Visible = false, Dips(88));
        cancelDelete.AccessibleName = "Cancel profile deletion";
        deleteConfirmation.Controls.Add(cancelDelete);
        string? pendingSaveImportPath = null;
        var installActions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top, Margin = new(0) };
        installActions.Controls.Add(ButtonFor("Custom game…", () => RunProfileAction(() =>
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
            displayDraft = null;
            UpdateInstall();
            refreshProfile();
        }), Dips(145)));
        installActions.Controls.Add(ButtonFor("Use shared install", () => RunProfileAction(() =>
        {
            if (activeProfile is null) return;
            if (IsPitfallRunningForAnyProfile()) throw new InvalidOperationException("Close Pitfall before changing this profile's game path.");
            profileStore.SetLauncherPath(activeProfile.Id, "");
            activeProfile = profileStore.ActiveProfile;
            install = sharedInstall;
            displayDraft = null;
            UpdateInstall();
            refreshProfile();
        }), Dips(145)));
        AddWide(installActions);
        AddWide(nameEditor);

        AddWide(deleteConfirmation);

        BeginSection("Saved games");
        var saves = new ListBox { Width = Dips(430), Height = Dips(48), BackColor = PanelColor, ForeColor = Ink,
            IntegralHeight = false, DisplayMember = nameof(GizmoSaveSnapshot.Name) };
        bool refreshingSaves = false;
        saves.SelectedIndexChanged += (_, _) =>
        {
            showSave();
            if (refreshingSaves || activeProfile is not { } profile ||
                saves.SelectedItem is not GizmoSaveSnapshot selected || selected.Id == profile.SelectedSaveId) return;
            if (IsPitfallRunningForAnyProfile())
            {
                profileStatus.Text = "Close Pitfall before changing the active save.";
                profileStatus.ForeColor = V3UiTheme.Error;
                refreshProfile();
                return;
            }

            try
            {
                string? previousSaveId = profile.SelectedSaveId;
                SaveObservations();
                if (install?.IsPlausible == true)
                {
                    string? previousAfterCapture = profileStore.ActiveProfile?.SelectedSaveId;
                    profileStore.CaptureCurrentGameSave(profile.Id, GameSavePathFor(PitfallExecutablePath));
                    activeProfile = profileStore.ActiveProfile;
                    if (previousAfterCapture != activeProfile?.SelectedSaveId)
                        CarryProfileObservationsForward(profile.Id, previousAfterCapture, activeProfile?.SelectedSaveId);
                }
                profileStore.SelectSave(profile.Id, selected.Id);
                activeProfile = profileStore.ActiveProfile;
                if (previousSaveId != activeProfile?.SelectedSaveId) ReloadProfileObservationScope();
                profileStatus.Text = $"“{selected.Name}” is active and will be staged safely at launch.";
                profileStatus.ForeColor = Muted;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
            {
                profileStatus.Text = error.Message;
                profileStatus.ForeColor = V3UiTheme.Error;
            }
            finally { refreshProfile(); }
        };
        Field("Save", saves);
        var saveDetails = new Label { AutoSize = true, ForeColor = Muted, MaximumSize = new(Dips(900), 0) };
        Field("Slots", saveDetails);

        var saveActions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top, Margin = new(0) };
        saveActions.Controls.Add(ButtonFor("Back up current save", () => RunProfileAction(() =>
        {
            if (activeProfile is null || install?.IsPlausible != true || IsPitfallRunningForAnyProfile()) return;
            string profileId = activeProfile.Id;
            string? previousSaveId = activeProfile.SelectedSaveId;
            SaveObservations();
            var saved = profileStore.CaptureCurrentGameSave(activeProfile.Id, GameSavePathFor(PitfallExecutablePath));
            if (saved is null) throw new InvalidOperationException("There is no installed save to back up for this profile. Launch and save with this profile, or import a save file.");
            activeProfile = profileStore.ActiveProfile;
            if (previousSaveId != activeProfile?.SelectedSaveId)
            {
                CarryProfileObservationsForward(profileId, previousSaveId, activeProfile?.SelectedSaveId);
                ReloadProfileObservationScope();
            }
            refreshProfile();
        }), Dips(180)));
        saveActions.Controls.Add(ButtonFor("Import save…", () => RunProfileAction(() =>
        {
            if (activeProfile is null || nameEditor.IsEditing) return;
            using var picker = new OpenFileDialog { Title = "Import a PC save.dat copy", Filter = "Pitfall save (save.dat)|save.dat|All files (*.*)|*.*", CheckFileExists = true };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            string defaultName = Path.GetFileName(Path.GetDirectoryName(picker.FileName)) is { Length: > 0 } folder
                ? $"{folder} · {Path.GetFileNameWithoutExtension(picker.FileName)}" : Path.GetFileNameWithoutExtension(picker.FileName);
            pendingSaveImportPath = picker.FileName;
            string profileId = activeProfile.Id;
            nameEditor.Begin("Name this saved copy", "Import", defaultName, saveName =>
            {
                if (IsPitfallRunningForAnyProfile()) throw new InvalidOperationException("Close Pitfall before importing a save.");
                if (activeProfile?.Id != profileId) throw new InvalidOperationException("The active profile changed. Reopen Import save to continue.");
                string path = pendingSaveImportPath ?? throw new InvalidOperationException("Choose the save file again.");
                string? previousSaveId = activeProfile.SelectedSaveId;
                SaveObservations();
                profileStore.ImportSave(profileId, path, saveName);
                activeProfile = profileStore.ActiveProfile;
                if (previousSaveId != activeProfile?.SelectedSaveId) ReloadProfileObservationScope();
                profileStatus.Text = "Save imported and selected for this profile.";
                profileStatus.ForeColor = Muted;
                refreshProfile();
            });
        }), Dips(130)));
        saveActions.Controls.Add(ButtonFor("Export selected save…", () => RunProfileAction(() =>
        {
            if (activeProfile is null || saves.SelectedItem is not GizmoSaveSnapshot selected) return;
            using var picker = new SaveFileDialog { Title = "Export selected Pitfall save", Filter = "Pitfall save (save.dat)|save.dat|All files (*.*)|*.*", FileName = "save.dat", AddExtension = false };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            profileStore.ExportSave(activeProfile.Id, selected.Id, picker.FileName);
        }), Dips(120)));
        Field("Save actions", saveActions);
        nameEditor.EditingChanged += (_, _) =>
        {
            if (!nameEditor.IsEditing) pendingSaveImportPath = null;
            if (nameEditor.IsEditing) deleteConfirmation.Visible = false;
            UpdateNameActions(IsPitfallRunningForAnyProfile());
            deleteProfile.Enabled = !IsPitfallRunningForAnyProfile() && !nameEditor.IsEditing && profileStore.Profiles.Count > 1;
            UpdateSaveActionAvailability();
        };

        profiles.SelectedIndexChanged += (_, _) =>
        {
            if (profiles.SelectedItem is not GizmoProfileSummary choice || choice.Id == activeProfile?.Id) return;
            deleteConfirmation.Visible = false;
            if (IsPitfallRunningForAnyProfile())
            {
                profileStatus.Text = "Close Pitfall before changing profiles.";
                profileStatus.ForeColor = V3UiTheme.Error;
                refreshProfile();
                return;
            }
            try { SwitchProfile(choice.Id); nameEditor.Cancel(); refreshProfile(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
            {
                profileStatus.Text = error.Message;
                profileStatus.ForeColor = V3UiTheme.Error;
                refreshProfile();
            }
        };

        refreshProfile = () =>
        {
            if (IsDisposed) return;
            var entries = profileStore.Profiles.ToArray();
            profiles.BeginUpdate();
            profiles.Items.Clear();
            foreach (var entry in entries) profiles.Items.Add(entry);
            profiles.DisplayMember = nameof(GizmoProfileSummary.Name);
            profiles.SelectedItem = entries.FirstOrDefault(entry => entry.Id == activeProfile?.Id);
            bool gameRunning = IsPitfallRunningForAnyProfile();
            profiles.Enabled = !gameRunning;
            profiles.EndUpdate();
            activeProfile = profileStore.ActiveProfile;
            launcher.Text = activeProfile?.LauncherPath is { Length: > 0 } path
                ? path
                : sharedInstall?.IsPlausible == true
                    ? $"Shared install · {sharedInstall.Root}"
                    : "Choose a Pitfall executable";
            launchPlan.Text = BuildLaunchPlan();
            refreshingSaves = true;
            saves.BeginUpdate();
            try
            {
                saves.Items.Clear();
                var savedCopies = activeProfile is null ? [] : profileStore.GetSaves(activeProfile.Id).ToArray();
                foreach (var saved in savedCopies) saves.Items.Add(saved);
                saves.SelectedItem = savedCopies.FirstOrDefault(saved => saved.Id == activeProfile?.SelectedSaveId);
                saves.Enabled = activeProfile is not null && !gameRunning;
            }
            finally
            {
                saves.EndUpdate();
                refreshingSaves = false;
            }
            int saveRowHeight = Math.Max(1, saves.ItemHeight);
            saves.Height = Dips(8) + saveRowHeight * Math.Max(1, saves.Items.Count);
            foreach (Control control in profileActions.Controls) control.Enabled = !gameRunning;
            UpdateNameActions(gameRunning);
            deleteProfile.Enabled = !gameRunning && !nameEditor.IsEditing && entries.Length > 1;
            deleteConfirmation.Enabled = !gameRunning && activeProfile is not null;
            UpdateSaveActionAvailability();
            showSave();
            lastProfileGameRunning = gameRunning;
        };

        void ResizeProfileFields()
        {
            int fieldWidth = ProfileLaunchPlanPresentation.CalculateFieldWidth(pageHost.ClientSize.Width,
                pageHost.Padding.Horizontal, SystemInformation.VerticalScrollBarWidth, Dips(124),
                Dips(240), Dips(620));
            int actionsWidth = profileButtons.GetPreferredSize(Size.Empty).Width;
            profiles.Width = Math.Max(Dips(120), Math.Min(Dips(380), fieldWidth - actionsWidth - Dips(8)));
            saves.Width = fieldWidth;
            int wrapWidth = Math.Min(Dips(900), fieldWidth);
            var wrapSize = new Size(wrapWidth, 0);
            launcher.MaximumSize = profileStatus.MaximumSize = saveDetails.MaximumSize = wrapSize;
            ProfileLaunchPlanPresentation.SetLabelMaximumWidth(launchPlan, wrapWidth);
        }
        pageHost.SizeChanged += (_, _) => ResizeProfileFields();
        ResizeProfileFields();

        showSave = () =>
        {
            if (activeProfile is null || saves.SelectedItem is not GizmoSaveSnapshot selected)
            {
                saveDetails.Text = "";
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
            string selectedNote = selected.Id == activeProfile.SelectedSaveId
                ? "Active · used at launch."
                : "Backup · not used until selected.";
            saveDetails.Text = $"{selectedNote}\n{slots}";
        };

        void UpdateNameActions(bool gameRunning)
        {
            createProfile.Enabled = !gameRunning && !nameEditor.IsEditing;
            renameProfile.Enabled = !gameRunning && !nameEditor.IsEditing && activeProfile is not null;
            deleteProfile.Enabled = !gameRunning && !nameEditor.IsEditing && profileStore.Profiles.Count > 1;
        }

        void UpdateProfileSessionAvailability(bool gameRunning)
        {
            if (lastProfileGameRunning == gameRunning) return;
            bool exited = lastProfileGameRunning == true && !gameRunning;
            lastProfileGameRunning = gameRunning;
            if (exited)
            {
                // The exit watcher captures the profile's changed save before the
                // next UI pulse. Rebuild the save list and slot times from that
                // committed snapshot as soon as the game is confirmed closed.
                refreshProfile();
                return;
            }
            profiles.Enabled = !gameRunning;
            foreach (Control control in profileActions.Controls) control.Enabled = !gameRunning;
            saves.Enabled = activeProfile is not null && !gameRunning;
            UpdateNameActions(gameRunning);
            deleteProfile.Enabled = !gameRunning && !nameEditor.IsEditing && profileStore.Profiles.Count > 1;
            deleteConfirmation.Enabled = !gameRunning && activeProfile is not null;
            UpdateSaveActionAvailability();
        }

        updateProfileSessionAvailability = UpdateProfileSessionAvailability;
        table.Disposed += (_, _) => updateProfileSessionAvailability = null;
        refreshProfile();

        void DeleteActiveProfile(bool deleteSavedData)
        {
            if (activeProfile is not { } profile) return;
            RunProfileAction(() =>
            {
                if (IsPitfallRunningForAnyProfile()) throw new InvalidOperationException("Close Pitfall before deleting a profile.");
                if (profileStore.Profiles.Count <= 1) throw new InvalidOperationException("Keep at least one profile.");
                PersistActiveProfilePreferences();
                SaveObservations();
                string? archive = profileStore.DeleteProfile(profile.Id, deleteSavedData);
                activeProfile = profileStore.ActiveProfile;
                install = activeProfile?.LauncherPath is { Length: > 0 } path && File.Exists(path)
                    ? GameInstallLocation.FromRoot(Path.GetDirectoryName(path)!) : sharedInstall;
                displayDraft = null;
                LoadActiveProfilePreferences();
                LoadProfileRouteTrace();
                ReloadProfileObservationScope();
                foreach (string page in pageCache.Keys.Where(page => page != SettingsPageCatalog.GameAndProfiles).ToArray()) InvalidatePage(page);
                UpdateInstall();
                deleteConfirmation.Visible = false;
                refreshProfile();
                profileStatus.Text = deleteSavedData
                    ? archive is null
                        ? "Profile and its saved copies were removed."
                        : $"Profile removed. Some files could not be deleted; data was kept in {Path.GetFileName(archive)}."
                    : archive is null
                        ? "Profile removed. It had no saved-data folder to archive."
                        : $"Profile removed. Its saved data is kept in ArchivedProfiles\\{Path.GetFileName(archive)}.";
                profileStatus.ForeColor = Muted;
            });
        }

        void RunProfileAction(Action action)
        {
            try
            {
                action();
                if (profileStatus.ForeColor == V3UiTheme.Error)
                {
                    profileStatus.Text = "Profile action completed.";
                    profileStatus.ForeColor = Muted;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException)
            {
                profileStatus.Text = error.Message;
                profileStatus.ForeColor = V3UiTheme.Error;
            }
        }

        void UpdateSaveActionAvailability()
        {
            bool gameRunning = IsPitfallRunningForAnyProfile();
            foreach (Control control in saveActions.Controls)
            {
                string label = (control as Button)?.Text ?? "";
                control.Enabled = (!gameRunning || label == "Export selected save…") && !nameEditor.IsEditing;
            }
        }

        string BuildLaunchPlan()
        {
            if (activeProfile is null) return "Choose a profile before launching.";
            var selectedSave = activeProfile.SelectedSaveId is { } selectedId
                ? profileStore.GetSaves(activeProfile.Id).FirstOrDefault(save => save.Id == selectedId)
                : null;
            string savePlan = activeProfile.SelectedSaveId is not null
                ? selectedSave is null
                    ? "Selected profile save is missing; launch is blocked until it is restored or changed."
                    : $"Profile save “{selectedSave.Name}” stages on launch; the install save is backed up."
                : "Uses the save stored in the selected game folder.";
            ProfileNativeLaunchOverrides overrides = ReadProfileSetting<ProfileNativeLaunchOverrides>("nativeLaunchOverrides")
                ?? new ProfileNativeLaunchOverrides(false, false);
            return ProfileLaunchPlanPresentation.Describe(PitfallExecutablePath, savePlan,
                overrides.DisplaySettings, overrides.Controls, playerCheats.SelectedCount);
        }

        void Field(string label, Control control)
        {
            AddV3Field(sectionContent ?? table, label, control);
        }

        void BeginSection(string title)
        {
            sectionContent = CreateV3SectionContent();
            AddV3Section(table, title, sectionContent);
        }

        void AddWide(Control control)
        {
            var target = sectionContent ?? table;
            int row = target.RowCount++;
            target.Controls.Add(control, 0, row);
            target.SetColumnSpan(control, target.ColumnCount);
            control.Margin = new Padding(0, Dips(4), 0, Dips(4));
        }
    }

    string GameSavePathFor(string executable) => Path.Combine(Path.GetDirectoryName(executable)!, "Save", "save.dat");

    void SwitchProfile(string profileId)
    {
        if (IsPitfallRunningForAnyProfile()) throw new InvalidOperationException("Close Pitfall before changing profiles.");
        string? outgoingProfileId = activeProfile?.Id;
        string? previousSaveId = activeProfile?.SelectedSaveId;
        PersistActiveProfilePreferences();
        SaveObservations();
        ProfileSaveSwitchResult switched = profileStore.SwitchProfileAndStageSave(
            profileId, gameRunning: IsPitfallRunningForAnyProfile(), sharedLauncherPath: SharedPitfallExecutablePath);
        if (outgoingProfileId is not null &&
            profileStore.Profiles.FirstOrDefault(profile => profile.Id == outgoingProfileId) is { } outgoing &&
            previousSaveId != outgoing.SelectedSaveId)
        {
            CarryProfileObservationsForward(outgoingProfileId, previousSaveId, outgoing.SelectedSaveId);
            CarryMapProgressForward(outgoingProfileId, previousSaveId, outgoing.SelectedSaveId);
        }
        if (!switched.Success) throw new InvalidOperationException(switched.Message);
        activeProfile = profileStore.ActiveProfile;
        install = activeProfile?.LauncherPath is { Length: > 0 } path && File.Exists(path)
            ? GameInstallLocation.FromRoot(Path.GetDirectoryName(path)!) : sharedInstall;
        displayDraft = null;
        LoadActiveProfilePreferences();
        LoadProfileRouteTrace();
        ReloadProfileObservationScope();
        foreach (string page in pageCache.Keys.Where(page => page != SettingsPageCatalog.GameAndProfiles).ToArray()) InvalidatePage(page);
        UpdateInstall();
        Set("Status", switched.Message);
    }

    void PersistActiveProfilePreferences()
    {
        if (activeProfile is null) return;
        // Display and control edits persist at the point of change. Do not turn a
        // read-only draft loaded from the shared game settings into a launch override
        // just because the user switches profiles.
        PersistProfileSetting("playerCheats", playerCheats);
    }

    void MarkNativeLaunchOverride(bool displaySettings = false, bool controls = false)
    {
        if (activeProfile is null) return;
        var current = ReadProfileSetting<ProfileNativeLaunchOverrides>("nativeLaunchOverrides")
            ?? new ProfileNativeLaunchOverrides(false, false);
        PersistProfileSetting("nativeLaunchOverrides", current with
        {
            DisplaySettings = current.DisplaySettings || displaySettings,
            Controls = current.Controls || controls
        });
    }

    void LoadActiveProfilePreferences()
    {
        // Comparison data belongs to the outgoing profile, even after its page is disposed.
        speedrunRoute = [];
        speedrunReferenceByCrc.Clear();
        speedrunReferenceByName.Clear();
        speedrunComComparison = null;
        speedrunComComparisonActive = false;
        speedrunComparisonProvenance = null;
        speedrunComparisonTimingBasis = null;
        if (activeProfile is null) return;
        playerCheats = ReadProfileSetting<PcLaunchCheatSelection>("playerCheats") ?? DefaultPlayerCheats;
        displayDraft = ReadProfileSetting<GameSettingsDraft>("displayDraft");
    }

    T? ReadProfileSetting<T>(string key)
    {
        if (activeProfile is null) return default;
        return profileSettings.Load<T>(activeProfile.Id, key);
    }

    void PersistProfileSetting<T>(string key, T value)
    {
        if (activeProfile is null) return;
        profileSettings.Save(activeProfile.Id, key, value);
    }

    bool IsPitfallRunningForAnyProfile()
    {
        if (processId is not null || preparingLaunch) return true;
        return IsProfileGameProcessRunning();
    }

    bool IsProfileGameProcessRunning()
    {
        IEnumerable<string> executablePaths = profileStore.Profiles
            .Where(profile => !string.IsNullOrWhiteSpace(profile.LauncherPath))
            .Select(profile => profile.LauncherPath)
            .Append(SharedPitfallExecutablePath)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return executablePaths.Any(path => InspectGameProcess(path).MayBeRunning);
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
        if (string.IsNullOrWhiteSpace(executable))
        {
            string? saveDirectory = Path.GetDirectoryName(pending.GameSavePath);
            string? gameDirectory = saveDirectory is null ? null : Path.GetDirectoryName(saveDirectory);
            if (!string.IsNullOrWhiteSpace(gameDirectory))
                executable = Path.Combine(gameDirectory, GameInstallLocation.ExecutableName);
        }
        if (string.IsNullOrWhiteSpace(executable) || InspectGameProcess(executable).MayBeRunning) return;
        try
        {
            string? previousSaveId = pendingProfile?.SelectedSaveId;
            string? captured = profileStore.CaptureAfterExit(pending.ProfileId, pending.GameSavePath);
            if (captured is not null)
            {
                GizmoProfileSummary? recovered = profileStore.Profiles.FirstOrDefault(profile => profile.Id == pending.ProfileId);
                CarryProfileObservationsForward(pending.ProfileId, previousSaveId, recovered?.SelectedSaveId);
                if (activeProfile?.Id == pending.ProfileId) activeProfile = profileStore.ActiveProfile;
                LogPitfallEvent($"Recovered profile save after Pitfall had exited · {pendingProfile!.Name} · {captured}");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            LogPitfallEvent($"Profile save recovery failed · {error.Message}");
        }
    }

    void CapturePendingProfileSaveForExitedGame(string executable)
    {
        PendingProfileSaveCapture? pending = profileStore.PendingCapture;
        if (pending is null || !string.Equals(Path.GetFullPath(pending.GameSavePath),
                GameSavePathFor(executable), StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            GizmoProfileSummary? before = profileStore.Profiles.FirstOrDefault(profile => profile.Id == pending.ProfileId);
            bool isActive = activeProfile?.Id == pending.ProfileId;
            if (isActive) SaveObservations();
            string? captured = profileStore.CaptureAfterExit(pending.ProfileId, pending.GameSavePath);
            if (captured is null) return;
            GizmoProfileSummary? after = profileStore.Profiles.FirstOrDefault(profile => profile.Id == pending.ProfileId);
            if (isActive && before?.SelectedSaveId != after?.SelectedSaveId)
            {
                activeProfile = profileStore.ActiveProfile;
                CarryProfileObservationsForward(pending.ProfileId, before?.SelectedSaveId, after?.SelectedSaveId);
                ReloadProfileObservationScope();
            }
            string profileName = profileStore.Profiles.FirstOrDefault(profile => profile.Id == pending.ProfileId)?.Name
                ?? pending.ProfileId;
            LogPitfallEvent($"Profile save captured · {profileName} · {captured}");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            LogPitfallEvent($"Profile save capture failed · {error.Message}");
        }
    }

    void RecoverPendingProfileNativeSettings()
    {
        string journalPath = Path.Combine(profileStore.RootDirectory, "native-settings-launch.json");
        if (!ProfileNativeSettingsTransaction.TryRecoverPending(new AspyrGameSettingsWriter(), journalPath,
            (executable, _) => InspectGameProcess(executable).MayBeRunning, out var result)) return;
        LogPitfallEvent(result.Success
            ? $"Profile native settings recovery · {result.Message}"
            : $"Profile native settings recovery pending · {result.Message}");
    }
}

/// <summary>Single in-page name prompt shared by New and Rename; it never opens a window.</summary>
internal sealed class InlineProfileNameEditor : TableLayoutPanel
{
    private readonly Label title;
    private readonly TextBox input;
    private readonly Button submit;
    private readonly Label error;
    private Action<string>? save;
    private bool submitting;

    public InlineProfileNameEditor(Func<int, int> scale, Func<string, Action, int, Button> makeButton,
        Color ink, Color background, Color errorColor)
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        ColumnCount = 1;
        RowCount = 3;
        Dock = DockStyle.Top;
        Margin = new Padding(0, scale(4), 0, scale(8));
        Padding = new Padding(scale(8));
        BackColor = background;
        AccessibleName = "Profile name editor";
        AccessibleRole = AccessibleRole.Grouping;
        Visible = false;

        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        title = new Label { AutoSize = true, ForeColor = ink, TextAlign = ContentAlignment.MiddleLeft,
            Font = V3UiTheme.CreateFont(10.5f, FontStyle.Bold, clean: true),
            Margin = new(0, 0, 0, scale(4)) };
        input = new V3TextBox { AccessibleName = "Profile name", PlaceholderText = "Enter a profile name",
            Width = scale(260), Height = scale(36), AutoSize = false,
            Font = V3UiTheme.CreateFont(10.5f, clean: true), MaxLength = 64,
            Margin = new(0, 0, scale(8), 0) };
        submit = makeButton("Create", Submit, scale(76));
        var cancel = makeButton("Cancel", Cancel, scale(76));
        submit.Height = cancel.Height = input.Height;
        var line = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true,
            Dock = DockStyle.Top, Margin = new(0), AccessibleName = "Profile name and actions"
        };
        line.Controls.AddRange([input, submit, cancel]);
        error = new Label
        {
            AutoSize = true, ForeColor = errorColor, MaximumSize = new(scale(380), 0),
            AccessibleName = "Profile name error", Visible = false, Margin = new(0, scale(2), 0, 0)
        };
        Controls.Add(title, 0, 0);
        Controls.Add(line, 0, 1);
        Controls.Add(error, 0, 2);
        input.TextChanged += (_, _) => ShowError(null);
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Enter or Keys.Escape) e.IsInputKey = true;
        };
        input.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.Enter or Keys.Escape) || !IsEditing) return;
            e.Handled = e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.Enter) Submit();
            else Cancel();
        };
    }

    public bool IsEditing => save is not null;
    public event EventHandler? EditingChanged;

    public bool Begin(string heading, string buttonLabel, string initial, Action<string> commit)
    {
        if (IsEditing) return false;
        save = commit;
        title.Text = heading;
        submit.Text = buttonLabel;
        input.Text = initial;
        ShowError(null);
        Visible = true;
        EditingChanged?.Invoke(this, EventArgs.Empty);
        input.Focus();
        input.SelectAll();
        return true;
    }

    public void Cancel()
    {
        if (!IsEditing || submitting) return;
        save = null;
        Visible = false;
        input.Clear();
        ShowError(null);
        EditingChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape && IsEditing)
        {
            Cancel();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void Submit()
    {
        if (save is not { } commit || submitting) return;
        string name = input.Text.Trim();
        if (name.Length is < 1 or > 64)
        {
            ShowError("Use a name between 1 and 64 characters.");
            input.Focus();
            return;
        }
        submitting = true;
        try { commit(name); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException or InvalidOperationException)
        {
            ShowError(failure.Message);
            input.Focus();
            return;
        }
        finally { submitting = false; }
        Cancel();
    }

    private void ShowError(string? message)
    {
        error.Text = message ?? "";
        error.Visible = !string.IsNullOrEmpty(message);
    }
}
