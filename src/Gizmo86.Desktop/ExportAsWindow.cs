using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Gizmo86.Core.Export;

namespace Gizmo86.Desktop;

// The replacement for the toolbar's Include PNG / Include DDS checkboxes. The caller passes
// what it is about to export; the dialog returns the options the exporter understands.
public sealed class ExportAsWindow : Window
{
    private readonly CheckBox _original = new() { Content = "Original bytes (byte-exact copy of each payload)", IsChecked = true };
    private readonly CheckBox _png = new() { Content = "PNG decode (textures)", IsChecked = true };
    private readonly CheckBox _dds = new() { Content = "DDS (single-mip DXT1/DXT3 textures)" };
    private readonly CheckBox _jpeg = new() { Content = "JPEG (textures; alpha flattened, lossy)" };
    private readonly CheckBox _fbx = new() { Content = "FBX (models, ASCII, sidecar PNG textures)" };
    private readonly TextBlock _outputs = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly Slider _jpegQuality = new() { Minimum = 50, Maximum = 100, Value = 90, Width = 160, TickFrequency = 10 };
    private readonly CheckBox _jpegBlack = new() { Content = "Flatten onto black (otherwise white)", IsChecked = true };
    private readonly Button _export = new() { Content = "Export", IsDefault = true };

    public ExportAsWindow(string scopeLabel)
    {
        Title = "Export As"; Width = 460; Height = 280; CanResize = false;
        var layout = new StackPanel { Orientation = Orientation.Vertical, Spacing = 8, Margin = new Thickness(12) };
        layout.Children.Add(new TextBlock { Text = scopeLabel, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        layout.Children.Add(new TextBlock { Text = "Choose what is written for each payload:" });
        foreach (var box in new[] { _original, _png, _dds, _jpeg, _fbx })
        {
            box.IsCheckedChanged += (_, _) => Update();
            layout.Children.Add(box);
        }
        var jpegRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        jpegRow.Children.Add(new TextBlock { Text = "JPEG quality", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
        jpegRow.Children.Add(_jpegQuality);
        _jpegQuality.ValueChanged += (_, _) => Update();
        _jpegBlack.IsCheckedChanged += (_, _) => Update();
        jpegRow.Children.Add(new TextBlock { Text = new string(' ', 4) + $"Black or white background for transparent texels.", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Foreground = Avalonia.Media.Brushes.Gray });
        layout.Children.Add(jpegRow);
        layout.Children.Add(_jpegBlack);
        layout.Children.Add(_outputs);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 0, 0) });
        buttons.Children.Add(_export);
        layout.Children.Add(buttons);
        Content = layout;
        _export.Click += (_, _) => Close(Options);
        Update();
    }

    public ExportOptions Options => new(
        WritePng: _png.IsChecked == true,
        WriteDds: _dds.IsChecked == true,
        WriteManifest: true,
        WriteRaw: _original.IsChecked == true,
        WriteJpeg: _jpeg.IsChecked == true,
        JpegQuality: (int)_jpegQuality.Value,
        JpegFlattenOntoBlack: _jpegBlack.IsChecked == true,
        WriteFbx: _fbx.IsChecked == true);

    private void Update()
    {
        var parts = new List<string>();
        if (_original.IsChecked == true) parts.Add("original bytes");
        if (_png.IsChecked == true) parts.Add("PNG for decodable textures");
        if (_dds.IsChecked == true) parts.Add("DDS for compatible textures");
        if (_jpeg.IsChecked == true) parts.Add($"JPEG q{(int)_jpegQuality.Value} flattened onto {(_jpegBlack.IsChecked == true ? "black" : "white")}");
        if (_fbx.IsChecked == true) parts.Add("FBX (model entries only, sidecar PNG textures)");
        _outputs.Text = parts.Count == 0
            ? "Nothing selected: an export with no outputs is refused."
            : "Writes: " + string.Join(", ", parts) + ". Textures that cannot be decoded are reported, not skipped silently.";
        _export.IsEnabled = parts.Count > 0;
    }
}
