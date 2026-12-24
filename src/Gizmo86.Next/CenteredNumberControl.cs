using System.Globalization;
using System.ComponentModel;

/// <summary>A compact, dark numeric field with centered text and keyboard support.</summary>
sealed class CenteredNumberControl : UserControl
{
    readonly TextBox valueText = new()
    {
        BorderStyle = BorderStyle.None,
        TextAlign = HorizontalAlignment.Center,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        BackColor = V3UiTheme.Surface,
        ForeColor = V3UiTheme.Text,
        Font = V3UiTheme.CreateFont(12, FontStyle.Bold),
        Margin = Padding.Empty,
        TabStop = true
    };
    readonly Label readout = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        BackColor = V3UiTheme.Surface,
        ForeColor = V3UiTheme.Text,
        Font = V3UiTheme.CreateFont(12, FontStyle.Bold),
        UseCompatibleTextRendering = true,
        Margin = Padding.Empty
    };
    readonly Button decrement = MakeStepButton("−", "Decrease value");
    readonly Button increment = MakeStepButton("+", "Increase value");
    decimal minimum;
    decimal maximum = 100;
    decimal value;
    decimal step = 1;
    

    public CenteredNumberControl()
    {
        Height = V3UiTheme.Dips(this, V3UiTheme.FieldHeight);
        Width = 112;
        MinimumSize = new Size(V3UiTheme.Dips(this, 88), Height);
        BackColor = V3UiTheme.Surface;
        ForeColor = V3UiTheme.Text;
        Margin = Padding.Empty;
        TabStop = false;
        AccessibleRole = AccessibleRole.SpinButton;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = V3UiTheme.Surface,
            ColumnCount = 3,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = new Padding(1)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, V3UiTheme.Dips(this, 26)));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, V3UiTheme.Dips(this, 26)));
        layout.Controls.Add(decrement, 0, 0);
        var center = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = BackColor };
        valueText.Dock = DockStyle.None;
        center.Controls.Add(valueText);
        center.Controls.Add(readout);
        center.Resize += (_, _) =>
            valueText.SetBounds(0, Math.Max(0, (center.Height - valueText.Height) / 2), center.Width, valueText.Height);
        readout.Click += (_, _) => valueText.Focus();
        valueText.GotFocus += (_, _) => valueText.BringToFront();
        valueText.LostFocus += (_, _) => readout.BringToFront();
        valueText.TextChanged += (_, _) => readout.Text = valueText.Text;
        layout.Controls.Add(center, 1, 0);
        layout.Controls.Add(increment, 2, 0);
        Controls.Add(layout);

        decrement.Click += (_, _) => ChangeBy(-step);
        increment.Click += (_, _) => ChangeBy(step);
        valueText.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Up) { ChangeBy(step); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Down) { ChangeBy(-step); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Enter) { CommitText(); e.SuppressKeyPress = true; }
        };
        valueText.Validated += (_, _) => CommitText();
        UpdateText();
    }

    public event EventHandler? ValueChanged;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal? EmptyValue { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Minimum
    {
        get => minimum;
        set
        {
            if (value > maximum) throw new ArgumentOutOfRangeException(nameof(value));
            minimum = value;
            SetValue(this.value);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Maximum
    {
        get => maximum;
        set
        {
            if (value < minimum) throw new ArgumentOutOfRangeException(nameof(value));
            maximum = value;
            SetValue(this.value);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Value
    {
        get => value;
        set => SetValue(value);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public decimal Increment
    {
        get => step;
        set
        {
            if (value <= 0) throw new ArgumentOutOfRangeException(nameof(value));
            step = value;
        }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        decrement.Enabled = Enabled && this.value > minimum;
        increment.Enabled = Enabled && this.value < maximum;
        valueText.Enabled = Enabled;
        readout.ForeColor = Enabled ? V3UiTheme.Text : V3UiTheme.Muted;
    }

    void ChangeBy(decimal amount) {
        var basis = decimal.TryParse(valueText.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var typed)
            ? Math.Clamp(typed, minimum, maximum) : value;
        SetValue(basis + amount);
    }

    void SetValue(decimal requested)
    {
        decimal next = Math.Clamp(requested, minimum, maximum);
        if (next == value)
        {
            UpdateText();
            return;
        }
        value = next;
        UpdateText();
        decrement.Enabled = Enabled && value > minimum;
        increment.Enabled = Enabled && value < maximum;
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    void CommitText()
    {
        if (!decimal.TryParse(valueText.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var parsed))
        {
            if (EmptyValue is decimal fallback && string.IsNullOrWhiteSpace(valueText.Text)) SetValue(fallback);
            else UpdateText();
        }
        else SetValue(parsed);
    }

    void UpdateText()
    {
        valueText.Text = value.ToString(CultureInfo.CurrentCulture);
        decrement.Enabled = Enabled && value > minimum;
        increment.Enabled = Enabled && value < maximum;
    }

    static Button MakeStepButton(string text, string accessibleName) => new ContrastButton()
    {
        Text = text,
        AccessibleName = accessibleName,
        Tag = "number-step",
        Dock = DockStyle.Fill,
        Margin = Padding.Empty,
        Padding = Padding.Empty,
        FlatStyle = FlatStyle.Flat,
        UseVisualStyleBackColor = false,
        BackColor = V3UiTheme.Surface,
        ForeColor = V3UiTheme.Text,
        Font = V3UiTheme.CreateFont(10),
        TabStop = false,
        FlatAppearance = { BorderSize = 0, MouseOverBackColor = V3UiTheme.Hover }
    };
}
