using System.IO.MemoryMappedFiles;

sealed partial class Workspace
{
    const int InfiniteJumpMagic = 0x47384A33;

    Action AddInfiniteJumpControl(TableLayoutPanel table)
    {
        const int enabledField = sizeof(int);
        const int readyField = sizeof(int) * 2;
        const int extraJumpsField = sizeof(int) * 3;
        const int observedPressesField = sizeof(int) * 4;
        const int transitionAttemptsField = sizeof(int) * 5;
        const int rejectedTransitionsField = sizeof(int) * 6;
        MemoryMappedViewAccessor? view = null;
        int? mappedPid = null;
        int? observedPid = null;
        bool? pendingEnabled = null;
        bool refreshing = false;
        int lastReportedJumps = 0;
        int lastReportedPresses = 0;
        int lastReportedAttempts = 0;
        int lastReportedRejected = 0;
        var toggle = new V3CheckBox
        {
            Text = "Infinite jumps",
            AutoSize = false,
            Height = Dips(34), Dock = DockStyle.Top, Margin = new(0, Dips(4), 0, Dips(4)),
            Padding = new(Dips(2), 0, 0, 0), TextAlign = ContentAlignment.MiddleLeft,
            AutoCheck = false,
            Enabled = false,
            ForeColor = Ink,
            FlatStyle = FlatStyle.Flat, BackColor = PanelColor, UseVisualStyleBackColor = false,
            AccessibleName = "Infinite jumps"
        };
        toggle.Width = Dips(190);
        var status = new Label { AutoSize = true, ForeColor = Muted, Margin = new(Dips(8), Dips(9), 0, 0),
            UseMnemonic = false, AccessibleName = "Infinite jump runtime status" };
        var rowPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top,
            Margin = new(0), FlowDirection = FlowDirection.LeftToRight };
        rowPanel.Controls.AddRange([toggle, status]);
        int row = table.RowCount++;
        table.Controls.Add(rowPanel, 0, row);
        table.SetColumnSpan(rowPanel, 2);

        void Disconnect()
        {
            view?.Dispose();
            view = null;
            mappedPid = null;
        }

        toggle.Disposed += (_, _) => Disconnect();
        toggle.Click += (_, _) =>
        {
            if (refreshing || processId is null) return;
            bool ready = view is not null && processId == mappedPid &&
                view.ReadInt32(0) == InfiniteJumpMagic && view.ReadInt32(readyField) == 1;
            bool requested = !toggle.Checked;
            if (!ready)
            {
                pendingEnabled = requested;
                toggle.Checked = requested;
                status.Text = requested ? "Pending game helper" : "Inactive";
                return;
            }
            int next = requested ? 1 : 0;
            view!.Write(enabledField, next);
            toggle.Checked = next == 1;
            lastReportedJumps = view.ReadInt32(extraJumpsField);
            lastReportedPresses = view.ReadInt32(observedPressesField);
            lastReportedAttempts = view.ReadInt32(transitionAttemptsField);
            lastReportedRejected = view.ReadInt32(rejectedTransitionsField);
            LogPitfallEvent($"Infinite jumps requested · PID {mappedPid} · {(next == 1 ? "on" : "off")}");
        };

        return () =>
        {
            if (processId != observedPid)
            {
                observedPid = processId;
                pendingEnabled = null;
            }
            if (processId != mappedPid)
            {
                Disconnect();
                lastReportedJumps = 0;
                lastReportedPresses = 0;
                lastReportedAttempts = 0;
                lastReportedRejected = 0;
                if (processId is int pid)
                {
                    try
                    {
                        using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-InfiniteJump-v3-{pid}",
                            MemoryMappedFileRights.ReadWrite);
                        view = map.CreateViewAccessor(0, sizeof(int) * 7, MemoryMappedFileAccess.ReadWrite);
                        mappedPid = pid;
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        Disconnect();
                    }
                }
            }

            refreshing = true;
            try
            {
                int channelMagic = view?.ReadInt32(0) ?? 0;
                bool channelMatches = channelMagic == InfiniteJumpMagic;
                bool ready = channelMatches && view!.ReadInt32(readyField) == 1;
                toggle.Enabled = processId is not null;
                if (ready && pendingEnabled is bool requested)
                {
                    view!.Write(enabledField, requested ? 1 : 0);
                    pendingEnabled = null;
                    LogPitfallEvent($"Infinite jumps requested · PID {mappedPid} · {(requested ? "on" : "off")}");
                }
                toggle.Checked = ready ? view!.ReadInt32(enabledField) != 0 : pendingEnabled == true;
                if (!ready)
                    status.Text = pendingEnabled == true ? "Pending game helper" :
                        InfiniteJumpRuntimeStatus.FormatChannel(processId is not null, view is not null,
                            channelMagic, InfiniteJumpMagic);
                else
                {
                    int jumps = Math.Max(0, view!.ReadInt32(extraJumpsField));
                    int presses = Math.Max(0, view.ReadInt32(observedPressesField));
                    int attempts = Math.Max(0, view.ReadInt32(transitionAttemptsField));
                    int rejected = Math.Max(0, view.ReadInt32(rejectedTransitionsField));
                    status.Text = InfiniteJumpRuntimeStatus.Format(ready, toggle.Checked, presses, attempts, jumps, rejected);
                    if (presses > lastReportedPresses && mappedPid is int inputPid)
                        LogPitfallEvent($"Infinite jump input observed · PID {inputPid} · airborne press {presses}");
                    if (attempts > lastReportedAttempts && mappedPid is int attemptPid)
                        LogPitfallEvent($"Infinite jump transition attempted · PID {attemptPid} · attempt {attempts}");
                    if (rejected > lastReportedRejected && mappedPid is int rejectedPid)
                        LogPitfallEvent($"Infinite jump transition rejected · PID {rejectedPid} · rejected {rejected}");
                    if (jumps > lastReportedJumps && mappedPid is int pid)
                        LogPitfallEvent($"Infinite jump accepted · PID {pid} · extra jump {jumps}");
                    lastReportedPresses = presses;
                    lastReportedAttempts = attempts;
                    lastReportedRejected = rejected;
                    lastReportedJumps = jumps;
                }
            }
            finally { status.Visible = toggle.Checked; refreshing = false; }
        };
    }
}
