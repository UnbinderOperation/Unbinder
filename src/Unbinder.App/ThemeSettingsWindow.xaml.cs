using System.Windows;
using Unbinder.Services;

namespace Unbinder;

public partial class ThemeSettingsWindow : Window
{
    public ThemeSettingsWindow()
    {
        InitializeComponent();
        LoadSettings(ThemeManager.Load());
    }

    private void LoadSettings(ThemeSettings theme)
    {
        BackgroundColor.Text = theme.Background;
        PanelColor.Text = theme.Panel;
        TextColor.Text = theme.Text;
        MutedColor.Text = theme.MutedText;
        AccentColor.Text = theme.Accent;
        ControlColor.Text = theme.Control;
        BorderColor.Text = theme.Border;
        AutoContrastCheck.IsChecked = theme.AutoContrast;
    }

    private ThemeSettings ReadSettings() => new(BackgroundColor.Text.Trim(), PanelColor.Text.Trim(), TextColor.Text.Trim(), MutedColor.Text.Trim(), AccentColor.Text.Trim(), ControlColor.Text.Trim(), BorderColor.Text.Trim(), AutoContrastCheck.IsChecked == true);
    private void DarkPreset_Click(object sender, RoutedEventArgs e) => LoadSettings(ThemeSettings.Default);
    private void LightPreset_Click(object sender, RoutedEventArgs e) => LoadSettings(ThemeSettings.Light);
    private void MidnightPreset_Click(object sender, RoutedEventArgs e) => LoadSettings(ThemeSettings.Midnight);
    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (ThemeManager.TryApply(ReadSettings(), out var message)) StatusText.Text = message;
        else MessageBox.Show(this, $"Theme values are invalid or could not be saved. Check each color value.\n\n{message}", "Unbinder - Theme error", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
