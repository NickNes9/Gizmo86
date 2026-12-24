using System.Globalization;
using System.Numerics;

/// <summary>Inline, native-placement numerical transforms. Edits commit through the workspace history.</summary>
sealed class LevelTransformInspector : FlowLayoutPanel
{
    readonly V3ComboBox mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Transform type" };
    readonly V3TextBox[] fields = [new(),new(),new()];
    readonly Label[] axisLabels = [new(),new(),new()];
    readonly Button apply = new() { Text = "Apply", AutoSize = true };
    readonly Button reset = new() { Text = "Reset", AutoSize = true };
    readonly Label feedback = new() { AutoSize = true, ForeColor = V3UiTheme.Muted };
    LevelPlacementTransform? current, original;
    Vector3 displayed;
    bool loading;
    public event Action<LevelPlacementTransform>? TransformChanged;

    public LevelTransformInspector()
    {
        AccessibleName = "Selected object transform";
        Dock = DockStyle.Bottom;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        WrapContents = true;
        Padding = new Padding(4);
        mode.Width = V3UiTheme.Dips(this,130);
        Controls.Add(mode);
        for (int i = 0; i < fields.Length; i++)
        {
            string axis = "XYZ"[i].ToString();
            var coordinate = fields[i];
            coordinate.AccessibleName = axis;
            coordinate.Width = V3UiTheme.Dips(this,100);
            coordinate.MaxLength = 24;
            coordinate.TextAlign = HorizontalAlignment.Center;
            coordinate.KeyDown += (_,e) =>
            {
                if (e.KeyCode == Keys.Enter) { TryApply(); e.SuppressKeyPress = true; }
            };
            var label = axisLabels[i];
            label.Text = axis;
            label.AutoSize = true;
            label.Margin = new Padding(6,8,2,0);
            label.ForeColor = V3UiTheme.Muted;
            Controls.Add(label);
            Controls.Add(coordinate);
        }
        Controls.AddRange([apply,reset,feedback]);
        mode.SelectedIndexChanged += (_,_) => { if (!loading) LoadField(); };
        apply.Click += (_,_) => TryApply();
        reset.Click += (_,_) => ResetSelected();
        V3UiTheme.ApplyPage(this);
        SetSelection(null,null);
    }

    sealed record Choice(LevelTransformField Field, string Name)
    {
        public override string ToString() => Name;
    }
    LevelTransformField SelectedField => mode.SelectedItem is Choice choice ? choice.Field : LevelTransformField.Position;

    public void SetSelection(LevelPlacementTransform? value, LevelPlacementTransform? baseline)
    {
        var previous = SelectedField;
        current = value;
        original = baseline;
        loading = true;
        try
        {
            mode.Items.Clear();
            mode.Items.Add(new Choice(LevelTransformField.Position,"Position"));
            if (value?.Rotation.HasValue == true) mode.Items.Add(new Choice(LevelTransformField.Rotation,"Rotation XYZ (°)"));
            if (value?.Scale.HasValue == true) mode.Items.Add(new Choice(LevelTransformField.Scale,value.Value.UniformScaleOnly ? "Scale (uniform)" : "Scale (local)"));
            mode.SelectedIndex = 0;
            foreach (Choice choice in mode.Items)
                if (choice.Field == previous) { mode.SelectedItem=choice; break; }
        }
        finally { loading = false; }
        Enabled = value.HasValue;
        Visible = value.HasValue;
        LoadField();
    }

    public void SelectField(LevelTransformField field)
    {
        foreach (Choice choice in mode.Items)
            if (choice.Field == field) { mode.SelectedItem = choice; break; }
    }

    void LoadField()
    {
        feedback.Text = "";
        if (current is not LevelPlacementTransform value)
        {
            foreach (var field in fields) field.Text = "";
            return;
        }
        bool uniform = SelectedField == LevelTransformField.Scale && value.UniformScaleOnly;
        axisLabels[0].Text = uniform ? "Factor" : "X";
        fields[0].AccessibleName = uniform ? "Uniform scale factor" : "X";
        for (int i=1;i<fields.Length;i++) axisLabels[i].Visible=fields[i].Visible=!uniform;
        displayed = value.Value(SelectedField);
        fields[0].Text = displayed.X.ToString("G9",CultureInfo.InvariantCulture);
        fields[1].Text = displayed.Y.ToString("G9",CultureInfo.InvariantCulture);
        fields[2].Text = displayed.Z.ToString("G9",CultureInfo.InvariantCulture);
        reset.Enabled = original is LevelPlacementTransform baseline && value.ResetField(SelectedField,baseline) != value;
    }

    internal bool TryApply()
    {
        if (current is not LevelPlacementTransform value) return false;
        try
        {
            float Parse(V3TextBox box)
            {
                if (float.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out float number)
                    || float.TryParse(box.Text,NumberStyles.Float,CultureInfo.CurrentCulture,out number)) return number;
                throw new InvalidDataException("Enter three numbers.");
            }
            float first = Parse(fields[0]);
            var requested = SelectedField == LevelTransformField.Scale && value.UniformScaleOnly
                ? new Vector3(first) : new Vector3(first,Parse(fields[1]),Parse(fields[2]));
            // Applying the displayed Euler readback must leave the original quaternion byte-identical.
            var next = requested == displayed ? value : value.WithValue(SelectedField,requested);
            Commit(next);
            return true;
        }
        catch (InvalidDataException error)
        {
            feedback.Text = error.Message;
            return false;
        }
    }

    internal void ResetSelected()
    {
        if (current is LevelPlacementTransform value && original is LevelPlacementTransform baseline)
            Commit(value.ResetField(SelectedField,baseline));
    }

    void Commit(LevelPlacementTransform value)
    {
        bool changed = value != current;
        current = value;
        LoadField();
        if (changed) TransformChanged?.Invoke(value);
    }
}
