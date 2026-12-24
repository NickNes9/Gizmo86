using System.Net.NetworkInformation;
using System.Net.Sockets;

sealed partial class Workspace
{
    void OpenMultiplayer(string page)
    {
        pageHost.AutoScroll = false;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            BackColor = Surface, Padding = new(Dips(8)) };
        root.ColumnStyles.Add(new(SizeType.Percent, 72));
        root.ColumnStyles.Add(new(SizeType.Percent, 28));
        root.RowStyles.Add(new(SizeType.AutoSize));
        root.RowStyles.Add(new(SizeType.Percent, 100));
        var header = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1,
            RowCount = 2, Margin = new(0, 0, 0, Dips(14)) };
        header.Controls.Add(new Label { Text = page == "Session" ? "Session · WIP" : $"Multiplayer · WIP · {page}",
            AutoSize = true, ForeColor = Ink, Font = V3UiTheme.CreateFont(20, FontStyle.Bold), Margin = new(0, 0, 0, Dips(3)) }, 0, 0);
        header.Controls.Add(new Label { Text = "UI groundwork only · no multiplayer connection is active yet.",
            AutoSize = true, ForeColor = Muted, Margin = new(0) }, 0, 1);
        root.Controls.Add(header, 0, 0);
        root.SetColumnSpan(header, 2);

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
        root.Controls.Add(CreateSessionDetails(
            ("Players", "0 / 4"),
            ("Map status", "Not connected"),
            ("Invite", "Available after relay setup")), 1, 1);

        AddLabel("Room code / address", 0);
        var code = MultiplayerText("Available after relay setup", readOnly: true);
        content.Controls.Add(code, 1, 0);
        AddLabel("Room password", 1);
        var passwordRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = true, Margin = new(0) };
        var password = MultiplayerText("Optional password", password: true, width: Dips(220));
        password.AccessibleName = "Room password";
        var show = new V3CheckBox { Text = "Show password", AutoSize = true, ForeColor = Ink,
            BackColor = PanelColor, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
            Margin = new(8, 8, 8, 0) };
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
        int playerTableWidth = Dips(120) + Dips(120) + Dips(60);
        var players = new ListView { Anchor = AnchorStyles.Top | AnchorStyles.Left,
            Width = playerTableWidth, Height = Dips(150), View = View.Details,
            FullRowSelect = true, BackColor = PanelColor, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle,
            AccessibleName = "Players in hosted session" };
        players.Columns.Add("Player", Dips(120));
        players.Columns.Add("Level", Dips(120));
        players.Columns.Add("Ping", Dips(60));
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
                Set("Status", "The clipboard is busy. Try copying again.");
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
        root.Controls.Add(CreateSessionDetails(
            ("Players", "0 / 4"),
            ("Map status", "Not connected"),
            ("Connection", "Direct invite")), 1, 1);
        content.Controls.Add(new Label { Text = "Direct connection", AutoSize = true, ForeColor = Accent,
            Font = V3UiTheme.CreateFont(11, FontStyle.Bold), Margin = new(0, 0, 0, Dips(8)) }, 0, 0);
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
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            BackColor = Surface, Margin = new(0) };
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        root.Controls.Add(layout, 0, 1);
        root.Controls.Add(CreateSessionDetails(
            ("Players", "0 / 4"),
            ("Map status", "Not connected"),
            ("Invite", "Join or host to create one")), 1, 1);

        var navigation = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false,
            BackColor = Surface, FlowDirection = FlowDirection.LeftToRight, Margin = new(0, 0, 0, Dips(8)),
            Padding = new(0) };
        var chatButton = ButtonFor("Chat", null, Dips(96));
        var actionsButton = ButtonFor("Actions", null, Dips(104));
        var statisticsButton = ButtonFor("Statistics", null, Dips(120));
        navigation.Controls.AddRange([chatButton, actionsButton, statisticsButton]);
        layout.Controls.Add(navigation, 0, 0);

        var content = new Panel { Dock = DockStyle.Fill, BackColor = Surface };
        var chat = new Panel { Dock = DockStyle.Fill, BackColor = Surface };
        var actions = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Visible = false };
        var statistics = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Visible = false };
        content.Controls.AddRange([chat, actions, statistics]);
        layout.Controls.Add(content, 0, 1);

        void SelectSection(string section)
        {
            chat.Visible = section == "Chat";
            actions.Visible = section == "Actions";
            statistics.Visible = section == "Statistics";
            (section switch { "Actions" => actions, "Statistics" => statistics, _ => chat }).BringToFront();
            V3UiTheme.ApplySubviewButtonState(chatButton, section == "Chat");
            V3UiTheme.ApplySubviewButtonState(actionsButton, section == "Actions");
            V3UiTheme.ApplySubviewButtonState(statisticsButton, section == "Statistics");
        }
        chatButton.Click += (_, _) => SelectSection("Chat");
        actionsButton.Click += (_, _) => SelectSection("Actions");
        statisticsButton.Click += (_, _) => SelectSection("Statistics");
        SelectSection("Chat");

        var chatLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Padding = new(Dips(8)) };
        chatLayout.RowStyles.Add(new(SizeType.Percent, 100));
        chatLayout.RowStyles.Add(new(SizeType.AutoSize));
        var log = new V3RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BackColor = PanelColor, ForeColor = Muted,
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
            Dock = DockStyle.Top, AutoSize = true, ForeColor = Muted, Padding = new(Dips(12)) });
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
            Width = width > 0 ? width : Dips(320), Height = Dips(30), BackColor = PanelColor, ForeColor = readOnly ? Muted : Ink,
            BorderStyle = BorderStyle.FixedSingle, Margin = new(0, Dips(1), 0, Dips(8)) };

    Control CreateSessionDetails(params (string Name, string Value)[] details)
    {
        var card = new Panel { Dock = DockStyle.Top, AutoSize = true, BackColor = PanelColor,
            Padding = new(Dips(14)), Margin = new(Dips(12), 0, 0, 0), AccessibleRole = AccessibleRole.Grouping,
            AccessibleName = "Session details" };
        var layout = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1,
            Margin = new(0) };
        layout.Controls.Add(new Label { Text = "SESSION DETAILS", AutoSize = true, ForeColor = Accent,
            Font = V3UiTheme.CreateFont(9, FontStyle.Bold), Margin = new(0, 0, 0, Dips(12)) }, 0, 0);
        foreach ((string name, string value) in details)
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1,
                Margin = new(0, 0, 0, Dips(10)) };
            row.Controls.Add(new Label { Text = name, AutoSize = true, ForeColor = Muted,
                Margin = new(0, 0, 0, Dips(2)) }, 0, 0);
            row.Controls.Add(new Label { Text = value, AutoSize = true, ForeColor = Ink,
                MaximumSize = new(Dips(230), 0), Margin = new(0) }, 0, 1);
            layout.Controls.Add(row, 0, layout.RowCount++);
        }
        card.Controls.Add(layout);
        return card;
    }
}
