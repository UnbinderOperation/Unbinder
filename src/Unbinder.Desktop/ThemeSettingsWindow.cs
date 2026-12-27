using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Unbinder.Services;

namespace Unbinder;

public sealed class ThemeSettingsWindow : Window
{
    private readonly ComboBox _mode = new() { MinWidth = 180 };
    private readonly CheckBox _glass = new() { Content = "Enable Liquid Glass surfaces (macOS only)" };
    private readonly TextBox _backgroundPath = new() { Watermark = "No background image selected" };
    private readonly ComboBox _imageMode = new() { MinWidth = 180 };
    private readonly TextBox _framePath = new() { Watermark = "No outer-frame image selected" };
    private readonly Slider _frameOpacity = new() { Minimum = 0.20, Maximum = 1, TickFrequency = 0.05 };
    private readonly Slider _panelOpacity = new() { Minimum = 0.20, Maximum = 1, TickFrequency = 0.05 };
    private readonly TextBlock _frameValue = new();
    private readonly TextBlock _panelValue = new();

    public ThemeSettingsWindow(Window owner)
    {
        Title = "Unbinder — Themes & UI";
        Width = 560;
        Height = 650;
        MinWidth = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#171E29"));

        _mode.ItemsSource = new[] { "System", "Light", "Dark" };
        _imageMode.ItemsSource = new[] { "Fill", "Fit", "Stretch", "Center", "Tile" };
        var settings = DesktopThemeManager.Current;
        _mode.SelectedItem = settings.Mode;
        _glass.IsChecked = settings.LiquidGlass;
        _backgroundPath.Text = settings.BackgroundImagePath ?? string.Empty;
        _imageMode.SelectedItem = settings.BackgroundImageMode;
        _framePath.Text = settings.FrameImagePath ?? string.Empty;
        _frameOpacity.Value = settings.FrameOpacity;
        _panelOpacity.Value = settings.PanelOpacity;
        UpdateOpacityLabels();
        _frameOpacity.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) UpdateOpacityLabels(); };
        _panelOpacity.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) UpdateOpacityLabels(); };

        var content = new StackPanel { Margin = new Thickness(22), Spacing = 12 };
        content.Children.Add(new TextBlock { Text = "Appearance", FontSize = 22, FontWeight = FontWeight.Bold });
        content.Children.Add(Label("Theme"));
        content.Children.Add(_mode);
        content.Children.Add(_glass);
        content.Children.Add(new TextBlock { Text = "Window background image", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 0) });
        content.Children.Add(PathPicker(_backgroundPath, "Choose image…", BrowseBackgroundAsync));
        content.Children.Add(Label("Image positioning"));
        content.Children.Add(_imageMode);
        content.Children.Add(new TextBlock { Text = "Outer-frame background image", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 10, 0, 0) });
        content.Children.Add(PathPicker(_framePath, "Choose image…", BrowseFrameAsync));
        content.Children.Add(Label("Outer-frame transparency"));
        content.Children.Add(_frameOpacity);
        content.Children.Add(_frameValue);
        content.Children.Add(Label("Panel transparency"));
        content.Children.Add(_panelOpacity);
        content.Children.Add(_panelValue);
        content.Children.Add(new TextBlock
        {
            Text = "Theme settings are saved locally and restored when Unbinder starts. If an image is moved or deleted, the app falls back to theme colours.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.Parse("#9AA8BA")),
            Margin = new Thickness(0, 8, 0, 0)
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = new Button { Content = "Cancel", MinWidth = 90 };
        cancel.Click += (_, _) => Close();
        var apply = new Button { Content = "Apply & Save", MinWidth = 110 };
        apply.Click += (_, _) => ApplySettings();
        buttons.Children.Add(cancel);
        buttons.Children.Add(apply);
        content.Children.Add(buttons);
        Content = new ScrollViewer { Content = content };
    }

    private static TextBlock Label(string value) => new() { Text = value, FontWeight = FontWeight.SemiBold };

    private static Grid PathPicker(TextBox path, string buttonText, Func<Task> browse)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        grid.Children.Add(path);
        var button = new Button { Content = buttonText };
        Grid.SetColumn(button, 1);
        button.Click += async (_, _) => await browse();
        grid.Children.Add(button);
        return grid;
    }

    private async Task BrowseBackgroundAsync() => await BrowseImageAsync(_backgroundPath);
    private async Task BrowseFrameAsync() => await BrowseImageAsync(_framePath);

    private async Task BrowseImageAsync(TextBox target)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a background image",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Images") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp" } }
            }
        });
        if (files.Count > 0) target.Text = files[0].TryGetLocalPath() ?? string.Empty;
    }

    private void UpdateOpacityLabels()
    {
        _frameValue.Text = $"{Math.Round(_frameOpacity.Value * 100)}%";
        _panelValue.Text = $"{Math.Round(_panelOpacity.Value * 100)}%";
    }

    private void ApplySettings()
    {
        var settings = new DesktopThemeSettings(
            _mode.SelectedItem?.ToString() ?? "System",
            _glass.IsChecked == true,
            string.IsNullOrWhiteSpace(_backgroundPath.Text) ? null : _backgroundPath.Text.Trim(),
            _imageMode.SelectedItem?.ToString() ?? "Fill",
            string.IsNullOrWhiteSpace(_framePath.Text) ? null : _framePath.Text.Trim(),
            _frameOpacity.Value,
            _panelOpacity.Value);
        try
        {
            DesktopThemeManager.SaveAndApply(settings);
            Close();
        }
        catch (Exception ex)
        {
            Content = new TextBlock { Text = $"Could not save theme settings: {ex.Message}", Margin = new Thickness(20), TextWrapping = TextWrapping.Wrap };
        }
    }
}
