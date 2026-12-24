using System.Drawing.Drawing2D;
using System.ComponentModel;

/// <summary>Keyboard-accessible, owner-drawn slider shared by the v3 desktop pages.</summary>
sealed class V3Slider : Control
{
    int minimum;
    int maximum = 100;
    int value;
    int smallChange = 1;
    int largeChange = 10;
    bool dragging;

    public event EventHandler? ValueChanged;
    public event EventHandler? Scroll;

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Minimum
    {
        get => minimum;
        set
        {
            minimum = value;
            if (maximum < minimum) maximum = minimum;
            SetValue(this.value, false);
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Maximum
    {
        get => maximum;
        set
        {
            maximum = Math.Max(minimum, value);
            SetValue(this.value, false);
            Invalidate();
        }
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Value
    {
        get => value;
        set => SetValue(value, false);
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SmallChange { get => smallChange; set => smallChange = Math.Max(1, value); }
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int LargeChange { get => largeChange; set => largeChange = Math.Max(1, value); }

    public V3Slider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.Slider;
        BackColor = V3UiTheme.Panel;
        ForeColor = V3UiTheme.Accent;
        Size = new Size(180, 30);
        MinimumSize = new Size(48, 24);
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown ||
        base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int next = e.KeyCode switch
        {
            Keys.Left or Keys.Down => value - smallChange,
            Keys.Right or Keys.Up => value + smallChange,
            Keys.PageDown => value - largeChange,
            Keys.PageUp => value + largeChange,
            Keys.Home => minimum,
            Keys.End => maximum,
            _ => value
        };
        if (next != value)
        {
            SetValue(next, true);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (!Enabled || e.Button != MouseButtons.Left) return;
        Focus();
        dragging = true;
        Capture = true;
        UpdateValueFromX(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging) UpdateValueFromX(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        dragging = false;
        Capture = false;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) dragging = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = DeviceDpi / 96f;
        float radius = Math.Max(6f, 7f * scale);
        float left = radius + 2f * scale;
        float right = Math.Max(left, ClientSize.Width - radius - 2f * scale);
        float y = ClientSize.Height / 2f;
        float fraction = maximum <= minimum ? 0f : (value - minimum) / (float)(maximum - minimum);
        float thumbX = left + (right - left) * fraction;
        float thickness = Math.Max(3f, 4f * scale);
        Color track = Enabled ? V3UiTheme.BorderStrong : V3UiTheme.Border;
        Color active = Enabled ? ForeColor : V3UiTheme.Muted;
        using (var unfilled = new Pen(track, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(unfilled, left, y, right, y);
        using (var filled = new Pen(active, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(filled, left, y, thumbX, y);
        using (var fill = new SolidBrush(Enabled ? V3UiTheme.Accent : V3UiTheme.Muted))
            g.FillEllipse(fill, thumbX - radius, y - radius, radius * 2, radius * 2);
        using (var outline = new Pen(Enabled ? V3UiTheme.Text : V3UiTheme.BorderStrong, Math.Max(1f, scale)))
            g.DrawEllipse(outline, thumbX - radius, y - radius, radius * 2, radius * 2);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -2, -2), V3UiTheme.Text, BackColor);
    }

    void UpdateValueFromX(int x)
    {
        float radius = Math.Max(6f, 7f * DeviceDpi / 96f);
        float left = radius + 2f * DeviceDpi / 96f;
        float right = Math.Max(left, ClientSize.Width - radius - 2f * DeviceDpi / 96f);
        float fraction = right <= left ? 0f : Math.Clamp((x - left) / (right - left), 0f, 1f);
        int next = minimum + (int)Math.Round((maximum - minimum) * fraction, MidpointRounding.AwayFromZero);
        SetValue(next, true);
    }

    void SetValue(int next, bool userInput)
    {
        int clamped = Math.Clamp(next, minimum, maximum);
        if (clamped == value) return;
        value = clamped;
        Invalidate();
        ValueChanged?.Invoke(this, EventArgs.Empty);
        if (userInput) Scroll?.Invoke(this, EventArgs.Empty);
    }
}
