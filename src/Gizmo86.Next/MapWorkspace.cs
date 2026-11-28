using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;
using Gizmo86.Core.Previews;
using Gizmo86.Core.GameSettings;
using Gizmo86.Core.Textures;
using Gizmo86.Desktop.ViewModels;

sealed partial class Workspace
{
    Action? displayMap;

    void OpenMap()
    {
        pageHost.AutoScroll = false;
        var host = pageHost;
        var map = MapData.Read();
        var checker = new EntranceChecker();
        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        var level = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(235), AccessibleName = "Level" };
        var entrance = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = Dips(250),
            DropDownWidth = Dips(425), AccessibleName = "Level entrance" };
        var switchLevel = ButtonFor("Switch Level", null, Dips(115));
        switchLevel.Enabled = false;
        var graph = new LevelMapCanvas(map) { Dock = DockStyle.Fill, Font = Font };
        var mapProgressSummary = new Label { Dock = DockStyle.Bottom, AutoSize = false, Height = Dips(46),
            ForeColor = Accent, BackColor = PanelColor, Padding = new(8, 4, 4, 2), TextAlign = ContentAlignment.MiddleLeft,
            AccessibleName = "Visited-level coverage and manually marked completion by world map area" };
        var localMap = new LiveLocalMapCanvas { Dock = DockStyle.Fill, Font = Font };
        var mapTabs = new TabControl { Dock = DockStyle.Fill, AccessibleName = "World and local maps" };
        var worldTab = new TabPage("World") { BackColor = BackColor };
        var localTab = new TabPage("Local") { BackColor = BackColor };
        var localHost = new Panel { Dock = DockStyle.Fill, BackColor = BackColor };
        var localToolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight, BackColor = BackColor, Padding = new Padding(4, 2, 4, 2)
        };
        var localFit = ButtonFor("Fit playable area", localMap.FitMap, Dips(128));
        var localCrop = new CheckBox
        {
            Text = "Crop to collision bounds", AutoSize = true, Checked = true, ForeColor = Ink,
            FlatStyle = FlatStyle.Flat, BackColor = PanelColor, UseVisualStyleBackColor = false,
            Margin = new Padding(6, 9, 4, 4), AccessibleName = "Crop local map to playable bounds"
        };
        var heightCaption = new Label { Text = "Z cut", AutoSize = true, ForeColor = Muted, Margin = new Padding(8, 9, 0, 0) };
        var heightCut = new TrackBar
        {
            Minimum = 0, Maximum = 1000, Value = 1000, TickStyle = TickStyle.None,
            AutoSize = false, Height = Dips(30), Width = Dips(220), Enabled = false,
            AccessibleName = "Geometry height cut; player and location markers remain visible"
        };
        var heightValue = new Label { Text = "—", AutoSize = true, ForeColor = Ink, Margin = new Padding(3, 9, 4, 0) };
        var showRequirements = new CheckBox { Text = "Requirement badges", AutoSize = true, Checked = true,
            ForeColor = Ink, Margin = new Padding(8, 9, 4, 4), AccessibleName = "Show known item and skill requirement badges" };
        var selectedPinInfo = new Label { AutoSize = true, ForeColor = Accent, Margin = new(6, 9, 4, 0),
            UseMnemonic = false, AccessibleName = "Selected map location" };
        LocalMapPin? selectedPin = null;
        int pinCheckGeneration = 0;
        var checkLiveTarget = ButtonFor("Check live target", null, Dips(132));
        checkLiveTarget.Visible = false;
        checkLiveTarget.Enabled = false;
        var teleportPin = ButtonFor("Teleport to pin", null, Dips(118));
        teleportPin.Visible = false;
        teleportPin.Enabled = false;
        var liveTargetInfo = new Label { AutoSize = true, ForeColor = Muted, Margin = new(6, 9, 4, 0),
            UseMnemonic = false, AccessibleName = "Live map target status" };
        localMap.PinSelectionChanged += pin =>
        {
            selectedPin = pin;
            ++pinCheckGeneration;
            liveTargetInfo.Text = "";
            selectedPinInfo.Text = pin is null ? "" : FormattableString.Invariant(
                $"{pin.Label}   X {pin.Position.X:0.00}   Y {pin.Position.Y:0.00}   Z {pin.Position.Z:0.00}") +
                (pin?.Requirement is { HasRequirement: true } requirement ? $"   ·   Needs {requirement.BadgeText}" : "");
            checkLiveTarget.Visible = pin is { EntityId: not 0, Kind: PcPlacementKind.Explorer or
                PcPlacementKind.Shaman or PcPlacementKind.Idol or PcPlacementKind.GoldIdol };
            teleportPin.Visible = pin is { EntityId: not 0, Kind: PcPlacementKind.Explorer or PcPlacementKind.Shaman or
                PcPlacementKind.Idol or PcPlacementKind.GoldIdol };
            displayMap?.Invoke();
        };
        localToolbar.Controls.AddRange([localFit, localCrop, heightCaption, heightCut, heightValue, showRequirements, selectedPinInfo,
            checkLiveTarget, teleportPin, liveTargetInfo]);
        localHost.Controls.Add(localMap);
        localHost.Controls.Add(localToolbar);
        localToolbar.BringToFront();
        worldTab.Controls.Add(graph);
        worldTab.Controls.Add(mapProgressSummary);
        localTab.Controls.Add(localHost);
        mapTabs.TabPages.AddRange([worldTab, localTab]);
        var fit = ButtonFor("Fit map", graph.Fit, Dips(85));
        var markComplete = ButtonFor("Mark complete", null, Dips(138));
        markComplete.Enabled = false;
        markComplete.AccessibleName = "Mark the selected level complete for the active Gizmo profile and save";
        bool followCurrent = true;
        var locate = ButtonFor("Find Harry", () =>
        {
            if (graph.Current is not { } node) return;
            followCurrent = true;
            level.SelectedItem = node;
            graph.FocusNode(node);
        }, Dips(110));
        var community = new CheckBox { Text = "Route leads", AutoSize = true, ForeColor = Ink, Margin = new(8, 9, 4, 4) };
        toolbar.Controls.AddRange([level, entrance, switchLevel, locate, fit, markComplete, community]);
        var details = new TextBox
        {
            Dock = DockStyle.Bottom, Height = Dips(125), Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Vertical, BackColor = PanelColor, ForeColor = Ink, BorderStyle = BorderStyle.None,
            AccessibleName = "Level details"
        };
        var checkerBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true };
        var entranceName = new TextBox { Width = Dips(220), MaxLength = 100, PlaceholderText = "Name this entrance",
            AccessibleName = "Entrance name", Margin = new(3, 8, 3, 3), Enabled = false };
        var saveName = ButtonFor("Save name", null, Dips(90));
        var copyReport = ButtonFor("Copy entrance report", null, Dips(155));
        saveName.Enabled = copyReport.Enabled = false;
        checkerBar.Controls.AddRange([entranceName, saveName, copyReport]);
        var current = new Label { Dock = DockStyle.Top, AutoSize = true, ForeColor = Accent, Padding = new(0, 4, 0, 6) };
        var status = new Label
        {
            Dock = DockStyle.Top, AutoSize = true, ForeColor = Muted, Padding = new(0, 4, 0, 6),
            Text = "Choose a destination and an entrance. Green arrows: observed exits · Red: crash observed"
        };
        host.Controls.Add(mapTabs);
        host.Controls.Add(details);
        host.Controls.Add(checkerBar);
        host.Controls.Add(status);
        host.Controls.Add(toolbar);
        host.Controls.Add(current);
        var levels = map.Nodes.Where(n => n.IsLevel).OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        level.Items.AddRange(levels);
        entrance.Items.Add("Choose a level first");
        entrance.SelectedIndex = 0;
        entrance.Enabled = false;
        bool switching = false;
        string levelDetails = "";
        var objectiveCountsByLevel = new Dictionary<string, LevelObjectiveTotals>(StringComparer.OrdinalIgnoreCase);
        string requestedLocalMapId = "";
        LevelMapNode? selectedLocalNode = null;
        bool checkingPin = false;
        teleportPin.Click += async (_, _) =>
        {
            if (checkingPin || !teleportPin.Enabled || selectedPin is not { } pin ||
                selectedLocalNode is not { } node || processId is not int pid || install is not { } location)
                return;
            uint crc = node.Crc;
            int capturedVisit = visit;
            int generation = pinCheckGeneration;
            checkingPin = true;
            liveTargetInfo.Text = "Checking target and requesting the teleport…";
            try
            {
                string executable = PitfallExecutablePath;
                string result = await PcMapTeleportService.TeleportToPinAsync(pid, executable, ShimSource,
                    crc, pin.EntityId, pin.Kind, pin.Position);
                if (!localMap.IsDisposed && generation == pinCheckGeneration && processId == pid &&
                    visit == capturedVisit && mapWorldCrc == crc && !mapFrontEnd && ReferenceEquals(install, location))
                {
                    liveTargetInfo.Text = result;
                    LogPitfallEvent($"Map teleport · {node.Name} · {pin.Label} · {result}");
                }
            }
            finally
            {
                checkingPin = false;
                if (!localMap.IsDisposed) displayMap?.Invoke();
            }
        };
        checkLiveTarget.Click += async (_, _) =>
        {
            if (checkingPin || !checkLiveTarget.Enabled || selectedPin is not { } pin ||
                selectedLocalNode is not { } node || processId is not int pid || install is not { } location)
                return;
            uint crc = node.Crc;
            int capturedVisit = visit;
            int generation = pinCheckGeneration;
            checkingPin = true;
            checkLiveTarget.Enabled = false;
            liveTargetInfo.Text = "Checking loaded level…";
            try
            {
                string executable = PitfallExecutablePath;
                var result = await PcLaunchCheatService.FindLevelEntityAsync(pid, executable, crc, pin.EntityId, pin.Kind);
                if (!localMap.IsDisposed && generation == pinCheckGeneration && processId == pid &&
                    visit == capturedVisit && mapWorldCrc == crc && !mapFrontEnd && ReferenceEquals(install, location))
                {
                    liveTargetInfo.Text = result.Message;
                    if (result.Details is PcLevelEntityObservation entity)
                    {
                        string position = entity.LiveCharacterPosition is { } xyz
                            ? FormattableString.Invariant($" · live X {xyz.X:0.00} Y {xyz.Y:0.00} Z {xyz.Z:0.00}")
                            : "";
                        liveTargetInfo.Text += position;
                        LogPitfallEvent($"Map target · {node.Name} · {pin.Label} · {result.Message} · vtable {entity.VtableAddress}{position}");
                    }
                }
            }
            finally
            {
                checkingPin = false;
                if (!localMap.IsDisposed) displayMap?.Invoke();
            }
        };
        CancellationTokenSource? localMapLoad = null;
        host.Disposed += (_, _) =>
        {
            localMapLoad?.Cancel();
            localMapLoad?.Dispose();
        };
        float minMapHeight = 0, maxMapHeight = 0;
        localCrop.CheckedChanged += (_, _) => localMap.SetCropToPlayableArea(localCrop.Checked);
        showRequirements.CheckedChanged += (_, _) => localMap.SetShowRequirementBadges(showRequirements.Checked);
        heightCut.ValueChanged += (_, _) =>
        {
            if (!heightCut.Enabled || heightValue.IsDisposed) return;
            float z = minMapHeight + (maxMapHeight - minMapHeight) * (heightCut.Value / 1000f);
            heightValue.Text = z.ToString("0.00", CultureInfo.InvariantCulture);
            localMap.SetHeightCut(z);
        };
        localMap.SurfaceLoaded += (minimum, maximum, hasCollisionBounds) =>
        {
            localMap.SetCollectedIdols(graph.Selected is { IsLevel: true } displayed
                ? ReadMapProgress().CollectedIdols(displayed.Crc) : []);
            minMapHeight = minimum;
            maxMapHeight = maximum;
            heightCut.Enabled = float.IsFinite(minimum) && float.IsFinite(maximum) && maximum > minimum;
            localCrop.Checked = hasCollisionBounds;
            localCrop.Enabled = hasCollisionBounds;
            int midpointPosition = heightCut.Minimum + (heightCut.Maximum - heightCut.Minimum) / 2;
            float midpointZ = minimum + (maximum - minimum) / 2f;
            heightCut.Value = midpointPosition;
            heightValue.Text = midpointZ.ToString("0.00", CultureInfo.InvariantCulture);
            localMap.SetHeightCut(midpointZ);
            localFit.Text = hasCollisionBounds ? "Fit playable area" : "Fit full map";
        };
        void RequestLocalPreview(LevelMapNode node)
        {
            if (!node.IsLevel || requestedLocalMapId == node.Id && localMap.LoadedMapId == node.Id && localMap.HasSurface) return;
            requestedLocalMapId = node.Id;
            localMapLoad?.Cancel();
            localMapLoad?.Dispose();
            if (install is not { IsPlausible: true } location)
            {
                localMap.SetLoading(node.Id, node.Name, "Choose the installed Pitfall folder to load local level maps.");
                return;
            }
            localMap.SetLoading(node.Id, node.Name, "Loading local level data…");
            localMapLoad = new CancellationTokenSource();
            _ = LoadLocalLevelMapAsync(localMap, node, location.GameDirectory, localMapLoad.Token);
        }
        switchLevel.Click += (_, _) => _ = SwitchLevelAsync();
        community.CheckedChanged += (_, _) => { graph.ShowCommunity = community.Checked; graph.Invalidate(); };
        markComplete.Click += (_, _) =>
        {
            if (graph.Selected is not { IsLevel: true } node) return;
            bool complete = !ReadMapProgress().IsComplete(node.Crc);
            if (!SetMapLevelComplete(node.Crc, complete))
            {
                status.Text = "Could not save this level's completion marker. Check the profile data folder.";
                RefreshExplorationDisplay();
                return;
            }
            status.Text = complete ? $"Marked {node.Name} complete for this profile/save." :
                $"Removed the completion marker for {node.Name}.";
            RefreshExplorationDisplay();
        };

        void DisplayEntranceList()
        {
            if (graph.Selected is not { IsLevel: true } node) return;
            string report = checker.Report(node, entrance.Items.OfType<NumberedEntrance>(), Text);
            details.Text = $"{report}{Environment.NewLine}{Environment.NewLine}{levelDetails}";
        }

        string BuildLevelProgressDetails(LevelMapNode node)
        {
            MapProgressSnapshot progress = ReadMapProgress();
            bool entered = progress.HasVisited(node.Crc);
            bool completed = progress.IsComplete(node.Crc);
            string levelProgress = $"Visited: {(entered ? "yes" : "no")} · Level completion: {(completed ? "100% · manually marked complete" : "0% · not marked complete")}";
            string binding = activeProfile is null ? "profile" : activeProfile.SelectedSaveId is null
                ? $"profile {activeProfile.Name}"
                : $"{activeProfile.Name} · selected save";
            string idolText;
            string npcText;
            if (objectiveCountsByLevel.TryGetValue(node.Id, out LevelObjectiveTotals? counts) && counts.Readable)
            {
                long gained = progress.ObservedIdolValue(node.Crc);
                idolText = $"Observed idol-balance gain: {gained}/{counts.IdolValueUnits} target value units · sampled balance, not pickup flags · {counts.RegularIdols} regular + {counts.GoldIdolLocations} gold locations (gold = five)";
                npcText = $"Explorer locations: {counts.Explorers} · Shaman locations: {counts.Shamans}";
            }
            else
            {
                string reason = objectiveCountsByLevel.TryGetValue(node.Id, out counts) ? counts.Note : "scanning installed level data";
                idolText = $"Idols: placement count unavailable · {reason}";
                npcText = "Explorer/Shaman placement counts unavailable until this level data is readable.";
            }
            string areaText = map.AreaSetsByLevel.TryGetValue(node.Id, out string[]? sets)
                ? "Map-area coverage: " + string.Join(", ", sets.Select(set => $"{set} ({AreaProgress(set)})"))
                : "Map area: no installed PC map-set record";
            string warning = progress.Warning.Length > 0 ? $"\r\nProgress save warning: {progress.Warning}" : "";
            return $"{levelProgress} · tracked for {binding}\r\n{idolText}\r\n{npcText}\r\n{areaText}\r\nCompletion is a Gizmo profile/save marker; Pitfall's own per-level completion flags are not decoded yet. Idol balance gains are sampled, not pickup flags." + warning;
        }

        string AreaProgress(string mapSet)
        {
            LevelMapNode[] members = map.Nodes.Where(node => node.IsLevel &&
                map.AreaSetsByLevel.TryGetValue(node.Id, out string[]? sets) && sets.Contains(mapSet, StringComparer.OrdinalIgnoreCase))
                .DistinctBy(node => node.Id, StringComparer.OrdinalIgnoreCase).ToArray();
            if (members.Length == 0) return "0/0 · 0%";
            MapProgressSnapshot progress = ReadMapProgress();
            int visited = members.Count(node => progress.HasVisited(node.Crc));
            int completed = members.Count(node => progress.IsComplete(node.Crc));
            return $"visited {visited}/{members.Length} ({visited * 100 / members.Length}%) · complete {completed}/{members.Length} ({completed * 100 / members.Length}%)";
        }

        void UpdateCompletionButton()
        {
            if (graph.Selected is not { IsLevel: true } selected)
            {
                markComplete.Enabled = false;
                markComplete.Text = "Mark complete";
                return;
            }
            bool completed = ReadMapProgress().IsComplete(selected.Crc);
            markComplete.Enabled = true;
            markComplete.Text = completed ? "Mark incomplete" : "Mark complete";
            markComplete.AccessibleName = completed
                ? $"Remove the completion marker from {selected.Name} for the active Gizmo profile and save"
                : $"Mark {selected.Name} complete for the active Gizmo profile and save";
        }

        void RefreshExplorationDisplay()
        {
            MapProgressSnapshot progress = ReadMapProgress();
            graph.ExploredLevelIds = new HashSet<string>(levels.Where(node => progress.HasVisited(node.Crc))
                .Select(node => node.Id), StringComparer.OrdinalIgnoreCase);
            graph.CompletedLevelIds = new HashSet<string>(levels.Where(node => progress.IsComplete(node.Crc))
                .Select(node => node.Id), StringComparer.OrdinalIgnoreCase);
            graph.Invalidate();
            mapProgressSummary.Text = "Visited and complete · " + string.Join("     ", new[] { "A", "B", "C", "S" }
                .Select(set => $"{set}: {AreaProgress(set)}"));
            UpdateCompletionButton();
            if (graph.Selected is { IsLevel: true } selected)
            {
                localMap.SetCollectedIdols(progress.CollectedIdols(selected.Crc));
                levelDetails = BuildBaseLevelDetails(selected) + "\r\n" + BuildLevelProgressDetails(selected);
                DisplayEntranceList();
            }
        }

        refreshMapProgressDisplay = RefreshExplorationDisplay;

        string BuildBaseLevelDetails(LevelMapNode node)
        {
            var connected = map.Edges.Where(edge => edge.From == node || edge.To == node).ToArray();
            string[] routeLinks = connected.Select(edge => $"{edge.From.Name} → {edge.To.Name}")
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var requirements = connected.Where(edge => edge.Community && edge.Requirements is not null)
                .Select(edge => $"{edge.From.Name} → {edge.To.Name}: {edge.Requirements}")
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return (connected.Length == 0 ? "No mapped connections.\r\n" :
                    "Connections: " + string.Join(" · ", routeLinks) + "\r\n")
                + (requirements.Length == 0 ? "Items and skills: no verified requirements recorded.\r\n" :
                    "Items and skills by route (community logic, unverified for PC; Avasam and creepy koala):\r\n" + string.Join("\r\n", requirements) + "\r\n");
        }

        saveName.Click += (_, _) =>
        {
            if (entrance.SelectedItem is not NumberedEntrance selected) return;
            try
            {
                int index = entrance.SelectedIndex;
                entrance.Items[index] = checker.Rename(selected, entranceName.Text.Trim());
                entrance.SelectedIndex = index;
                DisplayEntranceList();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { status.Text = $"Could not save the entrance name. {error.Message}"; }
        };
        entranceName.KeyDown += (_, args) =>
        {
            if (args.KeyCode != Keys.Enter) return;
            args.SuppressKeyPress = true;
            saveName.PerformClick();
        };
        copyReport.Click += (_, _) =>
        {
            if (graph.Selected is not { IsLevel: true } node) return;
            try
            {
                Clipboard.SetText(checker.Report(node, entrance.Items.OfType<NumberedEntrance>(), Text));
                status.Text = "Entrance report copied.";
            }
            catch (System.Runtime.InteropServices.ExternalException)
            { status.Text = "The clipboard is busy. Try copying again."; }
        };

        void UpdateSwitch()
        {
            switchLevel.Text = mapFrontEnd ? "Set New Game Start" : "Switch Level";
            switchLevel.Width = Dips(mapFrontEnd ? 158 : 115);
            switchLevel.Enabled = !switching && processId is not null &&
                graph.Selected is { CrashObserved: false } &&
                entrance.SelectedItem is NumberedEntrance { Route: { } arrival } &&
                (mapFrontEnd ? arrival.IsDefault : arrival.CanUseFrom(mapWorldCrc));
        }

        async Task SwitchLevelAsync()
        {
            if (!switchLevel.Enabled || processId is not int pid || install is not { IsPlausible: true } location ||
                entrance.SelectedItem is not NumberedEntrance { Route: { } arrival } selected ||
                level.SelectedItem is not LevelMapNode target)
                return;
            bool newGame = mapFrontEnd;
            uint source = newGame ? 0 : mapWorldCrc;
            switching = true;
            UpdateSwitch();
            status.Text = $"Requesting {target.Name}…";
            try
            {
                string path = PitfallExecutablePath;
                string result = await RequestManualLevelAsync(pid, path, source, arrival, target.Name, newGame);
                if (!host.IsDisposed)
                {
                    string origin = newGame ? "main menu" : levels.FirstOrDefault(n => n.Crc == source)?.Name ?? PcLevelNames.Resolve(source);
                    checker.Record(selected, origin, result);
                    status.Text = $"{target.Name} #{selected.Number} · {result}";
                    DisplayEntranceList();
                }
            }
            finally
            {
                switching = false;
                if (!host.IsDisposed) UpdateSwitch();
            }
        }

        void SelectLevel(LevelMapNode node, bool moveCamera)
        {
            graph.Selected = node;
            UpdateCompletionButton();
            if (moveCamera) graph.FocusNode(node);
            graph.Invalidate();
            selectedLocalNode = node.IsLevel ? node : null;
            if (selectedLocalNode is { } selectedLevel) RequestLocalPreview(selectedLevel);
            localMap.SetSurveyedArrival(node.Survey is { Status: "arrived" } survey ? survey.Position : null);
            var entries = node.IsLevel ? checker.Read(node, map) : [];
            entrance.Items.Clear();
            if (entries.Length == 0) entrance.Items.Add("No entrances recorded");
            else entrance.Items.AddRange(entries);
            var available = entries.FirstOrDefault(e => e.Route is { Experimental: false } route &&
                route.Source == mapWorldCrc);
            entrance.SelectedIndex = available is null ? 0 : Array.IndexOf(entries, available);
            entrance.Enabled = copyReport.Enabled = entries.Length > 0;
            UpdateSwitch();

            var connected = map.Edges.Where(e => e.From == node || e.To == node).ToArray();
            string[] routeLinks = connected.Select(e => $"{e.From.Name} → {e.To.Name}")
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var requirements = connected.Where(e => e.Community && e.Requirements is not null)
                .Select(e => $"{e.From.Name} → {e.To.Name}: {e.Requirements}")
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            levelDetails = BuildBaseLevelDetails(node) + BuildLevelProgressDetails(node);
            string[] visibleRoutes = routeLinks.Take(3).ToArray();
            string routeOverflow = routeLinks.Length > visibleRoutes.Length ? $" · +{routeLinks.Length - visibleRoutes.Length} more" : "";
            LocalMapAccessNote[] accessNotes = map.Edges
                .Where(edge => edge.From == node && edge.Community && edge.Requirements is not null)
                .Select(edge => new LocalMapAccessNote(edge.To.Name, edge.Requirements!))
                .DistinctBy(note => $"{note.Destination}|{note.Requirements}", StringComparer.OrdinalIgnoreCase)
                .ToArray();
            localMap.SetAccessNotes(accessNotes);
            if (node.IsLevel) DisplayEntranceList();
            else details.Text = $"{node.Name}\r\n{levelDetails}";
        }

        level.SelectedIndexChanged += (_, _) =>
        {
            if (level.SelectedItem is LevelMapNode node) SelectLevel(node, moveCamera: true);
        };
        level.SelectionChangeCommitted += (_, _) => followCurrent = false;
        entrance.SelectedIndexChanged += (_, _) =>
        {
            UpdateSwitch();
            var selected = entrance.SelectedItem as NumberedEntrance;
            entranceName.Text = selected?.Name ?? "";
            entranceName.Enabled = saveName.Enabled = selected is not null;
            if (switching) return;
            status.Text = selected?.Route switch
            {
                _ when graph.Selected?.CrashObserved == true =>
                    "Pitfall exited during this survey load. Switching to this level is disabled pending investigation.",
                ManualLevelRoute { IsDefault: true } when mapFrontEnd =>
                    "Set the destination here, then choose New Game in Pitfall.",
                ManualLevelRoute { IsDefault: true, Selector: 0 } =>
                    "No entrance selector recorded. Pitfall will attempt the level's own startup. Test maps may stall.",
                ManualLevelRoute { IsDefault: true } =>
                    "Uses the recorded default arrival selector. This arrival may still need a gameplay check.",
                ManualLevelRoute { Experimental: true } when switchLevel.Enabled =>
                    "Experimental entrance. The scripts identify the route, and the arrival still needs a gameplay run.",
                ManualLevelRoute arrival when switchLevel.Enabled => $"Ready to load via {arrival.From}.",
                ManualLevelRoute arrival => $"This entrance is available while playing in {arrival.From}.",
                _ when selected is not null => $"#{selected.Number} · Research entry. Use Save name to label it.",
                _ => "Choose a destination and an entrance."
            };
        };
        graph.NodeClicked += node =>
        {
            followCurrent = false;
            if (node.IsLevel)
            {
                if (!Equals(level.SelectedItem, node)) level.SelectedItem = node;
                else SelectLevel(node, moveCamera: false);
            }
            else
            {
                level.SelectedIndex = -1;
                SelectLevel(node, moveCamera: false);
            }
        };
        uint previous = uint.MaxValue;
        bool previousFrontEnd = false;
        int? previousMapProcess = null;
        int previousMapVisit = -1;
        LevelMapNode[] levelsForDisplay = levels;
        displayMap = () =>
        {
            UpdateSwitch();
            uint crc = processId is not null && !mapFrontEnd ? mapWorldCrc : 0;
            LevelMapNode? liveLevel = crc == 0 ? null : levelsForDisplay.FirstOrDefault(n => n.Crc == crc);
            bool sameLevel = liveLevel is not null && selectedLocalNode?.Id == liveLevel.Id;
            if (crc != previous || processId != previousMapProcess || visit != previousMapVisit)
            {
                ++pinCheckGeneration;
                liveTargetInfo.Text = "";
                previousMapProcess = processId;
                previousMapVisit = visit;
            }
            checkLiveTarget.Enabled = !checkingPin && selectedPin is not null && sameLevel;
            teleportPin.Enabled = !checkingPin &&
                selectedPin is { Kind: PcPlacementKind.Explorer or PcPlacementKind.Shaman or
                    PcPlacementKind.Idol or PcPlacementKind.GoldIdol } && sameLevel;
            localMap.SetPlayer(processId is not null && !mapFrontEnd && sameLevel ? telemetrySnapshot : null,
                selectedLocalNode?.Name);
            if (crc == previous && mapFrontEnd == previousFrontEnd) return;
            previous = crc;
            previousFrontEnd = mapFrontEnd;
            graph.Current = liveLevel;
            current.Text = mapFrontEnd ? "Pitfall main menu · choose a New Game start" : crc == 0 ? "Current level: waiting for Pitfall" :
                $"Current level: {graph.Current?.Name ?? PcLevelNames.Resolve(crc)}";
            locate.Enabled = graph.Current is not null;
            if (followCurrent && graph.Current is { } node)
            {
                bool firstLevel = level.SelectedIndex < 0;
                level.SelectedItem = node;
                if (firstLevel) graph.Fit();
            }
            graph.Invalidate();
        };
        details.Text = "Choose a level or click a node to preview local geometry and see recorded route information.";
        RefreshExplorationDisplay();

        // A local preview is useful before Pitfall is running. Pick a surveyed, non-crash
        // destination rather than leaving the page blank or defaulting to a known bad model.
        if (processId is null && levels.Length > 0)
        {
            LevelMapNode? initial = levels.FirstOrDefault(n => n.Survey?.Position is not null && !n.CrashObserved)
                ?? levels.FirstOrDefault(n => !n.CrashObserved);
            if (initial is not null) { level.SelectedItem = initial; graph.Fit(); }
        }

        if (install is { IsPlausible: true } location)
        {
            _ = LoadHarryMapIconAsync(graph, localMap, location.GameDirectory);
            _ = LoadMapObjectiveCountsAsync();
        }

        async Task LoadMapObjectiveCountsAsync()
        {
            try
            {
                Dictionary<string, LevelObjectiveTotals> counts = await Task.Run(() =>
                    ReadMapObjectiveCounts(location.GameDirectory, map.Nodes));
                if (host.IsDisposed) return;
                objectiveCountsByLevel.Clear();
                foreach ((string id, LevelObjectiveTotals totals) in counts) objectiveCountsByLevel[id] = totals;
                if (graph.Selected is { IsLevel: true } selected)
                {
                    levelDetails = BuildBaseLevelDetails(selected) + BuildLevelProgressDetails(selected);
                    DisplayEntranceList();
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                ArcFormatException or ArgumentException or OverflowException)
            {
                if (host.IsDisposed) return;
                mapProgressSummary.Text = $"Map counts unavailable · {error.Message}";
            }
        }
    }

    static async Task LoadHarryMapIconAsync(LevelMapCanvas graph, LiveLocalMapCanvas localMap, string gameDirectory)
    {
        Bitmap? marker = await Task.Run(() =>
        {
            try
            {
                using var file = File.OpenRead(Path.Combine(gameDirectory, "data", "textures.arc"));
                var archive = new ArcArchiveReader(file);
                var entry = archive.Read("textures.arc").Entries.FirstOrDefault(e =>
                    e.StoredCrc == 0x1AB90E2D && e.Size == 5166);
                if (entry is null) return null;
                using var image = archive.OpenEntry(entry);
                byte[] bytes = new byte[5166];
                image.ReadExactly(bytes);
                var texture = TxflCodec.Decode(bytes);
                using var raw = BitmapFromRgba(texture.Rgba32, texture.Header.Width, texture.Header.Height);
                // This 64x64 asset stores a separate arrow in rows 0–21 and an upside-down head below it.
                var head = raw.Clone(new Rectangle(13, 23, 36, 41), raw.PixelFormat);
                head.RotateFlip(RotateFlipType.Rotate180FlipNone);
                return head;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                ArcFormatException or TxflException or ArgumentException or OverflowException)
            {
                return null;
            }
        });
        if (graph.IsDisposed || localMap.IsDisposed) marker?.Dispose();
        else
        {
            graph.SetMarker(marker);
            localMap.SetMarker(marker);
            marker?.Dispose();
        }
    }

    internal static void DrawHarryMapHeading(Graphics graphics, PointF center, float radius, float? heading)
    {
        if (heading is not float angle || !float.IsFinite(angle)) return;
        var forward = new PointF(MathF.Cos(angle), -MathF.Sin(angle));
        var side = new PointF(-forward.Y, forward.X);
        PointF tip = new(center.X + forward.X * (radius + 8), center.Y + forward.Y * (radius + 8));
        PointF left = new(center.X + forward.X * radius + side.X * 4, center.Y + forward.Y * radius + side.Y * 4);
        PointF right = new(center.X + forward.X * radius - side.X * 4, center.Y + forward.Y * radius - side.Y * 4);
        graphics.FillPolygon(Brushes.Gold, new[] { tip, left, right });
    }

    static async Task LoadLocalLevelMapAsync(LiveLocalMapCanvas canvas, LevelMapNode level,
        string gameDirectory, CancellationToken cancellationToken)
    {
        string status;
        ModelSurface? surface = null;
        LocalMapSurfaceInfo? info = null;
        IReadOnlyList<LocalMapPin> pins = [];
        try
        {
            (surface, info, pins, status) = await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                string dataDirectory = Path.Combine(gameDirectory, "data");
                string archivePath = Path.Combine(dataDirectory, "models.arc");
                using var file = File.OpenRead(archivePath);
                var reader = new ArcArchiveReader(file);
                ArcEntry[] matches = reader.Read("models.arc").Entries
                    .Where(entry => string.Equals(entry.Name, level.Id, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (matches.Length != 1) throw new InvalidDataException("No unique same-named level model was found.");
                ArcEntry entry = matches[0];
                if (entry.Size is <= 0 or > 32L * 1024 * 1024)
                    throw new InvalidDataException("The level model is outside the bounded preview size.");
                using Stream payload = reader.OpenEntry(entry);
                byte[] bytes = new byte[checked((int)entry.Size)];
                payload.ReadExactly(bytes);
                cancellationToken.ThrowIfCancellationRequested();
                ModelSurface loaded = ModelSurfaceReader.Load(bytes, dataDirectory, cancellationToken);
                if (loaded.TriangleCount == 0)
                    throw new InvalidDataException("The level model has no previewable surface.");
                LocalMapSurfaceInfo mapInfo = LocalLevelMapRenderer.Analyze(loaded);
                IReadOnlyList<LocalMapPin> loadedPins = [];
                string pinSummary;
                try
                {
                    loadedPins = ReadLocalMapPins(dataDirectory, level.Id, cancellationToken);
                    pinSummary = FormatLocalMapPinSummary(level.Id, loadedPins);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                    ArcFormatException or ArgumentException or OverflowException or System.Text.Json.JsonException)
                {
                    pinSummary = $"Placed objects unavailable · {error.Message}";
                }
                return (loaded, mapInfo, loadedPins, pinSummary);
            }, cancellationToken);
            status = (info is { HasCollisionBounds: true }
                ? "Level mesh · collision bounds used for playable-area crop"
                : "Level mesh · no useful collision bounds; showing model bounds") + " · " + status;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
            ArcFormatException or ArgumentException or OverflowException)
        {
            status = $"Static level mesh unavailable · {error.Message}";
        }

        if (canvas.IsDisposed || cancellationToken.IsCancellationRequested) return;
        if (surface is not null && info is { } bounds)
            canvas.SetSurface(level.Id, level.Name, surface, bounds, status, pins);
        else
            canvas.SetLoading(level.Id, level.Name, status);
    }

    static IReadOnlyList<PcLevelPlacement> ReadLevelPlacements(string dataDirectory, string levelId,
        CancellationToken cancellationToken)
    {
        string archivePath = Path.Combine(dataDirectory, "levels.arc");
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("levels.arc");
        ArcEntry[] entries = archive.Entries.Where(entry =>
            string.Equals(entry.Name, levelId, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (entries.Length != 1) throw new InvalidDataException("No unique same-named level resource was found in levels.arc.");
        ArcEntry entry = entries[0];
        if (entry.Size is <= 0 or > 16L * 1024 * 1024)
            throw new InvalidDataException("The level placement resource is outside the bounded read size.");
        using Stream payload = reader.OpenEntry(entry);
        byte[] bytes = new byte[checked((int)entry.Size)];
        payload.ReadExactly(bytes);
        cancellationToken.ThrowIfCancellationRequested();
        return PcLevelPlacementReader.Read(bytes);
    }

    static IReadOnlyList<LocalMapPin> ReadLocalMapPins(string dataDirectory, string levelId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<PcLevelPlacement> placements = ReadLevelPlacements(dataDirectory, levelId, cancellationToken);
        Dictionary<uint, string[]> destinations = ReadLevelLoadCandidates(levelId);
        var pins = new List<LocalMapPin>();
        IReadOnlyDictionary<(string Kind, uint EntityId), LocalMapObjectiveRequirement> objectiveRequirements =
            ReadLocalMapObjectiveRequirements(levelId);
        foreach (PcLevelPlacement placement in placements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (placement.Kind == PcPlacementKind.Effector)
            {
                /* Altar of Huitaca has a named Sling hint effector in the PC
                 * placement stream. It is not a breakable target, so keep its
                 * label explicit while still surfacing the nearby Sling icon
                 * at the game's own hint trigger coordinates. */
                if (placement.Name.Contains("hint_sling", StringComparison.OrdinalIgnoreCase))
                {
                    pins.Add(new(PcPlacementKind.SlingRequirement, placement.Id, placement.Position,
                        $"Sling hint · {placement.Name}", Destination: null, ScriptCrc: placement.ScriptCrc,
                        CandidateOnly: false));
                    continue;
                }
                if (!destinations.TryGetValue(placement.ScriptCrc, out string[]? names)) continue;
                string? destination = names.Length == 1 ? names[0] : string.Join(" / ", names);
                pins.Add(new(PcPlacementKind.Effector, placement.Id, placement.Position, placement.Name,
                    destination, placement.ScriptCrc, CandidateOnly: true));
                continue;
            }
            LocalMapObjectiveRequirement? requirement = placement.Kind switch
            {
                PcPlacementKind.WebTorchRequirement => new LocalMapObjectiveRequirement("pc-web-sensor", "parsed", [["torch"]], []),
                PcPlacementKind.SlingRequirement => new LocalMapObjectiveRequirement("class-derived", "parsed", [["sling"]], []),
                _ => objectiveRequirements.GetValueOrDefault((RequirementKind(placement.Kind), placement.Id))
            };
            pins.Add(new(placement.Kind, placement.Id, placement.Position, placement.Name,
                Destination: null, ScriptCrc: null, CandidateOnly: false, Requirement: requirement));
        }
        return pins;
    }

    static Dictionary<string, LevelObjectiveTotals> ReadMapObjectiveCounts(string gameDirectory,
        IReadOnlyList<LevelMapNode> nodes)
    {
        string archivePath = Path.Combine(gameDirectory, "data", "levels.arc");
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("levels.arc");
        var entries = archive.Entries.GroupBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, LevelObjectiveTotals>(StringComparer.OrdinalIgnoreCase);
        foreach (LevelMapNode node in nodes.Where(node => node.IsLevel))
        {
            if (!entries.TryGetValue(node.Id, out ArcEntry[]? matches) || matches.Length != 1)
            {
                result[node.Id] = new(0, 0, 0, 0, 0, false, "no unique levels.arc resource");
                continue;
            }
            ArcEntry entry = matches[0];
            if (entry.Size is <= 0 or > 16L * 1024 * 1024)
            {
                result[node.Id] = new(0, 0, 0, 0, 0, false, "placement resource is outside the bounded read size");
                continue;
            }
            try
            {
                using Stream payload = reader.OpenEntry(entry);
                byte[] bytes = new byte[checked((int)entry.Size)];
                payload.ReadExactly(bytes);
                IReadOnlyList<PcLevelPlacement> placements = PcLevelPlacementReader.Read(bytes);
                int regular = placements.Count(placement => placement.Kind == PcPlacementKind.Idol);
                int gold = placements.Count(placement => placement.Kind == PcPlacementKind.GoldIdol);
                int explorers = placements.Count(placement => placement.Kind == PcPlacementKind.Explorer);
                int shamans = placements.Count(placement => placement.Kind == PcPlacementKind.Shaman);
                result[node.Id] = new(regular + gold * 5, regular, gold, explorers, shamans, true,
                    "Counts read from this installed PC level's placements; not a save-file completion flag.");
            }
            catch (Exception error) when (error is IOException or InvalidDataException or ArcFormatException or
                ArgumentException or OverflowException)
            {
                result[node.Id] = new(0, 0, 0, 0, 0, false, error.Message);
            }
        }
        return result;
    }

    static IReadOnlyDictionary<(string Kind, uint EntityId), LocalMapObjectiveRequirement>
        ReadLocalMapObjectiveRequirements(string levelId)
    {
        using Stream resource = typeof(MapData).Assembly.GetManifestResourceStream("Gizmo86.Map.LevelRequirements")
            ?? throw new InvalidDataException("Missing PC per-level item and skill requirement catalog.");
        using JsonDocument document = JsonDocument.Parse(resource);
        JsonElement levels = document.RootElement.GetProperty("levels");
        JsonElement level = levels.EnumerateArray().FirstOrDefault(entry =>
            string.Equals(ReadJsonString(entry, "levelId"), levelId, StringComparison.OrdinalIgnoreCase));
        if (level.ValueKind != JsonValueKind.Object ||
            !level.TryGetProperty("objectives", out JsonElement objectives) || objectives.ValueKind != JsonValueKind.Array)
            return new Dictionary<(string Kind, uint EntityId), LocalMapObjectiveRequirement>();

        var result = new Dictionary<(string Kind, uint EntityId), LocalMapObjectiveRequirement>();
        foreach (JsonElement objective in objectives.EnumerateArray())
        {
            string? kind = ReadJsonString(objective, "kind");
            string? entityText = ReadJsonString(objective, "pcEntityId");
            string joinStatus = objective.TryGetProperty("join", out JsonElement join)
                ? ReadJsonString(join, "status") ?? "unresolved" : "unresolved";
            if (kind is null || entityText is null || !TryReadHexId(entityText, out uint entityId)) continue;

            JsonElement optionsElement = objective.TryGetProperty("requirementOptions", out JsonElement optionContainer) &&
                optionContainer.ValueKind == JsonValueKind.Object && optionContainer.TryGetProperty("options", out JsonElement options)
                ? options : default;
            string parseStatus = optionContainer.ValueKind == JsonValueKind.Object
                ? ReadJsonString(optionContainer, "parseStatus") ?? "unresolved" : "unresolved";
            string[] raw = optionContainer.ValueKind == JsonValueKind.Object && optionContainer.TryGetProperty("raw", out JsonElement rawElement)
                ? ReadRequirementGroups(rawElement).SelectMany(group => group).ToArray() : [];
            var requirement = new LocalMapObjectiveRequirement(joinStatus, parseStatus,
                ReadRequirementGroups(optionsElement), raw);
            result.TryAdd((kind, entityId), requirement);
        }
        return result;
    }

    static string RequirementKind(PcPlacementKind kind) => kind switch
    {
        PcPlacementKind.Idol or PcPlacementKind.GoldIdol => "idol",
        PcPlacementKind.Explorer => "explorer",
        PcPlacementKind.Shaman => "shaman",
        _ => ""
    };

    static bool TryReadHexId(string text, out uint value)
    {
        ReadOnlySpan<char> digits = text.AsSpan().Trim();
        if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) digits = digits[2..];
        return uint.TryParse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }

    static string? ReadJsonString(JsonElement element, string property)
        => element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
    static IReadOnlyList<string[]> ReadRequirementGroups(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0) return [];
        JsonElement first = value[0];
        if (first.ValueKind == JsonValueKind.String)
            return [value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString()!).ToArray()];
        return value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Array)
            .Select(item => item.EnumerateArray().Where(token => token.ValueKind == JsonValueKind.String)
                .Select(token => token.GetString()!).ToArray())
            .Where(group => group.Length > 0).ToArray();
    }

    static Dictionary<uint, string[]> ReadLevelLoadCandidates(string sourceLevelId)
    {
        using Stream resource = typeof(MapData).Assembly.GetManifestResourceStream("Gizmo86.Map.Entrances")
            ?? throw new InvalidDataException("Missing static PC LoadLevel candidate index.");
        using JsonDocument document = JsonDocument.Parse(resource);
        var candidates = new Dictionary<uint, List<string>>();
        if (!document.RootElement.TryGetProperty("candidates", out JsonElement rows) || rows.ValueKind != JsonValueKind.Array)
            return [];
        foreach (JsonElement row in rows.EnumerateArray())
        {
            if (!row.TryGetProperty("sourceLevelIdFromScriptName", out JsonElement source) ||
                !string.Equals(source.GetString(), sourceLevelId, StringComparison.OrdinalIgnoreCase) ||
                !row.TryGetProperty("scriptStoredCrc", out JsonElement scriptElement)) continue;
            string? scriptText = scriptElement.GetString();
            if (scriptText is null || scriptText.Length != 10 || !scriptText.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                !uint.TryParse(scriptText.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint script)) continue;
            string? destination = row.TryGetProperty("destinationLevelName", out JsonElement destinationElement) &&
                destinationElement.ValueKind == JsonValueKind.String ? destinationElement.GetString() : null;
            if (destination is null && row.TryGetProperty("destinationResourceCrc", out JsonElement crcElement) &&
                crcElement.ValueKind == JsonValueKind.String)
            {
                string? crcText = crcElement.GetString();
                if (crcText is { Length: 10 } && crcText.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                    uint.TryParse(crcText.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint crc))
                {
                    string resolved = PcLevelNames.Resolve(crc);
                    if (!resolved.StartsWith("Unknown level", StringComparison.Ordinal)) destination = resolved;
                }
            }
            destination ??= "Destination unresolved";
            if (!candidates.TryGetValue(script, out List<string>? names)) candidates[script] = names = [];
            if (!names.Contains(destination, StringComparer.OrdinalIgnoreCase)) names.Add(destination);
        }
        return candidates.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }

    static string FormatLocalMapPinSummary(string levelId, IReadOnlyList<LocalMapPin> pins)
    {
        if (pins.Count == 0 && levelId.StartsWith("0-", StringComparison.OrdinalIgnoreCase))
            return "Placed-object reader does not yet support this 0-* test-scene format.";
        int idols = pins.Count(pin => pin.Kind == PcPlacementKind.Idol);
        int goldReferences = pins.Count(pin => pin.Kind == PcPlacementKind.GoldIdolReward);
        int explorers = pins.Count(pin => pin.Kind == PcPlacementKind.Explorer);
        int shamans = pins.Count(pin => pin.Kind == PcPlacementKind.Shaman);
        int exits = pins.Count(pin => pin.Kind == PcPlacementKind.Effector);
        int torchWebs = pins.Count(pin => pin.Kind == PcPlacementKind.WebTorchRequirement);
        int slingTargets = pins.Count(pin => pin.Kind == PcPlacementKind.SlingRequirement);
        int requirementBadges = pins.Count(pin => pin.Requirement is { HasRequirement: true });
        int unknownRequirements = pins.Count(pin =>
            (pin.Requirement is null || !pin.Requirement.HasReliableJoin) &&
            pin.Kind is (PcPlacementKind.Idol or PcPlacementKind.GoldIdol or PcPlacementKind.Explorer or PcPlacementKind.Shaman));
        return $"Map pins: {idols} idols · {goldReferences} gold-idol reward references · {explorers} explorers · {shamans} shamans · {torchWebs} torch webs · {slingTargets} Sling targets · {exits} exit candidates · {requirementBadges} known requirement badges · {unknownRequirements} unknown";
    }

}

sealed record LevelMapNode(string Id, string Name, uint Crc, bool IsLevel, MapSurveyArrival? Survey = null)
{
    public bool CrashObserved => Survey?.Status == "crash-observed";
    public override string ToString() => CrashObserved ? $"{Name} (crash observed)" : Name;
}

sealed record MapSurveyArrival(string Status, string? OriginName, string? OriginEvidence, string? Coordinates,
    string? ContinuedTo, Vector3? Position)
{
    public string Describe()
    {
        string result = Status switch
        {
            "crash-observed" => "Pitfall exited during the survey load",
            "continued" => $"automatically continued to {ContinuedTo}",
            "arrived" when Coordinates is not null => $"arrival observed · {Coordinates}",
            "arrived" => "level reached · spawn coordinates unresolved",
            _ => "arrival unconfirmed",
        };
        string? origin = OriginEvidence switch
        {
            "natural-load-observed" => $"observed entrance from {OriginName}",
            "mapped-origin" => $"likely entrance from {OriginName} (selector and route agree)",
            "selector-only" => $"selector points to {OriginName}; route unconfirmed",
            _ => null,
        };
        return origin is null ? result : $"{result} · {origin}";
    }
}

sealed record LocalMapAccessNote(string Destination, string Requirements);
sealed record LevelObjectiveTotals(int IdolValueUnits, int RegularIdols, int GoldIdolLocations,
    int Explorers, int Shamans, bool Readable, string Note);

sealed record LevelMapEdge(LevelMapNode From, LevelMapNode To, string Source, bool Directed, string? Requirements)
{
    public bool Community => Source == "archived-community-transition-candidates";
    public bool Reported => Source == "user-reported-route-assertions";
    public bool Observed => Source == "pc-survey-observed";
    public bool Inferred => Source == "pc-survey-inferred";
}

sealed record LevelEntrance(string Id, string Description, uint Destination, string Evidence)
{
    public override string ToString() => Description;
}

sealed record MapData(LevelMapNode[] Nodes, LevelMapEdge[] Edges, LevelEntrance[] Entrances,
    Dictionary<string, string[]> AreaSetsByLevel)
{
    public static MapData Read()
    {
        using var world = ReadResource("Gizmo86.Map.World");
        using var scripts = ReadResource("Gizmo86.Map.Entrances");
        using var atlas = ReadResource("Gizmo86.Map.EntranceAtlas");
        using var survey = ReadResource("Gizmo86.Map.Survey");
        var arrivals = survey.RootElement.GetProperty("levels").EnumerateArray()
            .ToDictionary(entry => String(entry, "id")!, ReadSurveyArrival, StringComparer.OrdinalIgnoreCase);
        var nodes = new Dictionary<string, LevelMapNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in world.RootElement.GetProperty("levels").EnumerateArray())
        {
            string id = String(entry, "levelId")!;
            uint crc = ManualLevelRoute.Defaults.TryGetValue(id, out var fallback)
                ? fallback.Destination : Crc(entry, "currentLevelCrc");
            nodes.Add(id, new(id, String(entry, "pcDisplayName") ?? String(entry, "communitySourceName") ?? id,
                crc, true, arrivals.GetValueOrDefault(id)));
        }
        var areaSets = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement route in world.RootElement.GetProperty("routeAssertions").EnumerateArray())
        {
            if (String(route, "sourceCollection") != "installed-pc-map-pairs" ||
                !route.TryGetProperty("sourceRecord", out JsonElement sourceRecord)) continue;
            string? set = String(sourceRecord, "map_set");
            if (set is not ("A" or "B" or "C" or "S")) continue;
            foreach (string prefix in new[] { "from", "to" })
            {
                string? levelId = String(route, prefix + "LevelId");
                if (levelId is null || !nodes.ContainsKey(levelId)) continue;
                if (!areaSets.TryGetValue(levelId, out HashSet<string>? memberships))
                    areaSets[levelId] = memberships = new(StringComparer.OrdinalIgnoreCase);
                memberships.Add(set);
            }
        }
        LevelMapNode Resolve(JsonElement route, string prefix)
        {
            string? id = String(route, prefix + "LevelId");
            if (id is not null && nodes.TryGetValue(id, out var level)) return level;
            string token = String(route, prefix + "EndpointId")!;
            string key = "point:" + token;
            if (!nodes.TryGetValue(key, out var point))
                nodes.Add(key, point = new(token, String(route, prefix + "EndpointName") ?? token, 0, false));
            return point;
        }
        var edges = world.RootElement.GetProperty("routeAssertions").EnumerateArray().Select(route =>
        {
            JsonElement requirements = route.GetProperty("sourceRequirements");
            return new LevelMapEdge(Resolve(route, "from"), Resolve(route, "to"), String(route, "sourceCollection")!,
                String(route, "directionality") == "directed", FormatRequirements(requirements));
        }).ToList();
        foreach (var trace in survey.RootElement.GetProperty("observedExits").EnumerateArray())
            edges.Add(new(nodes[String(trace, "from")!], nodes[String(trace, "to")!], "pc-survey-observed", true, null));
        foreach (var hint in survey.RootElement.GetProperty("levels").EnumerateArray())
        {
            if (String(hint, "originEvidence") == "mapped-origin" && String(hint, "origin") is { } origin)
                edges.Add(new(nodes[origin], nodes[String(hint, "id")!], "pc-survey-inferred", true, null));
        }
        var entrances = scripts.RootElement.GetProperty("candidates").EnumerateArray()
            .Where(record => String(record, "pairAssessment") == "static-pair-candidate-runtime-unverified")
            .Select(record =>
            {
                string script = String(record, "scriptName")!;
                string origin = String(record, "sourceLevelNameFromScriptName") ?? script;
                string marker = String(record, "singleMarkerResourceCrc") ?? "unknown";
                return new LevelEntrance(String(record, "recordId")!, $"From {origin} (script candidate)",
                    Crc(record, "destinationResourceCrc"), $"{script} · walk marker {marker}");
            })
            .Where(entry => nodes.Values.Any(node => node.IsLevel && node.Crc == entry.Destination))
            .ToList();
        foreach (var entry in atlas.RootElement.GetProperty("specialEntranceCandidates").EnumerateArray())
        {
            var from = nodes[String(entry, "from")!];
            var to = nodes[String(entry, "to")!];
            uint selector = Crc(entry, "selectorCandidate");
            if (ManualLevelRoute.All.Any(route => route.Source == from.Crc &&
                route.Destination == to.Crc && route.Selector == selector)) continue;
            entrances.Add(new($"special:{from.Id}:{to.Id}:{selector:X8}",
                $"From {from.Name} · {String(entry, "label")} (research)", to.Crc,
                $"{String(entry, "scriptName")} · selector candidate 0x{selector:X8}"));
        }
        foreach (var entry in atlas.RootElement.GetProperty("routes").EnumerateArray())
        {
            var from = nodes[String(entry, "from")!];
            var to = nodes[String(entry, "to")!];
            if (ManualLevelRoute.All.Any(route => route.Source == from.Crc && route.Destination == to.Crc)) continue;
            entrances.Add(new($"atlas:{from.Id}:{to.Id}", $"From {from.Name} (route lead)", to.Crc,
                "Directional route in the atlas · doorway selector unknown"));
        }
        foreach (var entry in atlas.RootElement.GetProperty("levels").EnumerateArray())
        {
            var node = nodes[String(entry, "id")!];
            foreach (var marker in entry.GetProperty("defaultLoad").GetProperty("levelScriptStartMarkers").EnumerateArray())
            {
                string id = marker.GetString()!;
                entrances.Add(new($"start:{node.Id}:{id}", $"Start marker {id} (research)", node.Crc,
                    "Referenced by the level's own script · matching marker ID found in the level payload"));
            }
        }
        return new(nodes.Values.ToArray(), edges.ToArray(), entrances.ToArray(), areaSets.ToDictionary(
            pair => pair.Key, pair => pair.Value.Order(StringComparer.OrdinalIgnoreCase).ToArray(), StringComparer.OrdinalIgnoreCase));
    }

    static MapSurveyArrival ReadSurveyArrival(JsonElement entry)
    {
        var xyz = entry.GetProperty("xyz");
        string? coordinates = xyz.ValueKind == JsonValueKind.Array
            ? FormattableString.Invariant($"X {xyz[0].GetSingle():0.##}, Y {xyz[1].GetSingle():0.##}, Z {xyz[2].GetSingle():0.##}")
            : null;
        Vector3? position = xyz.ValueKind == JsonValueKind.Array && xyz.GetArrayLength() == 3
            ? new Vector3(xyz[0].GetSingle(), xyz[1].GetSingle(), xyz[2].GetSingle())
            : null;
        return new(String(entry, "status")!, String(entry, "originName"), String(entry, "originEvidence"),
            coordinates, String(entry, "continuedTo"), position);
    }

    static JsonDocument ReadResource(string name)
    {
        using var stream = typeof(MapData).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException($"Missing map resource {name}.");
        return JsonDocument.Parse(stream);
    }

    static string? FormatRequirements(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.String) return value.GetString();
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0) return null;
        return string.Join(", ", value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.Array
            ? $"[{FormatRequirements(item)}]" : FormatRequirements(item)));
    }

    static string? String(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    static uint Crc(JsonElement element, string property)
        => String(element, property) is { } text && text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint crc) ? crc : 0;
}
