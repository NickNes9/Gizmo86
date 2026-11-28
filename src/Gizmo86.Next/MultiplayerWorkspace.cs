using System.Net.NetworkInformation;
using System.Net.Sockets;

sealed partial class Workspace
{
    void OpenMultiplayer(string page)
    {
        pageHost.AutoScroll = false;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Surface, Padding = new(Dips(8)) };
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1,
            RowCount = 2, Margin = new(0, 0, 0, Dips(14)) };
        header.Controls.Add(new Label { Text = page == "Session" ? "Session" : $"Multiplayer · {page}",
            AutoSize = true, ForeColor = Ink, Font = new("Segoe UI", 20, FontStyle.Bold), Margin = new(0, 0, 0, Dips(3)) }, 0, 0);
        header.Controls.Add(new Label { Text = "UI groundwork only · no multiplayer connection is active yet.",
            AutoSize = true, ForeColor = Muted, Margin = new(0) }, 0, 1);
        root.Controls.Add(header, 0, 0);

        if (page == "Host")
            BuildHostPage(root);
        else if (page == "Join")
            BuildJoinPage(root);
        else
            BuildSessionPage(root);

        pageHost.Controls.Add(root);
    }

    void BuildHostPage(TableLayoutPanel root)
    {
        var content = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
            RowCount = 6, Margin = new(0) };
        content.ColumnStyles.Add(new(SizeType.Absolute, Dips(190)));
        content.ColumnStyles.Add(new(SizeType.Percent, 100));
        root.Controls.Add(content, 0, 1);

        AddLabel("Room code / address", 0);
        var code = MultiplayerText("Available after relay setup", readOnly: true);
        content.Controls.Add(code, 1, 0);
        AddLabel("Room password", 1);
        var passwordRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true, Margin = new(0) };
        var password = MultiplayerText("Optional password", password: true, width: Dips(220));
        password.AccessibleName = "Room password";
        var show = new CheckBox { Text = "Show password", AutoSize = true, ForeColor = Ink, Margin = new(8, 8, 8, 0) };
        var copy = ButtonFor("Copy password", () =>
        {
            if (password.Text.Length != 0) CopyHostValue(password.Text);
        });
        copy.Enabled = false;
        show.CheckedChanged += (_, _) => password.UseSystemPasswordChar = !show.Checked;
        password.TextChanged += (_, _) => copy.Enabled = password.Text.Length != 0;
        passwordRow.Controls.AddRange([password, show, copy]);
        content.Controls.Add(passwordRow, 1, 1);
        AddLabel("Players", 2);
        var players = new ListView { Dock = DockStyle.Top, Height = Dips(150), View = View.Details,
            FullRowSelect = true, BackColor = PanelColor, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle,
            Enabled = false, AccessibleName = "Players in hosted session" };
        players.Columns.Add("Player", Dips(180));
        players.Columns.Add("Level", Dips(180));
        players.Columns.Add("Ping", Dips(80));
        players.Items.Add(new ListViewItem("Waiting for networking support"));
        content.Controls.Add(players, 1, 2);
        AddLabel("Host controls", 3);
        var controls = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true,
            Margin = new(0), Padding = new(0) };
        var host = ButtonFor("Start hosting", null, Dips(140));
        host.Enabled = false;
        var kick = ButtonFor("Kick selected", null, Dips(140));
        kick.Enabled = false;
        controls.Controls.AddRange([host, kick]);
        content.Controls.Add(controls, 1, 3);
        AddLabel("Status", 4);
        content.Controls.Add(new Label { Text = "Hosting is unavailable until the relay is connected.",
            AutoSize = true, MaximumSize = new(Dips(720), 0), ForeColor = Muted, Margin = new(0, Dips(4), 0, Dips(8)) }, 1, 4);
        AddLabel("Local IPv4 addresses", 5);
        string addresses;
        try
        {
            addresses = string.Join(", ", NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up &&
                    adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                .Select(entry => entry.Address)
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork)
                .Select(address => address.ToString()).Distinct(StringComparer.Ordinal));
        }
        catch (NetworkInformationException) { addresses = ""; }
        var localAddress = MultiplayerText("", readOnly: true);
        localAddress.Text = addresses.Length == 0 ? "No active IPv4 address" : addresses;
        localAddress.AccessibleName = "Local IPv4 addresses";
        content.Controls.Add(localAddress, 1, 5);

        void CopyHostValue(string value)
        {
            try { Clipboard.SetText(value); }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                MessageBox.Show(this, "The clipboard is busy. Try copying again.", "Copy password");
            }
        }

        void AddLabel(string text, int row) => content.Controls.Add(new Label { Text = text, AutoSize = true,
            ForeColor = Ink, Margin = new(0, Dips(5), Dips(8), Dips(8)) }, 0, row);
    }

    void BuildJoinPage(TableLayoutPanel root)
    {
        var content = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
            RowCount = 6, Margin = new(0) };
        content.ColumnStyles.Add(new(SizeType.Absolute, Dips(190)));
        content.ColumnStyles.Add(new(SizeType.Percent, 100));
        root.Controls.Add(content, 0, 1);
        content.Controls.Add(new Label { Text = "Direct connection", AutoSize = true, ForeColor = Accent,
            Font = new("Segoe UI", 11, FontStyle.Bold), Margin = new(0, 0, 0, Dips(8)) }, 0, 0);
        content.SetColumnSpan(content.GetControlFromPosition(0, 0)!, 2);
        AddField("Room code or address", "Enter host code or IP", 1);
        AddField("Password", "Room password", 2, password: true);
        var connect = ButtonFor("Connect", null, Dips(120));
        connect.Enabled = false;
        content.Controls.Add(connect, 1, 3);
        var browser = ButtonFor("Browse public rooms", null, Dips(180));
        browser.Enabled = false;
        content.Controls.Add(browser, 1, 4);
        content.Controls.Add(new Label { Text = "Direct joining will be added first. A public room browser is a later feature.",
            AutoSize = true, ForeColor = Muted, Margin = new(0, Dips(10), 0, 0) }, 1, 5);

        void AddField(string label, string placeholder, int row, bool password = false)
        {
            content.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ink,
                Margin = new(0, Dips(5), Dips(8), Dips(8)) }, 0, row);
            content.Controls.Add(MultiplayerText(placeholder, password: password), 1, row);
        }
    }

    void BuildSessionPage(TableLayoutPanel root)
    {
        var tabs = new TabControl { Dock = DockStyle.Fill, BackColor = Surface, ForeColor = Ink };
        root.Controls.Add(tabs, 0, 1);
        var chat = new TabPage("Chat") { BackColor = Surface };
        var actions = new TabPage("Actions") { BackColor = Surface };
        var statistics = new TabPage("Statistics") { BackColor = Surface };
        tabs.TabPages.AddRange([chat, actions, statistics]);

        var chatLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Padding = new(Dips(8)) };
        chatLayout.RowStyles.Add(new(SizeType.Percent, 100));
        chatLayout.RowStyles.Add(new(SizeType.AutoSize));
        var log = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BackColor = PanelColor, ForeColor = Muted,
            BorderStyle = BorderStyle.None, Text = "Join or host a session to see chat." };
        var sendRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        var message = MultiplayerText("Message", width: Dips(420));
        var send = ButtonFor("Send", null, Dips(96));
        message.Enabled = send.Enabled = false;
        sendRow.Controls.AddRange([message, send]);
        chatLayout.Controls.Add(log, 0, 0);
        chatLayout.Controls.Add(sendRow, 0, 1);
        chat.Controls.Add(chatLayout);

        actions.Controls.Add(new Label { Text = "Player actions and shared session events will appear here once connected.",
            AutoSize = true, ForeColor = Muted, Padding = new(Dips(12)) });
        var stats = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
            RowCount = 5, Padding = new(Dips(12)) };
        stats.ColumnStyles.Add(new(SizeType.Absolute, Dips(210)));
        stats.ColumnStyles.Add(new(SizeType.Percent, 100));
        string[] names = ["Players", "Current level", "Session time", "Shared actions", "Connection"];
        for (int row = 0; row < names.Length; row++)
        {
            string name = names[row];
            stats.Controls.Add(new Label { Text = name, AutoSize = true, ForeColor = Ink, Margin = new(0, Dips(3), 0, Dips(7)) }, 0, row);
            stats.Controls.Add(new Label { Text = "—", AutoSize = true, ForeColor = Muted, Margin = new(0, Dips(3), 0, Dips(7)) }, 1, row);
        }
        statistics.Controls.Add(stats);
    }

    TextBox MultiplayerText(string placeholder, bool readOnly = false, bool password = false, int width = 0)
        => new() { Text = readOnly ? placeholder : "", PlaceholderText = readOnly ? "" : placeholder,
            ReadOnly = readOnly, UseSystemPasswordChar = password,
            Width = width > 0 ? width : Dips(420), Height = Dips(30), BackColor = PanelColor, ForeColor = readOnly ? Muted : Ink,
            BorderStyle = BorderStyle.FixedSingle, Margin = new(0, Dips(1), 0, Dips(8)) };
}
