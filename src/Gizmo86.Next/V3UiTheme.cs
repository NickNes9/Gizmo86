using System.Drawing.Text;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

/// <summary>Shared colors, type and control drawing for the Gizmo v3 desktop interface.</summary>
static class V3UiTheme
{
    public const int FieldHeight = 42;
    // The HTML reference embeds Jost-Variable.ttf. Use that exact family file
    // in the desktop UI so the rendered shapes and weight match the prototype.
    const string PrimaryFontName = "Jost Medium";
    static readonly PrivateFontCollection bundledFonts = new();
    static FontFamily? primaryFamily;
    static FontFamily? wordmarkFamily;
    static bool initialized;
    static readonly ConditionalWeakTable<Control, object> themedContainers = new();
    static readonly ConditionalWeakTable<ComboBox, object> themedComboBoxes = new();
    static readonly ConditionalWeakTable<Button, object> roundedActionButtons = new();
    static readonly ConditionalWeakTable<ListBox, object> themedListBoxes = new();
    static readonly ConditionalWeakTable<ListView, object> themedListViews = new();
    static readonly ConditionalWeakTable<TreeView, object> themedTreeViews = new();
    static readonly ConditionalWeakTable<Control, object> themedNativeScrollbars = new();

    const int LvmFirst = 0x1000;
    const int LvmSetBkColor = LvmFirst + 1;
    const int LvmSetTextBkColor = LvmFirst + 38;
    const int EmSetMargins = 0x00D3;
    const int EcLeftMargin = 0x0001;
    const int EcRightMargin = 0x0002;

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeComboBoxInfo
    {
        public int Size;
        public NativeRect Item;
        public NativeRect Button;
        public uint ButtonState;
        public IntPtr Combo;
        public IntPtr ItemWindow;
        public IntPtr ListWindow;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetComboBoxInfo(IntPtr combo, ref NativeComboBoxInfo info);

    internal static void SendNativeMessage(IntPtr window, int message, int colorRef)
        => _ = SendMessageW(window, message, IntPtr.Zero, new IntPtr(colorRef));

    internal static void ApplyDarkControlTheme(Control control)
    {
        if (!control.IsHandleCreated) return;
        try { _ = SetWindowTheme(control.Handle, DarkScrollbarTheme, null); }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    internal static void ApplyDefaultComboTheme(Control control)
    {
        if (!control.IsHandleCreated) return;
        try { _ = SetWindowTheme(control.Handle, "", ""); }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    internal static void ApplyComboDropDownTheme(ComboBox combo)
    {
        if (!combo.IsHandleCreated) return;
        var info = new NativeComboBoxInfo { Size = Marshal.SizeOf<NativeComboBoxInfo>() };
        if (!GetComboBoxInfo(combo.Handle, ref info) || info.ListWindow == IntPtr.Zero) return;
        try { _ = SetWindowTheme(info.ListWindow, DarkScrollbarTheme, null); }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    internal static void ApplyTextInputMargins(TextBox textBox)
    {
        if (!textBox.IsHandleCreated) return;
        int margin = Math.Clamp(Dips(textBox, 9), 0, ushort.MaxValue);
        int packedMargins = margin | (margin << 16);
        _ = SendMessageW(textBox.Handle, EmSetMargins,
            new IntPtr(EcLeftMargin | EcRightMargin), new IntPtr(packedMargins));
    }

    internal static void DrawInputOutline(Control control, Graphics graphics)
    {
        if (control.ClientSize.Width <= 1 || control.ClientSize.Height <= 1) return;
        Color color = !control.Enabled ? Border : control.Focused ? Accent : BorderStrong;
        using var outline = new Pen(color, Math.Max(1f, control.DeviceDpi / 96f));
        graphics.DrawRectangle(outline, 0, 0, control.ClientSize.Width - 1, control.ClientSize.Height - 1);
    }

    // Windows paints built-in WinForms scrollbars outside the control's client
    // area, so BackColor/owner drawing cannot bring them into the v3 palette.
    // DarkMode_Explorer is a Windows theme subclass (best effort); controls keep
    // their explicit client colors, and unsupported Windows versions simply
    // retain their normal scrollbar behavior.
    const string DarkScrollbarTheme = "DarkMode_Explorer";

    const uint DwmwaBorderColor = 34;
    const uint DwmwaCaptionColor = 35;
    const uint DwmwaTextColor = 36;

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, uint attribute, ref int value, uint valueSize);

    // Shared tokens mirror the approved CSS in docs/ui/gizmo86-subpages.html.
    public static readonly Color PalettePrimary = Color.FromArgb(22, 24, 27);       // #16181B
    public static readonly Color PaletteSecondary = Color.FromArgb(32, 36, 42);     // #20242A
    public static readonly Color PaletteTertiary = Color.FromArgb(37, 42, 49);      // #252A31
    public static readonly Color AccentWarm = Color.FromArgb(239, 169, 91);         // #EFA95B
    public static readonly Color AccentCool = Color.FromArgb(142, 166, 184);         // #8EA6B8
    public static readonly Color White = Color.FromArgb(232, 235, 239);             // #E8EBEF
    public static readonly Color Black = Color.FromArgb(16, 18, 20);                // #101214

    public static readonly Color Surface = PalettePrimary;
    public static readonly Color Panel = PaletteSecondary;
    public static readonly Color Raised = PaletteTertiary;
    public static readonly Color Input = Color.FromArgb(23, 25, 28);
    public static readonly Color Border = Color.FromArgb(54, 60, 68); // #363C44
    public static readonly Color BorderStrong = Color.FromArgb(66, 71, 78); // #42474E
    public static readonly Color Text = Color.FromArgb(232, 235, 239); // #E8EBEF
    public static readonly Color Muted = Color.FromArgb(163, 171, 181); // #A3ABB5
    public static readonly Color Accent = AccentWarm;
    public static readonly Color AccentSecondary = AccentCool;
    public static readonly Color AccentText = PaletteSecondary;
    public static readonly Color Hover = Color.FromArgb(51, 46, 40); // #332E28
    public static readonly Color Good = Color.FromArgb(119, 211, 164); // #77D3A4
    public static readonly Color Error = Color.FromArgb(239, 115, 115); // #EF7373
    public static readonly Color Danger = Color.FromArgb(126, 47, 47);
    public static readonly Color DangerBorder = Color.FromArgb(190, 94, 86);
    public static readonly Color DangerHover = Color.FromArgb(151, 56, 54);
    public static readonly Color NavHover = Color.FromArgb(49, 43, 34);
    public static readonly Color NavSelected = Color.FromArgb(43, 39, 33);

    /// <summary>Matches the native title bar to v3 without changing Windows-wide theme settings.</summary>
    public static void ApplyWindowChrome(Control window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) || !window.IsHandleCreated) return;

        SetDwmColor(window.Handle, DwmwaBorderColor, Border);
        SetDwmColor(window.Handle, DwmwaCaptionColor, Panel);
        SetDwmColor(window.Handle, DwmwaTextColor, Text);
    }

    static void SetDwmColor(IntPtr handle, uint attribute, Color color)
    {
        // DWM expects COLORREF byte order (0x00BBGGRR), not ARGB.
        int colorRef = color.R | (color.G << 8) | (color.B << 16);
        try { _ = DwmSetWindowAttribute(handle, attribute, ref colorRef, sizeof(int)); }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    public static void Initialize()
    {
        if (initialized) return;
        initialized = true;
        string fontDirectory = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts");
        // This is the same variable font embedded by the HTML prototype; select
        // its Jost Medium named face for the desktop's regular-weight controls.
        LoadFont(Path.Combine(fontDirectory, "Jost-Variable.ttf"), PrimaryFontName, family => primaryFamily = family);
        LoadFont(Path.Combine(fontDirectory, "Geist-Bold.ttf"), "Geist", family => wordmarkFamily = family);
    }

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int AddFontResourceExW(string path, uint flags, IntPtr reserved);

    [DllImport("gdi32.dll", ExactSpelling = true)]
    static extern IntPtr AddFontMemResourceEx(byte[] fontBytes, uint length, IntPtr reserved, out uint fontsAdded);

    internal static Font CreateWordmarkFont(float size)
    {
        Initialize();
        if (wordmarkFamily is null) return CreateFont(size, FontStyle.Bold);
        FontStyle style = wordmarkFamily.IsStyleAvailable(FontStyle.Bold) ? FontStyle.Bold : FontStyle.Regular;
        return new Font(wordmarkFamily, size, style);
    }

    static void LoadFont(string path, string expectedFamily, Action<FontFamily> assign)
    {
        if (!File.Exists(path)) return;
        try
        {
            // Native edit controls resolve fonts through GDI. A process-local
            // memory registration gives them another path if file registration fails.
            if (AddFontResourceExW(path, 0x10, IntPtr.Zero) == 0)
            {
                byte[] bytes = File.ReadAllBytes(path);
                _ = AddFontMemResourceEx(bytes, (uint)bytes.Length, IntPtr.Zero, out _);
            }
            bundledFonts.AddFontFile(path);
            FontFamily? family = bundledFonts.Families.FirstOrDefault(candidate =>
                string.Equals(candidate.Name, expectedFamily, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(candidate.Name, expectedFamily + " Medium", StringComparison.OrdinalIgnoreCase));
            if (family is not null) assign(family);
        }
        catch (ArgumentException) { }
        catch (ExternalException) { }
    }

    public static Font CreateFont(float size, FontStyle style = FontStyle.Regular,
        bool clean = false, GraphicsUnit unit = GraphicsUnit.Point)
    {
        Initialize();
        // Every app control uses Jost. The retained `clean` parameter keeps older
        // call sites source-compatible; it no longer switches the UI to Manrope.
        _ = clean;
        FontFamily? family = primaryFamily;
        if (family is not null)
        {
            try { return new Font(family, size, style, unit); }
            catch (ArgumentException) { return new Font(family, size, FontStyle.Regular, unit); }
        }
        try { return new Font(PrimaryFontName, size, style, unit); }
        catch (ArgumentException) { return new Font("Segoe UI", size, style, unit); }
    }

    internal static void DrawText(Graphics graphics, string? text, Font font, Rectangle bounds,
        Color color, TextFormatFlags flags)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0 || string.IsNullOrEmpty(text)) return;
        using var format = new StringFormat
        {
            Alignment = flags.HasFlag(TextFormatFlags.Right) ? StringAlignment.Far :
                flags.HasFlag(TextFormatFlags.HorizontalCenter) ? StringAlignment.Center : StringAlignment.Near,
            LineAlignment = flags.HasFlag(TextFormatFlags.Bottom) ? StringAlignment.Far :
                flags.HasFlag(TextFormatFlags.VerticalCenter) ? StringAlignment.Center : StringAlignment.Near,
            Trimming = flags.HasFlag(TextFormatFlags.EndEllipsis) ? StringTrimming.EllipsisCharacter : StringTrimming.None
        };
        if (!flags.HasFlag(TextFormatFlags.WordBreak)) format.FormatFlags |= StringFormatFlags.NoWrap;
        if (flags.HasFlag(TextFormatFlags.RightToLeft)) format.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
        using var brush = new SolidBrush(color);
        graphics.DrawString(text, font, brush, bounds, format);
    }

    public static void ApplySubviewButtonState(Button button, bool selected)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.UseVisualStyleBackColor = false;
        button.BackColor = selected ? Accent : Raised;
        button.ForeColor = selected ? AccentText : Text;
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.BorderSize = selected ? 0 : 1;
        button.FlatAppearance.MouseOverBackColor = selected ? Accent : Hover;
    }

    public static void ApplyToolStrip(ToolStrip strip)
    {
        strip.BackColor = Panel;
        strip.ForeColor = Text;
        strip.RenderMode = ToolStripRenderMode.Professional;
        strip.Renderer = new ToolStripProfessionalRenderer(new V3ToolStripColorTable());
        ApplyToolStripItems(strip.Items);
    }

    public static ToolTip CreateToolTip(int initialDelay = 450, int reshowDelay = 100, int autoPopDelay = 8000)
    {
        var tip = new ToolTip
        {
            OwnerDraw = true,
            BackColor = Panel,
            ForeColor = Text,
            InitialDelay = Math.Max(0, initialDelay),
            ReshowDelay = Math.Max(0, reshowDelay),
            AutoPopDelay = Math.Max(1, autoPopDelay)
        };
        tip.Popup += (_, e) =>
        {
            if (e.AssociatedControl is not Control control) return;
            string? text = tip.GetToolTip(control);
            if (string.IsNullOrWhiteSpace(text)) return;
            float scale = Math.Max(1f, control.DeviceDpi / 96f);
            using Font font = CreateFont(9, clean: true);
            int horizontalPadding = (int)Math.Ceiling(18 * scale);
            int verticalPadding = (int)Math.Ceiling(14 * scale);
            int maxWidth = (int)Math.Ceiling(400 * scale);
            Size measured = TextRenderer.MeasureText(text, font,
                new Size(maxWidth - horizontalPadding, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            e.ToolTipSize = new Size(Math.Min(maxWidth, measured.Width + horizontalPadding),
                Math.Max((int)Math.Ceiling(28 * scale), measured.Height + verticalPadding));
        };
        ApplyToolTipDrawing(tip);
        return tip;
    }

    static ToolTip ApplyToolTipDrawing(ToolTip tip)
    {
        tip.Draw += (_, e) =>
        {
            Rectangle bounds = e.Bounds;
            using (var background = new SolidBrush(Panel))
                e.Graphics.FillRectangle(background, bounds);
            float scale = e.AssociatedControl?.DeviceDpi / 96f ?? 1f;
            using (var outline = new Pen(BorderStrong, Math.Max(1f, scale)))
                e.Graphics.DrawRectangle(outline, bounds.Left, bounds.Top, Math.Max(0, bounds.Width - 1), Math.Max(0, bounds.Height - 1));
            using Font font = CreateFont(9, clean: true);
            V3UiTheme.DrawText(e.Graphics, e.ToolTipText, font,
                Rectangle.Inflate(bounds, -(int)Math.Ceiling(8 * scale), -(int)Math.Ceiling(5 * scale)),
                Text, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        };
        return tip;
    }

    static void ApplyToolStripItems(ToolStripItemCollection items)
    {
        foreach (ToolStripItem item in items)
        {
            item.BackColor = Panel;
            item.ForeColor = Text;
            item.Font = CreateFont(10, clean: true);
            if (item is ToolStripDropDownItem { DropDown: { } dropDown })
                ApplyToolStrip(dropDown);
        }
    }

    public static int Dips(Control control, int value) =>
        (int)Math.Ceiling(value * control.DeviceDpi / 96d);

    public static void ApplyPage(Control root)
    {
        ApplyControl(root);
        if (root is CenteredNumberControl) return;
        foreach (Control control in root.Controls)
            ApplyPage(control);
    }

    static void ApplyControl(Control control)
    {
        if (control.BackColor == SystemColors.Control && control is not Label)
            control.BackColor = Panel;
        if (control.ForeColor == SystemColors.ControlText)
            control.ForeColor = Text;

        if (control.ContextMenuStrip is { } menu)
            ApplyToolStrip(menu);

        if (control is TextBoxBase textBox)
        {
            textBox.BackColor = Input;
            textBox.ForeColor = Text;
            textBox.Font = CreateFont(10);
            // Single-line fields use the same comfortable height as selectors
            // and leave consistent space between the text and their outline.
            if (textBox is TextBox { Multiline: false } edit)
            {
                edit.AutoSize = false;
                edit.Height = Dips(edit, FieldHeight);
                if (edit is not V3TextBox) edit.BorderStyle = BorderStyle.FixedSingle;
            }
            else if (textBox is not V3TextBox && textBox is not V3RichTextBox)
            {
                textBox.BorderStyle = BorderStyle.FixedSingle;
            }
        }
        else if (control is ListBox listBox)
        {
            listBox.BackColor = Input;
            listBox.ForeColor = Text;
            listBox.Font = CreateFont(10, clean: true);
            listBox.DrawMode = DrawMode.OwnerDrawFixed;
            listBox.ItemHeight = Dips(listBox, 28);
            if (!themedListBoxes.TryGetValue(listBox, out _))
            {
                themedListBoxes.Add(listBox, new object());
                listBox.DrawItem += DrawListBoxItem;
            }
        }
        else if (control is DataGridView grid)
        {
            grid.BackgroundColor = Surface;
            grid.GridColor = Border;
            grid.DefaultCellStyle.BackColor = Surface;
            grid.DefaultCellStyle.ForeColor = Text;
            grid.DefaultCellStyle.SelectionBackColor = Hover;
            grid.DefaultCellStyle.SelectionForeColor = Text;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Surface;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            grid.RowHeadersDefaultCellStyle.BackColor = Raised;
            grid.RowHeadersDefaultCellStyle.ForeColor = Text;
            grid.EnableHeadersVisualStyles = false;
            grid.Font = CreateFont(9.5f, clean: true);
        }
        else if (control is TreeView tree)
        {
            tree.BackColor = Input;
            tree.ForeColor = Text;
            tree.Font = CreateFont(10, clean: true);
            tree.HideSelection = false;
            tree.DrawMode = TreeViewDrawMode.OwnerDrawText;
            if (!themedTreeViews.TryGetValue(tree, out _))
            {
                themedTreeViews.Add(tree, new object());
                tree.DrawNode += DrawTreeNode;
            }
        }
        else if (control is ComboBox combo)
        {
            combo.BackColor = Input;
            combo.ForeColor = Text;
            combo.Font = CreateFont(10, clean: true);
            combo.FlatStyle = FlatStyle.Flat;
            combo.DrawMode = DrawMode.OwnerDrawFixed;
            combo.Height = Dips(combo, FieldHeight);
            combo.ItemHeight = Dips(combo, 30);
            combo.MaxDropDownItems = 12;
            if (!themedComboBoxes.TryGetValue(combo, out _))
            {
                themedComboBoxes.Add(combo, new object());
                combo.DrawItem += DrawComboItem;
            }
        }
        else if (control is CheckBox checkBox)
        {
            checkBox.BackColor = checkBox.Parent?.BackColor ?? Panel;
            checkBox.ForeColor = Text;
            checkBox.Font = CreateFont(10, clean: true);
            checkBox.FlatStyle = FlatStyle.Flat;
            checkBox.UseVisualStyleBackColor = false;
            checkBox.CheckAlign = ContentAlignment.MiddleLeft;
            checkBox.TextAlign = ContentAlignment.MiddleLeft;
            checkBox.Padding = new Padding(Dips(checkBox, 2), 0, Dips(checkBox, 3), 0);
        }
        else if (control is Button button)
        {
            bool alreadyV3Styled = button.FlatStyle == FlatStyle.Flat;
            int height = Dips(button, FieldHeight);
            if (!IsSymbolFont(button.Font)) button.Font = CreateFont(10, clean: true);
            int captionWidth = button.AutoSize && button.Text.Length > 0
                ? TextRenderer.MeasureText(button.Text, button.Font).Width + button.Padding.Horizontal + Dips(button, 20)
                : 0;
            button.AutoSize = false;
            button.Height = height;
            button.MinimumSize = new Size(Math.Max(captionWidth, Math.Max(height, button.MinimumSize.Width)), height);
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            // Keep deliberately selected/semantic colors from each page. Only
            // replace the stock WinForms defaults during the shared theme pass.
            if (button.BackColor == SystemColors.Control) button.BackColor = Raised;
            if (button.ForeColor == SystemColors.ControlText) button.ForeColor = Text;

            if (!alreadyV3Styled)
            {
                button.FlatAppearance.BorderColor = Border;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.MouseOverBackColor = Hover;
            }
            if (button is not V3NavigationButton) ApplyRoundedActionButton(button);
        }
        else if (control is NumericUpDown numeric)
        {
            numeric.BackColor = Input;
            numeric.ForeColor = Text;
            numeric.Font = CreateFont(10, clean: true);
            numeric.BorderStyle = BorderStyle.FixedSingle;
            numeric.Height = Dips(numeric, FieldHeight);
        }
        else if (control is ListView listView)
        {
            listView.BackColor = Input;
            listView.ForeColor = Text;
            listView.Font = CreateFont(10, clean: true);
            // Dynamic pages can revisit or rebuild native list handles after the
            // initial style pass. Reassert owner drawing on every pass; only the
            // event subscriptions themselves need to be one-time.
            listView.OwnerDraw = true;
            listView.FullRowSelect = true;
            if (!themedListViews.TryGetValue(listView, out _))
            {
                themedListViews.Add(listView, new object());
                listView.HandleCreated += (_, _) => ApplyNativeListViewColors(listView);
                listView.BackColorChanged += (_, _) => ApplyNativeListViewColors(listView);
                listView.DrawColumnHeader += DrawListViewColumnHeader;
                listView.DrawItem += DrawListViewItem;
                listView.DrawSubItem += DrawListViewSubItem;
            }
            ApplyNativeListViewColors(listView);
        }
        else if (control is SplitContainer split)
        {
            split.BackColor = Border;
            split.SplitterWidth = Dips(split, 6);
        }
        else if (control is V3Slider slider)
        {
            slider.BackColor = control.Parent?.BackColor ?? Panel;
            slider.ForeColor = Accent;
        }
        else if (control is ProgressBar progressBar)
        {
            progressBar.BackColor = Raised;
            progressBar.ForeColor = Accent;
        }
        else if (control is LinkLabel linkLabel)
        {
            // LinkLabel inherits Label, but its three state colors are separate
            // WinForms properties and otherwise keep the stock blue theme.
            linkLabel.LinkColor = Accent;
            linkLabel.ActiveLinkColor = Text;
            linkLabel.VisitedLinkColor = Accent;
            linkLabel.DisabledLinkColor = Muted;
            linkLabel.LinkBehavior = LinkBehavior.HoverUnderline;
            linkLabel.Font = CreateFont(linkLabel.Font.Size, linkLabel.Font.Style);
        }
        else if (control is Label label)
        {
            label.UseCompatibleTextRendering = true;
            label.Font = CreateFont(label.Font.Size, label.Font.Style);
        }

        ApplyNativeScrollbarTheme(control);

        if (!themedContainers.TryGetValue(control, out _))
        {
            themedContainers.Add(control, new object());
            control.ControlAdded += (_, e) =>
            {
                if (e.Control is { } added) ApplyPage(added);
            };
        }
    }

    static void ApplyRoundedActionButton(Button button)
    {
        void Shape()
        {
            if (button.IsDisposed || button.Width <= 0 || button.Height <= 0) return;
            float scale = button.DeviceDpi / 96f;
            // The prototype uses a compact 5px corner, not the pill-like radius
            // that the earlier shared WinForms pass applied to every action.
            float diameter = Math.Max(4f, 5f * scale);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddArc(0, 0, diameter, diameter, 180, 90);
            path.AddArc(button.Width - diameter - 1, 0, diameter, diameter, 270, 90);
            path.AddArc(button.Width - diameter - 1, button.Height - diameter - 1, diameter, diameter, 0, 90);
            path.AddArc(0, button.Height - diameter - 1, diameter, diameter, 90, 90);
            path.CloseFigure();
            var region = new Region(path);
            Region? previous = button.Region;
            button.Region = region;
            previous?.Dispose();
            // WinForms themed borders can fake a raised edge. Keep action buttons
            // flat and let the fill/focus state carry their visual feedback.
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.MouseOverBackColor = Hover;
            button.FlatAppearance.MouseDownBackColor = Accent;
        }
        if (!roundedActionButtons.TryGetValue(button, out _))
        {
            roundedActionButtons.Add(button, new object());
            button.SizeChanged += (_, _) => Shape();
        }
        Shape();
    }

    static void ApplyNativeListViewColors(ListView listView)
    {
        if (!listView.IsHandleCreated) return;
        Color color = listView.BackColor;
        int colorRef = color.R | (color.G << 8) | (color.B << 16);
        SendNativeMessage(listView.Handle, LvmSetBkColor, colorRef);
        SendNativeMessage(listView.Handle, LvmSetTextBkColor, colorRef);
    }

    static bool HasNativeScrollbars(Control control) => control switch
    {
        ScrollableControl scrollable => scrollable.AutoScroll,
        TextBox text => text.ScrollBars != ScrollBars.None,
        RichTextBox text => text.ScrollBars != RichTextBoxScrollBars.None,
        ListBox or ListView or TreeView or DataGridView => true,
        _ => false
    };

    static void ApplyNativeScrollbarTheme(Control control)
    {
        if (!HasNativeScrollbars(control) || themedNativeScrollbars.TryGetValue(control, out _)) return;
        themedNativeScrollbars.Add(control, new object());

        void ApplyToHandle()
        {
            if (!control.IsHandleCreated) return;
            try
            {
                _ = SetWindowTheme(control.Handle, DarkScrollbarTheme, null);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        control.HandleCreated += (_, _) => ApplyToHandle();
        ApplyToHandle();
    }

    static void DrawComboItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox combo) return;
        Rectangle bounds = e.Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        bool closedField = (e.State & DrawItemState.ComboBoxEdit) != 0;
        Color background = selected && !closedField ? Hover : Input;
        Color foreground = !combo.Enabled ? Muted : selected && !closedField ? Accent : Text;
        using (var fill = new SolidBrush(background)) e.Graphics.FillRectangle(fill, bounds);

        string? value = e.Index >= 0 && e.Index < combo.Items.Count
            ? combo.GetItemText(combo.Items[e.Index])
            : combo.Text;
        Rectangle textBounds = Rectangle.Inflate(bounds, -Dips(combo, 9), 0);
        V3UiTheme.DrawText(e.Graphics, value ?? string.Empty, combo.Font, textBounds, foreground,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix |
            (combo.RightToLeft == RightToLeft.Yes ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left));
        if (selected && (e.State & DrawItemState.Focus) != 0)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(bounds, -2, -2), foreground, background);
    }

    static void DrawListBoxItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ListBox listBox || e.Index < 0 || e.Index >= listBox.Items.Count) return;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        Color background = selected ? Hover : listBox.BackColor;
        using (var fill = new SolidBrush(background))
            e.Graphics.FillRectangle(fill, new Rectangle(0, e.Bounds.Top, listBox.ClientSize.Width, e.Bounds.Height));
        string text = listBox.GetItemText(listBox.Items[e.Index]) ?? string.Empty;
        Color foreground = listBox.Enabled ? Text : Muted;
        var textBounds = new Rectangle(e.Bounds.Left + Dips(listBox, 6), e.Bounds.Top,
            Math.Max(0, listBox.ClientSize.Width - e.Bounds.Left - Dips(listBox, 12)), e.Bounds.Height);
        V3UiTheme.DrawText(e.Graphics, text, listBox.Font, textBounds,
            foreground, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if ((e.State & DrawItemState.Focus) != 0)
            ControlPaint.DrawFocusRectangle(e.Graphics,
                Rectangle.Inflate(new Rectangle(1, e.Bounds.Top + 1, Math.Max(0, listBox.ClientSize.Width - 3), Math.Max(0, e.Bounds.Height - 2)), -1, -1),
                foreground, background);
    }

    static void DrawListViewColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
    {
        if (sender is not ListView listView || e.ColumnIndex < 0 || e.ColumnIndex >= listView.Columns.Count) return;
        ColumnHeader header = listView.Columns[e.ColumnIndex];
        using (var fill = new SolidBrush(Raised)) e.Graphics.FillRectangle(fill, e.Bounds);
        using (var rule = new Pen(Border))
            e.Graphics.DrawLine(rule, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        TextFormatFlags alignment = header.TextAlign switch
        {
            HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
            HorizontalAlignment.Right => TextFormatFlags.Right,
            _ => TextFormatFlags.Left
        };
        V3UiTheme.DrawText(e.Graphics, header.Text, listView.Font,
            Rectangle.Inflate(e.Bounds, -Dips(listView, 8), 0), Muted,
            alignment | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    static void DrawListViewItem(object? sender, DrawListViewItemEventArgs e)
    {
        if (sender is not ListView listView || listView.View == View.Details) return;
        e.DrawDefault = true;
    }

    static void DrawListViewSubItem(object? sender, DrawListViewSubItemEventArgs e)
    {
        if (sender is not ListView listView || listView.View != View.Details ||
            e.Item is not { } item || e.SubItem is not { } subItem ||
            e.ColumnIndex < 0 || e.ColumnIndex >= listView.Columns.Count) return;
        ColumnHeader header = listView.Columns[e.ColumnIndex];
        bool selected = item.Selected;
        Color background = selected ? Accent : listView.BackColor;
        Color foreground = selected ? AccentText : subItem.ForeColor != Color.Empty
            ? subItem.ForeColor
            : item.ForeColor != Color.Empty ? item.ForeColor : listView.Enabled ? Text : Muted;
        using (var fill = new SolidBrush(background)) e.Graphics.FillRectangle(fill, e.Bounds);
        Rectangle textBounds = Rectangle.Inflate(e.Bounds, -Dips(listView, 8), 0);
        if (listView.CheckBoxes && e.ColumnIndex == 0)
        {
            // Native state-image clicks and keyboard Space still belong to the
            // ListView. Owner drawing must include the missing state image.
            int diameter = Math.Min(Dips(listView, 14), Math.Max(0, e.Bounds.Height - 4));
            if (diameter > 0)
            {
                var mark = new Rectangle(e.Bounds.Left + Dips(listView, 3),
                    e.Bounds.Top + (e.Bounds.Height - diameter) / 2, diameter, diameter);
                using var outline = new Pen(selected ? AccentText : Muted, Math.Max(1, Dips(listView, 1)));
                e.Graphics.DrawEllipse(outline, mark);
                if (item.Checked)
                {
                    using var fill = new SolidBrush(selected ? AccentText : Accent);
                    e.Graphics.FillEllipse(fill, Rectangle.Inflate(mark, -Dips(listView, 3), -Dips(listView, 3)));
                }
                int left = mark.Right + Dips(listView, 8);
                textBounds = Rectangle.FromLTRB(left, textBounds.Top,
                    Math.Max(left, textBounds.Right), textBounds.Bottom);
            }
        }
        TextFormatFlags alignment = header.TextAlign switch
        {
            HorizontalAlignment.Center => TextFormatFlags.HorizontalCenter,
            HorizontalAlignment.Right => TextFormatFlags.Right,
            _ => TextFormatFlags.Left
        };
        V3UiTheme.DrawText(e.Graphics, subItem.Text, listView.Font, textBounds, foreground,
            alignment | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (item.Focused && selected && listView.Focused && e.ColumnIndex == listView.Columns.Count - 1)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(item.Bounds, -2, -2), AccentText, background);
    }

    static void DrawTreeNode(object? sender, DrawTreeNodeEventArgs e)
    {
        if (sender is not TreeView tree || e.Node is not { } node) return;
        Rectangle textBounds = e.Bounds;
        bool selected = node.IsSelected;
        Color background = selected ? (tree.Focused ? Accent : Hover) : tree.BackColor;
        Color foreground = selected && tree.Focused ? AccentText
            : node.ForeColor != Color.Empty ? node.ForeColor : tree.Enabled ? Text : Muted;
        textBounds.Inflate(Dips(tree, 3), 0);
        textBounds.Width = Math.Max(0, tree.ClientSize.Width - textBounds.Left);
        using (var fill = new SolidBrush(background)) e.Graphics.FillRectangle(fill, textBounds);
        V3UiTheme.DrawText(e.Graphics, node.Text, tree.Font, e.Bounds, foreground,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (selected && tree.Focused)
            ControlPaint.DrawFocusRectangle(e.Graphics, textBounds, foreground, background);
    }

    internal static void DrawMapDots(Control control, PaintEventArgs e)
    {
        int step = Dips(control, 22);
        using var dot = new SolidBrush(Color.FromArgb(28, White));
        var clip = e.ClipRectangle;
        for (int y = clip.Top / step * step + step / 2; y < clip.Bottom; y += step)
            for (int x = clip.Left / step * step + step / 2; x < clip.Right; x += step)
                e.Graphics.FillEllipse(dot, x, y, Dips(control, 2), Dips(control, 2));
    }

    static bool IsSymbolFont(Font font) =>
        font.FontFamily.Name.Contains("Symbol", StringComparison.OrdinalIgnoreCase) ||
        font.FontFamily.Name.Contains("Emoji", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Borderless navigation button with the shared warm gradient and full-width active mark.</summary>
sealed class V3NavigationButton : Button
{
    System.IO.Stream? hoverAnimationStream;
    Image? hoverAnimationImage;
    EventHandler? hoverFrameChanged;
    bool hoverAnimationRunning;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool IsSelected { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool IsTopTab { get; set; }

    public V3NavigationButton()
    {
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatAppearance.BorderSize = 0;
        Padding = new Padding(8, 0, 8, 0);
        TabStop = true;
    }

    internal void EnableHoverAnimation(string resourceName)
    {
        if (hoverAnimationImage is not null) return;
        System.IO.Stream? stream = GetType().Assembly.GetManifestResourceStream(resourceName);
        if (stream is null) return;
        try
        {
            hoverAnimationImage = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
            hoverAnimationStream = stream;
            hoverFrameChanged = (_, _) =>
            {
                if (IsDisposed || !IsHandleCreated) return;
                try { BeginInvoke((MethodInvoker)Invalidate); }
                catch (InvalidOperationException) { }
            };
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (hoverAnimationImage is not null && Enabled && !hoverAnimationRunning)
        {
            hoverAnimationRunning = true;
            ImageAnimator.Animate(hoverAnimationImage, hoverFrameChanged!);
        }
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        StopHoverAnimation(resetToFirstFrame: true);
        base.OnMouseLeave(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled) StopHoverAnimation(resetToFirstFrame: true);
        Invalidate();
    }

    void StopHoverAnimation(bool resetToFirstFrame)
    {
        if (!hoverAnimationRunning || hoverAnimationImage is null) return;
        ImageAnimator.StopAnimate(hoverAnimationImage, hoverFrameChanged!);
        hoverAnimationRunning = false;
        if (resetToFirstFrame && hoverAnimationImage.FrameDimensionsList.Length > 0)
        {
            try
            {
                var dimension = new System.Drawing.Imaging.FrameDimension(hoverAnimationImage.FrameDimensionsList[0]);
                hoverAnimationImage.SelectActiveFrame(dimension, 0);
            }
            catch (ArgumentException) { }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        Rectangle bounds = ClientRectangle;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        g.Clear(Parent?.BackColor ?? V3UiTheme.Panel);
        bool hot = ClientRectangle.Contains(PointToClient(Cursor.Position)) && Enabled;
        if (IsTopTab)
        {
            if (IsSelected || hot)
            {
                Color start = Color.FromArgb(0, V3UiTheme.Accent);
                Color end = Color.FromArgb(72, V3UiTheme.Accent);
                using var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(bounds, start, end,
                    System.Drawing.Drawing2D.LinearGradientMode.Vertical);
                g.FillRectangle(gradient, bounds);
            }
            if (IsSelected)
            {
                using var underline = new SolidBrush(V3UiTheme.Accent);
                g.FillRectangle(underline, 0, Math.Max(0, bounds.Height - V3UiTheme.Dips(this, 3)),
                    bounds.Width, Math.Min(bounds.Height, V3UiTheme.Dips(this, 3)));
            }

        }
        else if (IsSelected || hot)
        {
            Color start = Color.FromArgb(72, V3UiTheme.Accent);
            Color end = Color.FromArgb(0, V3UiTheme.Accent);
            using var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(bounds, start, end,
                System.Drawing.Drawing2D.LinearGradientMode.Horizontal);
            g.FillRectangle(gradient, bounds);
        }

        Color foreground = !Enabled ? V3UiTheme.Muted
            : IsSelected || hot || AccessibleRole == AccessibleRole.PushButton ? V3UiTheme.Accent : V3UiTheme.Muted;
        Rectangle? animationBounds = null;
        if (hoverAnimationImage is { Width: > 0, Height: > 0 } animation)
        {
            if (hot && hoverAnimationRunning) ImageAnimator.UpdateFrames(animation);
            int side = Math.Min(V3UiTheme.Dips(this, 30), Math.Max(1, bounds.Height - V3UiTheme.Dips(this, 8)));
            int captionWidth = TextRenderer.MeasureText(g, Text, Font, Size.Empty,
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            int gap = V3UiTheme.Dips(this, 8);
            int contentLeft = Math.Max(0, (bounds.Width - captionWidth - gap - side) / 2);
            animationBounds = new Rectangle(contentLeft + captionWidth + gap,
                (bounds.Height - side) / 2, side, side);
            g.DrawImage(animation, animationBounds.Value);
        }
        TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis |
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
        flags |= IsTopTab ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left;
        Rectangle text = Rectangle.Inflate(bounds, -Padding.Horizontal / 2, 0);
        if (!IsTopTab) { int inset = V3UiTheme.Dips(this, 8); text.X += inset; text.Width = Math.Max(0, text.Width - inset); }
        else if (animationBounds is { } harryIcon)
        {
            int gap = V3UiTheme.Dips(this, 8);
            int start = Math.Max(0, bounds.Width - harryIcon.Right);
            text = new Rectangle(start, 0, Math.Max(0, harryIcon.Left - gap - start), bounds.Height);
        }
        V3UiTheme.DrawText(g, Text, Font, text, foreground, flags);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(text, -2, -3), foreground, Parent?.BackColor ?? V3UiTheme.Panel);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopHoverAnimation(resetToFirstFrame: false);
            hoverAnimationImage?.Dispose();
            hoverAnimationImage = null;
            hoverAnimationStream?.Dispose();
            hoverAnimationStream = null;
        }
        base.Dispose(disposing);
    }
}

/// <summary>A standard WinForms check box with the flat circular v3 mark.</summary>
sealed class V3CheckBox : CheckBox
{
    [System.ComponentModel.Browsable(false)]
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool TickOnly { get; set; }

    public V3CheckBox()
    {
        FlatStyle = FlatStyle.Flat;
        Appearance = Appearance.Normal;
        UseVisualStyleBackColor = false;
        ForeColor = V3UiTheme.Text;
        Font = V3UiTheme.CreateFont(10, clean: true);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.Clear(Parent?.BackColor ?? BackColor);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        float scale = DeviceDpi / 96f;
        int diameter = Math.Max(0, Math.Min(ClientSize.Height - Padding.Vertical - 4, (int)Math.Round(16 * scale)));
        int left = RightToLeft == RightToLeft.Yes
            ? Math.Max(Padding.Left, ClientSize.Width - Padding.Right - diameter)
            : Padding.Left;
        int top = Padding.Top + Math.Max(0, (ClientSize.Height - Padding.Vertical - diameter) / 2);
        var mark = new Rectangle(left, top, diameter, diameter);

        if (TickOnly)
        {
            // Keep unchecked inventory/ability controls visible on the dark surface.
            if (CheckState == CheckState.Unchecked)
            {
                using var outline = new Pen(Enabled ? V3UiTheme.BorderStrong : V3UiTheme.Border, Math.Max(1f, scale));
                graphics.DrawEllipse(outline, mark);
            }
            if (CheckState == CheckState.Checked)
            {
                using var tick = new Pen(Enabled ? V3UiTheme.Accent : V3UiTheme.Muted,
                    Math.Max(2f, scale * 2.4f))
                { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
                graphics.DrawLine(tick, mark.Left + diameter * .14f, mark.Top + diameter * .53f,
                    mark.Left + diameter * .40f, mark.Top + diameter * .80f);
                graphics.DrawLine(tick, mark.Left + diameter * .40f, mark.Top + diameter * .80f,
                    mark.Left + diameter * .91f, mark.Top + diameter * .18f);
            }
            else if (CheckState == CheckState.Indeterminate)
            {
                using var dash = new Pen(Enabled ? V3UiTheme.Accent : V3UiTheme.Muted,
                    Math.Max(1.5f, scale * 2));
                graphics.DrawLine(dash, mark.Left + diameter * .18f, mark.Top + diameter * .5f,
                    mark.Left + diameter * .82f, mark.Top + diameter * .5f);
            }

            Rectangle tickTextBounds = RightToLeft == RightToLeft.Yes
                ? Rectangle.FromLTRB(Padding.Left, 0, Math.Max(Padding.Left, left - 6), ClientSize.Height)
                : Rectangle.FromLTRB(Math.Min(ClientSize.Width, left + diameter + 6), 0,
                    Math.Max(Math.Min(ClientSize.Width, left + diameter + 6), ClientSize.Width - Padding.Right), ClientSize.Height);
            if (!string.IsNullOrEmpty(Text))
            {
                TextFormatFlags tickFlags = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
                tickFlags |= RightToLeft == RightToLeft.Yes ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left;
                V3UiTheme.DrawText(graphics, Text, Font, tickTextBounds,
                    Enabled ? ForeColor : V3UiTheme.Muted, tickFlags);
            }
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(mark, 4, 3), ForeColor, Parent?.BackColor ?? BackColor);
            return;
        }

        using (var outline = new Pen(Enabled ? V3UiTheme.BorderStrong : V3UiTheme.Border, Math.Max(1f, scale)))
            graphics.DrawEllipse(outline, mark);

        if (CheckState == CheckState.Checked)
        {
            using var fill = new SolidBrush(Enabled ? V3UiTheme.Accent : V3UiTheme.Muted);
            graphics.FillEllipse(fill, mark);
        }
        else if (CheckState == CheckState.Indeterminate)
        {
            using var dash = new Pen(Enabled ? V3UiTheme.Accent : V3UiTheme.Muted, Math.Max(1.5f, scale * 2));
            float inset = diameter * .31f;
            graphics.DrawLine(dash, mark.Left + inset, mark.Top + diameter / 2f,
                mark.Right - inset, mark.Top + diameter / 2f);
        }

        int gap = Math.Max(6, (int)Math.Round(8 * scale));
        Rectangle textBounds = RightToLeft == RightToLeft.Yes
            ? Rectangle.FromLTRB(Padding.Left, 0, Math.Max(Padding.Left, left - gap), ClientSize.Height)
            : Rectangle.FromLTRB(Math.Min(ClientSize.Width, left + diameter + gap), 0,
                Math.Max(Math.Min(ClientSize.Width, left + diameter + gap), ClientSize.Width - Padding.Right), ClientSize.Height);
        TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        flags |= RightToLeft == RightToLeft.Yes ? TextFormatFlags.Right | TextFormatFlags.RightToLeft : TextFormatFlags.Left;
        V3UiTheme.DrawText(graphics, Text, Font, textBounds, Enabled ? ForeColor : V3UiTheme.Muted, flags);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(textBounds, -2, -3), ForeColor, Parent?.BackColor ?? BackColor);
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        if (!AutoSize) return base.GetPreferredSize(proposedSize);
        float scale = DeviceDpi / 96f;
        Size measureBounds = proposedSize.Width > 0 && proposedSize.Height > 0
            ? proposedSize : new Size(int.MaxValue, int.MaxValue);
        Size label = TextRenderer.MeasureText(Text, Font, measureBounds, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        int mark = Math.Max(13, (int)Math.Round(16 * scale));
        int gap = Math.Max(6, (int)Math.Round(8 * scale));
        return new Size(Padding.Horizontal + mark + gap + label.Width,
            Padding.Vertical + Math.Max(mark + V3UiTheme.Dips(this, 4), label.Height));
    }
}

/// <summary>Owner-drawn tab strip using the same flat surfaces and contrast as other v3 controls.</summary>
sealed class V3TabControl : TabControl
{
    public V3TabControl()
    {
        DrawMode = TabDrawMode.OwnerDrawFixed;
        SizeMode = TabSizeMode.Fixed;
        BackColor = V3UiTheme.Panel;
        ForeColor = V3UiTheme.Text;
        Font = V3UiTheme.CreateFont(10, clean: true);
        Padding = new Point(12, 4);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        ApplyTabSize();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        ApplyTabSize();
    }

    void ApplyTabSize() => ItemSize = new Size(V3UiTheme.Dips(this, 112), V3UiTheme.Dips(this, 34));

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= TabPages.Count) return;
        bool selected = e.Index == SelectedIndex;
        Rectangle bounds = e.Bounds;
        bounds.Inflate(-1, -1);
        Color fill = selected ? V3UiTheme.Panel : V3UiTheme.Panel;
        Color text = selected ? V3UiTheme.Accent : V3UiTheme.Text;
        using (var brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush, bounds);
        if (selected)
        {
            using var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(bounds,
                Color.FromArgb(0, V3UiTheme.Accent), Color.FromArgb(28, V3UiTheme.Accent),
                System.Drawing.Drawing2D.LinearGradientMode.Vertical);
            e.Graphics.FillRectangle(gradient, bounds);
            using var underline = new SolidBrush(V3UiTheme.Accent);
            e.Graphics.FillRectangle(underline, bounds.Left, bounds.Bottom - V3UiTheme.Dips(this, 2),
                bounds.Width, V3UiTheme.Dips(this, 2));
        }
        V3UiTheme.DrawText(e.Graphics, TabPages[e.Index].Text, Font,
            Rectangle.Inflate(bounds, -V3UiTheme.Dips(this, 7), 0), text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (Focused && (e.State & DrawItemState.Focus) != 0)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(bounds, -3, -3), text, fill);
    }
}

/// <summary>Combo box with a larger, deliberate filled-triangle indicator.</summary>
sealed class V3ComboBox : ComboBox
{
    const int WmPaint = 0x000F;
    const int WmEraseBackground = 0x0014;
    static int openPopupCount;
    bool popupOpen;

    public static bool IsAnyDropDownOpen => Volatile.Read(ref openPopupCount) > 0;

    public V3ComboBox()
    {
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        UpdateItemHeight();
        BackColor = V3UiTheme.Input;
        ForeColor = V3UiTheme.Text;
        Font = V3UiTheme.CreateFont(10, clean: true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        V3UiTheme.ApplyDefaultComboTheme(this);
        V3UiTheme.ApplyComboDropDownTheme(this);
        Invalidate();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        UpdateItemHeight();
    }

    protected override void OnDropDown(EventArgs e)
    {
        // The popup is a separate native window from the combo itself. Give it
        // the same unthemed surface before its owner-drawn rows are displayed;
        // otherwise Windows can flash the system white list background on open.
        V3UiTheme.ApplyComboDropDownTheme(this);
        base.OnDropDown(e);
        SetPopupOpen(true);
        Invalidate();
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void OnDropDownClosed(EventArgs e)
    {
        SetPopupOpen(false);
        base.OnDropDownClosed(e);
        Invalidate();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        SetPopupOpen(false);
        base.OnHandleDestroyed(e);
    }

    void SetPopupOpen(bool open)
    {
        if (popupOpen == open) return;
        popupOpen = open;
        if (open) Interlocked.Increment(ref openPopupCount);
        else Interlocked.Decrement(ref openPopupCount);
    }

    void UpdateItemHeight()
    {
        ItemHeight = V3UiTheme.Dips(this, 30);
        Height = V3UiTheme.Dips(this, V3UiTheme.FieldHeight);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == WmEraseBackground && message.WParam != IntPtr.Zero)
        {
            using Graphics graphics = Graphics.FromHdc(message.WParam);
            using var fill = new SolidBrush(V3UiTheme.Input);
            graphics.FillRectangle(fill, ClientRectangle);
            message.Result = new IntPtr(1);
            return;
        }
        if (message.Msg == WmPaint && IsHandleCreated && DropDownStyle == ComboBoxStyle.DropDownList &&
            ClientSize.Width > 1 && ClientSize.Height > 1)
        {
            // Paint the native combo's closed field as one image. Painting the
            // arrow after the OS draws it exposes a white frame during navigation.
            using var target = Graphics.FromHwnd(Handle);
            using var buffer = BufferedGraphicsManager.Current.Allocate(target, ClientRectangle);
            buffer.Graphics.Clear(V3UiTheme.Input);
            int left = V3UiTheme.Dips(this, 8);
            int right = V3UiTheme.Dips(this, 31);
            var text = new Rectangle(left, 0, Math.Max(0, Width - left - right), Height);
            V3UiTheme.DrawText(buffer.Graphics, Text, Font, text, Enabled ? ForeColor : V3UiTheme.Muted,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            DrawArrow(buffer.Graphics);
            buffer.Render(target);
            ValidateRect(Handle, IntPtr.Zero);
            message.Result = IntPtr.Zero;
            return;
        }

        base.WndProc(ref message);
        if (!IsHandleCreated || DropDownStyle == ComboBoxStyle.Simple) return;
        if (message.Msg == WmPaint) PaintArrow();
        else if ((message.Msg == 0x0317 || message.Msg == 0x0318) && message.WParam != IntPtr.Zero) // WM_PRINT / WM_PRINTCLIENT
            PaintArrow(message.WParam);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool ValidateRect(IntPtr window, IntPtr rectangle);

    void PaintArrow(IntPtr target = default)
    {
        using var graphics = target == IntPtr.Zero ? Graphics.FromHwnd(Handle) : Graphics.FromHdc(target);
        DrawArrow(graphics);
    }

    void DrawArrow(Graphics graphics)
    {
        float scale = DeviceDpi / 96f;
        int buttonWidth = Math.Max(25, (int)Math.Ceiling(28 * scale));
        Rectangle area = new(ClientSize.Width - buttonWidth - 1, 1, buttonWidth, Math.Max(0, ClientSize.Height - 2));
        if (area.Width <= 0 || area.Height <= 0) return;
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var fill = new SolidBrush(V3UiTheme.Input)) graphics.FillRectangle(fill, area);
        using (var separator = new Pen(V3UiTheme.Border, Math.Max(1f, scale)))
            graphics.DrawLine(separator, area.Left, area.Top + 2, area.Left, area.Bottom - 2);

        float centerX = area.Left + area.Width / 2f;
        float centerY = area.Top + area.Height / 2f;
        float half = Math.Max(5.5f, 6.25f * scale);
        float triangleHeight = half * MathF.Sqrt(3f);
        PointF[] triangle =
        [new(centerX - half, centerY - triangleHeight / 3f),
         new(centerX + half, centerY - triangleHeight / 3f),
         new(centerX, centerY + triangleHeight * 2f / 3f)];
        using var arrow = new SolidBrush(Enabled ? V3UiTheme.Muted : V3UiTheme.BorderStrong);
        graphics.FillPolygon(arrow, triangle);

        using var outline = new Pen(!Enabled ? V3UiTheme.Border : Focused ? V3UiTheme.Accent : V3UiTheme.BorderStrong,
            Math.Max(1f, scale));
        graphics.DrawRectangle(outline, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }
}

/// <summary>Single-line and multiline text input with the shared v3 focus outline.</summary>
sealed class V3TextBox : TextBox
{
    const int WmPaint = 0x000F;

    public V3TextBox()
    {
        BorderStyle = BorderStyle.None;
        BackColor = V3UiTheme.Input;
        ForeColor = V3UiTheme.Text;
        Font = V3UiTheme.CreateFont(10, clean: true);
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        V3UiTheme.ApplyTextInputMargins(this);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        V3UiTheme.ApplyTextInputMargins(this);
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (IsHandleCreated) V3UiTheme.ApplyTextInputMargins(this);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        if (message.Msg == WmPaint && IsHandleCreated && ClientSize.Width > 1 && ClientSize.Height > 1)
        {
            using Graphics graphics = Graphics.FromHwnd(Handle);
            V3UiTheme.DrawInputOutline(this, graphics);
        }
    }
}

/// <summary>Read-only and multiline text surface using the same outline as editable fields.</summary>
sealed class V3RichTextBox : RichTextBox
{
    const int WmPaint = 0x000F;

    public V3RichTextBox()
    {
        BorderStyle = BorderStyle.None;
        BackColor = V3UiTheme.Input;
        ForeColor = V3UiTheme.Text;
        Font = V3UiTheme.CreateFont(10, clean: true);
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        if (message.Msg == WmPaint && IsHandleCreated)
        {
            using Graphics graphics = Graphics.FromHwnd(Handle);
            V3UiTheme.DrawInputOutline(this, graphics);
        }
    }
}

sealed class V3ToolStripColorTable : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => V3UiTheme.Panel;
    public override Color MenuBorder => V3UiTheme.Border;
    public override Color ImageMarginGradientBegin => V3UiTheme.Panel;
    public override Color ImageMarginGradientMiddle => V3UiTheme.Panel;
    public override Color ImageMarginGradientEnd => V3UiTheme.Panel;
    public override Color MenuItemSelected => V3UiTheme.Hover;
    public override Color MenuItemBorder => V3UiTheme.BorderStrong;
    public override Color MenuItemSelectedGradientBegin => V3UiTheme.Hover;
    public override Color MenuItemSelectedGradientEnd => V3UiTheme.Hover;
    public override Color MenuItemPressedGradientBegin => V3UiTheme.Raised;
    public override Color MenuItemPressedGradientEnd => V3UiTheme.Raised;
}

/// <summary>Flat neutral progress indicator used for long asset operations.</summary>
sealed class V3ProgressBar : ProgressBar
{
    public V3ProgressBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = V3UiTheme.Raised;
        ForeColor = V3UiTheme.Accent;
        AccessibleRole = AccessibleRole.ProgressBar;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public new int Value
    {
        get => base.Value;
        set { base.Value = value; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Rectangle bounds = ClientRectangle;
        if (bounds.Width <= 1 || bounds.Height <= 1) return;
        e.Graphics.Clear(BackColor);
        double range = Math.Max(1d, Maximum - Minimum);
        double fraction = Math.Clamp((Value - Minimum) / range, 0d, 1d);
        int fillWidth = (int)Math.Round((bounds.Width - 2) * fraction);
        if (fillWidth > 0)
        {
            using var fill = new SolidBrush(ForeColor);
            e.Graphics.FillRectangle(fill, 1, 1, fillWidth, bounds.Height - 2);
        }
        using var border = new Pen(V3UiTheme.Border, Math.Max(1f, DeviceDpi / 96f));
        e.Graphics.DrawRectangle(border, 0, 0, bounds.Width - 1, bounds.Height - 1);
    }
}
