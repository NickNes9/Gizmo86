using Gizmo86.Core.GameSettings;
using Gizmo86.Next;

sealed partial class Workspace
{
    void OpenCompatibility(TableLayoutPanel table)
    {
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        var toggle = ButtonFor("Enable 4 GB", null, Dips(170));
        toggle.AccessibleName = "Enable or restore the 4 GB address-space option";
        actions.Controls.Add(toggle);
        int actionRow = table.RowCount++;
        table.Controls.Add(actions, 0, actionRow);
        table.SetColumnSpan(actions, 2);

        var confirmation = new Panel { AutoSize = true, Dock = DockStyle.Top, Visible = false,
            BackColor = PanelColor, Padding = new(Dips(8)), Margin = new(0, Dips(4), 0, Dips(4)) };
        var confirmationText = new Label { AutoSize = true, ForeColor = Ink, MaximumSize = new(Dips(720), 0),
            UseMnemonic = false, Margin = new(0, Dips(5), Dips(10), Dips(5)) };
        var confirmationActions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Top };
        bool pendingRestoreOriginal = false;
        var confirm = ButtonFor("Confirm change", () =>
        {
            confirmation.Visible = false;
            Change(pendingRestoreOriginal);
        }, Dips(132));
        var cancel = ButtonFor("Cancel", () => confirmation.Visible = false, Dips(92));
        confirmationActions.Controls.AddRange([confirmationText, confirm, cancel]);
        confirmation.Controls.Add(confirmationActions);
        int confirmationRow = table.RowCount++;
        table.Controls.Add(confirmation, 0, confirmationRow);
        table.SetColumnSpan(confirmation, 2);

        toggle.Click += (_, _) =>
        {
            if (install?.IsPlausible != true)
            {
                Set("Status", "Choose a game folder in Files > Install first.");
                return;
            }
            LargeAddressAwareStatus current = LargeAddressAwarePatch.Inspect(install.GameDirectory);
            if (current.State == LargeAddressAwareState.NotApplied) AskForConfirmation(restoreOriginal: false);
            else if (current.State == LargeAddressAwareState.Applied) AskForConfirmation(restoreOriginal: true);
            else Set("Status", current.Message);
        };

        void AskForConfirmation(bool restoreOriginal)
        {
            pendingRestoreOriginal = restoreOriginal;
            confirmationText.Text = restoreOriginal
                ? "Restore the saved original Pitfall executable for this game folder?"
                : "Enable the 4 GB address flag for this game copy? Gizmo keeps a restorable original copy.";
            confirm.Text = restoreOriginal ? "Restore original" : "Enable 4 GB";
            confirmation.Visible = true;
            confirmation.BringToFront();
        }

        ReadState();

        void ReadState()
        {
            if (install?.IsPlausible != true)
            {
                toggle.Text = "Enable 4 GB";
                toggle.Enabled = false;
                return;
            }

            string directory = install.GameDirectory;
            string identity = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(directory).ToUpperInvariant())));
            string backup = Path.Combine(RecoveryRoot, "4gb", identity);
            LargeAddressAwareStatus current = LargeAddressAwarePatch.Inspect(directory);
            switch (current.State)
            {
                case LargeAddressAwareState.NotApplied:
                    toggle.Text = "Enable 4 GB";
                    toggle.Enabled = true;
                    break;
                case LargeAddressAwareState.Applied:
                    bool hasBackup = current.Detail?.Is32Bit == true && File.Exists(
                        Path.Combine(backup, GameInstallLocation.ExecutableName + ".original"));
                    toggle.Text = hasBackup ? "Restore original" : "Enabled · no backup";
                    toggle.Enabled = hasBackup;
                    if (!hasBackup) Set("Status", "The 4 GB flag is present, but Gizmo has no verified original backup to restore.");
                    break;
                default:
                    toggle.Text = "4 GB unavailable";
                    toggle.Enabled = false;
                    Set("Status", current.Message);
                    break;
            }
            toggle.AccessibleDescription = current.Message;
        }

        async void Change(bool restoreOriginal)
        {
            if (install?.IsPlausible != true)
            {
                Set("Status", "Choose a game folder in Files > Install first.");
                return;
            }

            string directory = install.GameDirectory;
            string exe = Path.Combine(directory, GameInstallLocation.ExecutableName);
            PitfallProcessLookup initialLookup = InspectGameProcess(exe);
            if (preparingLaunch || initialLookup.MayBeRunning)
            {
                Set("Status", preparingLaunch ? "Finish the current launch/settings operation first." : initialLookup.Message);
                return;
            }

            preparingLaunch = true;
            toggle.Enabled = false;
            actions.Enabled = false;
            try
            {
                string identity = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(directory).ToUpperInvariant())));
                string backup = Path.Combine(RecoveryRoot, "4gb", identity);
                var result = await Task.Run(() =>
                {
                    PitfallProcessLookup lookup = InspectGameProcess(exe);
                    return lookup.MayBeRunning
                        ? new LargeAddressAwareResult(false, lookup.Message, Changed: false)
                        : restoreOriginal ? LargeAddressAwarePatch.Restore(directory, backup) :
                            LargeAddressAwarePatch.Apply(directory, backup);
                });
                if (!table.IsDisposed)
                {
                    ReadState();
                    Set("Status", result.Message);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                if (!table.IsDisposed) Set("Status", error.Message);
            }
            finally
            {
                preparingLaunch = false;
                if (!table.IsDisposed) actions.Enabled = true;
            }
        }
    }
}
