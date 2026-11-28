using Gizmo86.Core.GameSettings;

sealed partial class Workspace
{
    void OpenCompatibility(TableLayoutPanel table)
    {
        Section("Memory compatibility");
        Row(table, "4 GB address space");
        if (install?.IsPlausible != true)
        {
            Set("4 GB address space", "Choose a game folder to inspect this option.");
            return;
        }
        string directory = install.GameDirectory;
        string identity = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(directory).ToUpperInvariant())));
        string backup = Path.Combine(RecoveryRoot, "4gb", identity);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        Button enable = ButtonFor("Enable 4 GB", () => { }, Dips(126));
        Button restore = ButtonFor("Restore original", () => { }, Dips(142));
        enable.Click += (_, _) => Change(restoreOriginal: false);
        restore.Click += (_, _) => Change(restoreOriginal: true);
        actions.Controls.AddRange([enable, restore]);
        int row = table.RowCount++;
        table.Controls.Add(actions, 1, row);
        Row(table, "4 GB status");
        Set("4 GB status", "Checking…");
        Row(table, "4 GB note");
        Set("4 GB note", "Raises the 32-bit game's address-space limit. It does not make the game 64-bit or improve FPS. Gizmo keeps a restorable copy of the original EXE.");
        ReadStatus();

        void ReadStatus()
        {
            var current = LargeAddressAwarePatch.Inspect(directory);
            Set("4 GB status", current.Message);
            enable.Enabled = current.Detail is { Is32Bit: true, HasFlag: false };
            restore.Enabled = current.Detail is { Is32Bit: true, HasFlag: true } && File.Exists(
                Path.Combine(backup, GameInstallLocation.ExecutableName + ".original"));
        }
        async void Change(bool restoreOriginal)
        {
            string exe = Path.Combine(directory, GameInstallLocation.ExecutableName);
            if (preparingLaunch || FindGameProcess(exe) is not null)
            {
                Set("4 GB status", "Close Pitfall first.");
                return;
            }
            if (MessageBox.Show(this, restoreOriginal ? "Restore the saved Pitfall executable?" : "Enable the 4 GB address flag for this copy of Pitfall?",
                "Pitfall compatibility", MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            preparingLaunch = true;
            enable.Enabled = false;
            restore.Enabled = false;
            actions.Enabled = false;
            try
            {
                var result = await Task.Run(() => FindGameProcess(exe) is not null
                    ? new LargeAddressAwareResult(false, "Close Pitfall first.", Changed: false)
                    : restoreOriginal ? LargeAddressAwarePatch.Restore(directory, backup) : LargeAddressAwarePatch.Apply(directory, backup));
                if (!table.IsDisposed)
                {
                    ReadStatus();
                    Set("4 GB status", result.Message);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            { if (!table.IsDisposed) Set("4 GB status", error.Message); }
            finally
            {
                preparingLaunch = false;
                if (!table.IsDisposed) actions.Enabled = true;
            }
        }

        void Section(string title)
        {
            var label = new Label { Text = title, AutoSize = true, ForeColor = Accent, Margin = new(0, 14, 0, 6) };
            table.Controls.Add(label, 0, table.RowCount++);
            table.SetColumnSpan(label, 2);
        }
    }
}
