using Gizmo86.Core.GameSettings;

sealed partial class Workspace
{
    void OpenCompatibility(TableLayoutPanel table)
    {
        if (install?.IsPlausible != true) return;
        string directory = install.GameDirectory;
        string identity = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(directory).ToUpperInvariant())));
        string backup = Path.Combine(RecoveryRoot, "4gb", identity);
        var group = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Visible = false, Dock = DockStyle.Top };
        var status = new Label { AutoSize = true, ForeColor = Muted, MaximumSize = new(Dips(400), 0) };
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        var toggle = ButtonFor("Advanced...", () => group.Visible = !group.Visible, Dips(140));
        var enable = ButtonFor("Enable 4 GB", () => { }, Dips(126));
        var restore = ButtonFor("Restore EXE", () => { }, Dips(126));
        enable.Click += (_, _) => Change(restore: false);
        restore.Click += (_, _) => Change(restore: true);
        actions.Controls.AddRange([enable, restore]);
        group.Controls.Add(new Label { AutoSize = true, ForeColor = Ink, MaximumSize = new(Dips(400), 0),
            Text = "4 GB address flag for the 32-bit PC game. Gizmo keeps a backup of the original executable." });
        group.Controls.Add(status);
        group.Controls.Add(actions);
        table.Controls.Add(toggle, 1, table.RowCount++);
        table.Controls.Add(group, 1, table.RowCount++);
        group.VisibleChanged += (_, _) => { if (group.Visible) ReadStatus(); };

        void ReadStatus()
        {
            var current = LargeAddressAwarePatch.Inspect(directory);
            status.Text = current.Message;
            enable.Enabled = current.Detail is { Is32Bit: true, HasFlag: false };
            restore.Enabled = current.Detail is { Is32Bit: true, HasFlag: true } && File.Exists(
                Path.Combine(backup, GameInstallLocation.ExecutableName + ".original"));
        }
        async void Change(bool restore)
        {
            string exe = Path.Combine(directory, GameInstallLocation.ExecutableName);
            if (preparingLaunch || FindGameProcess(exe) is not null)
            {
                status.Text = "Close Pitfall first.";
                return;
            }
            if (MessageBox.Show(this, restore ? "Restore the saved Pitfall executable?" : "Enable the 4 GB address flag for this copy of Pitfall?",
                "Pitfall compatibility", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            preparingLaunch = true;
            enable.Enabled = false;
            actions.Enabled = false;
            try
            {
                var result = await Task.Run(() => FindGameProcess(exe) is not null
                    ? new LargeAddressAwareResult(false, "Close Pitfall first.", Changed: false)
                    : restore ? LargeAddressAwarePatch.Restore(directory, backup) : LargeAddressAwarePatch.Apply(directory, backup));
                if (!group.IsDisposed)
                {
                    ReadStatus();
                    status.Text = result.Message;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            { if (!group.IsDisposed) status.Text = error.Message; }
            finally
            {
                preparingLaunch = false;
                if (!actions.IsDisposed) actions.Enabled = true;
            }
        }
    }
}
