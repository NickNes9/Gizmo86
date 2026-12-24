using System.IO.MemoryMappedFiles;

sealed partial class Workspace
{
    const int InvincibilityMagic = 0x47384931;

    Action AddInvincibilityControl(TableLayoutPanel table)
    {
        string[] names = ["Off", "Ignore hits", "Keep health"];
        var mode = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Enabled = false };
        Button[] options = names.Select(name =>
        {
            var button = ButtonFor(name, null, Dips(50));
            button.Padding = new Padding(Dips(5), 0, Dips(5), 0);
            int width = Math.Max(Dips(42), TextRenderer.MeasureText(name, button.Font).Width + Dips(16));
            button.MinimumSize = new(width, Dips(42));
            button.Width = width;
            return button;
        }).ToArray();
        mode.Controls.AddRange(options);
        AddV3Field(table, "Invincibility", mode);

        int? mappedPid = null;
        MemoryMappedViewAccessor? view = null;
        bool refreshing = false;
        void Disconnect()
        {
            view?.Dispose();
            view = null;
            mappedPid = null;
        }

        mode.Disposed += (_, _) => Disconnect();
        for (int i = 0; i < options.Length; i++)
        {
            int index = i;
            options[i].AccessibleName = $"Invincibility: {names[i]}";
            V3UiTheme.ApplySubviewButtonState(options[i], i == 0);
            options[i].Click += (_, _) =>
            {
                if (refreshing || view is null || mappedPid != processId || view.ReadInt32(0) != InvincibilityMagic) return;
                view.Write(sizeof(int), index);
                LogPitfallEvent($"Invincibility requested · PID {mappedPid} · {names[index]}");
                Set("Edit status", $"Invincibility: {names[index]}.");
            };
        }

        return () =>
        {
            if (processId != mappedPid)
            {
                Disconnect();
                if (processId is int pid)
                {
                    try
                    {
                        using var map = MemoryMappedFile.OpenExisting($@"Local\Gizmo86-Invincibility-v1-{pid}",
                            MemoryMappedFileRights.ReadWrite);
                        view = map.CreateViewAccessor(0, sizeof(int) * 2, MemoryMappedFileAccess.ReadWrite);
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
                mode.Enabled = view?.ReadInt32(0) == InvincibilityMagic;
                int selected = mode.Enabled ? view!.ReadInt32(sizeof(int)) : 0;
                if ((uint)selected >= (uint)options.Length) selected = 0;
                for (int i = 0; i < options.Length; i++) V3UiTheme.ApplySubviewButtonState(options[i], i == selected);
            }
            finally { refreshing = false; }
        };
    }
}
