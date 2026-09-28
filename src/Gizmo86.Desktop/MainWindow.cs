using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Gizmo86.Core;
using Gizmo86.Core.Packages;

namespace Gizmo86.Desktop;

public sealed class MainWindow : Window
{
    private readonly TextBox _path = new() { PlaceholderText = "Path to the PC game folder" };
    private readonly TextBlock _status = new() { Text = "Choose a game folder to scan. No files will be changed." };
    private readonly ListBox _archives = new();

    public MainWindow()
    {
        Title = "Gizmo 86";
        Width = 900;
        Height = 650;
        MinWidth = 600;
        MinHeight = 420;

        var scan = new Button { Content = "Scan game", HorizontalAlignment = HorizontalAlignment.Left };
        scan.Click += async (_, _) => await ScanAsync(scan);

        var header = new TextBlock { Text = "Gizmo 86", FontSize = 30, FontWeight = Avalonia.Media.FontWeight.SemiBold };
        // "future" was accurate when the format was only reserved. The container, manifest,
        // deterministic build and strict validation all exist now; what does not exist is an
        // installer, so the honest claim is narrower than "mod package" and narrower than the
        // roadmap - this shell still cannot apply one.
        var subtitle = new TextBlock { Text = $"PC archive baseline  ·  mod package format: {ModPackage.Extension} (not yet installable)" };
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,*"), Margin = new Thickness(24) };
        Grid.SetRow(header, 0);
        Grid.SetRow(subtitle, 1);
        Grid.SetRow(_path, 2);
        Grid.SetRow(scan, 3);
        Grid.SetRow(_status, 4);
        Grid.SetRow(_archives, 5);
        grid.Children.Add(header);
        grid.Children.Add(subtitle);
        grid.Children.Add(_path);
        grid.Children.Add(scan);
        grid.Children.Add(_status);
        grid.Children.Add(_archives);
        Content = grid;
    }

    private async Task ScanAsync(Button scan)
    {
        scan.IsEnabled = false;
        _status.Text = "Scanning and hashing archives…";
        _archives.ItemsSource = null;
        try
        {
            var snapshot = await Task.Run(() => GameInstallScanner.Scan(_path.Text ?? string.Empty));
            _archives.ItemsSource = snapshot.Archives.Select(item => $"{item.Name}  ·  {item.Length:N0} bytes").ToArray();
            _status.Text = $"Found {snapshot.Archives.Count} archives in {snapshot.GameDirectory}. Read-only scan complete.";
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            _status.Text = error.Message;
        }
        finally
        {
            scan.IsEnabled = true;
        }
    }
}
