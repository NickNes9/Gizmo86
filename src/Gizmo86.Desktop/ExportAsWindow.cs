using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Gizmo86.Core.Export;

namespace Gizmo86.Desktop;

// The replacement for the toolbar's Include PNG / Include DDS checkboxes. The caller passes
// what it is about to export; the dialog returns the options the exporter understands.
//
// The window sizes itself to its content and keeps the button row outside the scrolling
// options area. A fixed height was what hid the Export button once the format list grew:
// the content overflowed the window and the buttons were simply off the bottom of it.
public sealed class ExportAsWindow : Window
{
    private readonly CheckBox _original = new() { Content = "Original bytes (byte-exact copy of each payload)", IsChecked = true };
    private readonly CheckBox _png = new() { Content = "PNG decode (textures)", IsChecked = true };
    private readonly CheckBox _dds = new() { Content = "DDS (single-mip DXT1/DXT3 textures)" };
    private readonly CheckBox _jpeg = new() { Content = "JPEG (textures; alpha flattened, lossy)" };
    private readonly CheckBox _fbx = new() { Content = "FBX (models, rig and weights where available, unlit source-texture PNGs)" };
    private readonly CheckBox _fbxAnimations = new() { Content = "Include matching character animations (very large files)" };
    private readonly CheckBox _fbxOrientBones = new() { Content = "Orient bones for Blender (static model; omits animation)" };
    private readonly NumericUpDown _fbxScale = new()
    {
        Minimum = 0.1M, Maximum = 1000M, Increment = 1M, Value = 10M, Width = 110, FormatString = "0.##"
    };
    private readonly CheckBox _fbxZup = new() { Content = "Blender axes (game -Y becomes +Z, game +Z becomes +Y)", IsChecked = true };
    private readonly CheckBox _fbxFlipV = new() { Content = "Flip texture V (FBX puts the texture origin at the bottom)", IsChecked = true };
    private readonly TextBlock _outputs = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _jpegQualityLabel = new() { Text = "JPEG quality", VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider _jpegQuality = new() { Minimum = 50, Maximum = 100, Value = 90, Width = 160, TickFrequency = 10 };
    private readonly CheckBox _jpegBlack = new() { Content = "Flatten transparent texels onto black (otherwise white)", IsChecked = true };
    private readonly Button _export = new() { Content = "Export", IsDefault = true, MinWidth = 90 };

    public ExportAsWindow(string scopeLabel)
    {
        Title = "Export As";
        Width = 520;
        MinWidth = 420;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 640;

        var options = new StackPanel { Orientation = Orientation.Vertical, Spacing = 6 };
        options.Children.Add(new TextBlock { Text = scopeLabel, FontSize = 15, FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        options.Children.Add(new TextBlock { Text = "Choose what is written for each payload:", Margin = new Thickness(0, 4, 0, 2) });
        foreach (CheckBox box in new[] { _original, _png, _dds, _jpeg, _fbx })
        {
            box.IsCheckedChanged += (_, _) => Update();
            options.Children.Add(box);
        }

        var jpegRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(22, 0, 0, 0) };
        jpegRow.Children.Add(_jpegQualityLabel);
        jpegRow.Children.Add(_jpegQuality);
        _jpegQuality.ValueChanged += (_, _) => Update();
        options.Children.Add(jpegRow);
        options.Children.Add(new Border { Margin = new Thickness(22, 0, 0, 0), Child = _jpegBlack });
        _jpegBlack.IsCheckedChanged += (_, _) => Update();

        var fbxRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(22, 0, 0, 0) };
        fbxRow.Children.Add(new TextBlock { Text = "FBX size", VerticalAlignment = VerticalAlignment.Center });
        fbxRow.Children.Add(_fbxScale);
        fbxRow.Children.Add(new TextBlock { Text = "times", VerticalAlignment = VerticalAlignment.Center, Foreground = Avalonia.Media.Brushes.Gray });
        _fbxScale.ValueChanged += (_, _) => Update();
        options.Children.Add(fbxRow);
        options.Children.Add(new Border { Margin = new Thickness(22, 0, 0, 0), Child = _fbxZup });
        _fbxZup.IsCheckedChanged += (_, _) => Update();
        options.Children.Add(new Border { Margin = new Thickness(22, 0, 0, 0), Child = _fbxFlipV });
        _fbxFlipV.IsCheckedChanged += (_, _) => Update();
        options.Children.Add(new Border { Margin = new Thickness(22, 0, 0, 0), Child = _fbxAnimations });
        _fbxAnimations.IsCheckedChanged += (_, _) => Update();
        options.Children.Add(new Border { Margin = new Thickness(22, 0, 0, 0), Child = _fbxOrientBones });
        _fbxOrientBones.IsCheckedChanged += (_, _) => Update();

        var notes = new StackPanel { Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        notes.Children.Add(_outputs);
        notes.Children.Add(new TextBlock
        {
            Text = "FBX includes the matching character rig and skin weights when available. Blender bone orientation is optional; it preserves joint positions and bind skinning, and exports a static model because animation curves use the original bone frames. Sidecar PNGs use the game's decoded texture pixels, without viewport lighting. FBX applies to model entries (Models, Characters, Levels).",
            Foreground = Avalonia.Media.Brushes.Gray,
            FontSize = 11,
            TextWrapping = Avalonia.Media.TextWrapping.Wrap
        });
        options.Children.Add(notes);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 90 });
        buttons.Children.Add(_export);

        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(12) };
        var scroller = new ScrollViewer
        {
            Content = options,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        Grid.SetRow(scroller, 0);
        layout.Children.Add(scroller);
        Grid.SetRow(buttons, 1);
        buttons.Margin = new Thickness(0, 10, 0, 0);
        layout.Children.Add(buttons);
        Content = layout;

        _export.Click += (_, _) => Close(Options);
        Update();
    }

    public ExportOptions Options => new(
        WritePng: _png.IsChecked == true,
        WriteDds: _dds.IsChecked == true,
        WriteManifest: false,
        WriteRaw: _original.IsChecked == true,
        WriteJpeg: _jpeg.IsChecked == true,
        JpegQuality: (int)_jpegQuality.Value,
        JpegFlattenOntoBlack: _jpegBlack.IsChecked == true,
        WriteFbx: _fbx.IsChecked == true,
        FbxScale: (double)(_fbxScale.Value ?? 10),
        FbxYupToZup: _fbxZup.IsChecked == true,
        FbxFlipTextureV: _fbxFlipV.IsChecked == true,
        FbxIncludeAnimations: _fbxAnimations.IsChecked == true && _fbxOrientBones.IsChecked != true,
        FbxOrientBonesForBlender: _fbxOrientBones.IsChecked == true);

    private void Update()
    {
        var parts = new List<string>();
        if (_original.IsChecked == true) parts.Add("original bytes");
        if (_png.IsChecked == true) parts.Add("PNG for decodable textures");
        if (_dds.IsChecked == true) parts.Add("DDS for compatible textures");
        if (_jpeg.IsChecked == true) parts.Add($"JPEG quality {_jpegQuality.Value:0} flattened onto {(_jpegBlack.IsChecked == true ? "black" : "white")}");
        if (_fbx.IsChecked == true) parts.Add($"FBX (model entries only, rig/weights where available, {(_fbxScale.Value ?? 10):0.##}x size, sidecar PNG textures{(_fbxOrientBones.IsChecked == true ? ", Blender-oriented static bones" : _fbxAnimations.IsChecked == true ? ", matching animations" : "")})");
        _outputs.Text = parts.Count == 0
            ? "Nothing selected: an export with no outputs is refused."
            : "Writes: " + string.Join(", ", parts) + ". Anything that cannot be converted is reported rather than skipped silently.";
        _export.IsEnabled = parts.Count > 0;
        // The quality slider and the background choice only mean anything with JPEG selected.
        _jpegQuality.IsEnabled = _jpeg.IsChecked == true;
        _jpegBlack.IsEnabled = _jpeg.IsChecked == true;
        _jpegQualityLabel.Foreground = _jpeg.IsChecked == true ? null : Avalonia.Media.Brushes.Gray;
        // The size and axis controls are FBX's alone.
        _fbxScale.IsEnabled = _fbx.IsChecked == true;
        _fbxZup.IsEnabled = _fbx.IsChecked == true;
        _fbxFlipV.IsEnabled = _fbx.IsChecked == true;
        _fbxOrientBones.IsEnabled = _fbx.IsChecked == true;
        _fbxAnimations.IsEnabled = _fbx.IsChecked == true && _fbxOrientBones.IsChecked != true;
    }
}
