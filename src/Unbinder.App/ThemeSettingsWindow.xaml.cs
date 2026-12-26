using System.Windows;
using Microsoft.Win32;
using System.Windows.Media;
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
        BackgroundImagePath.Text = theme.BackgroundImagePath ?? string.Empty;
        ImageModeCombo.SelectedValue = theme.BackgroundImageMode ?? "Fill";
        AnimateGifCheck.IsChecked = theme.AnimateGif;
    }

    private ThemeSettings ReadSettings() => new(BackgroundColor.Text.Trim(), PanelColor.Text.Trim(), TextColor.Text.Trim(), MutedColor.Text.Trim(), AccentColor.Text.Trim(), ControlColor.Text.Trim(), BorderColor.Text.Trim(), AutoContrastCheck.IsChecked == true, BackgroundImagePath.Text.Trim(), ImageModeCombo.SelectedValue as string ?? "Fill", AnimateGifCheck.IsChecked == true);
    private void DarkPreset_Click(object sender, RoutedEventArgs e) => LoadSettings(ThemeSettings.Default);
    private void LightPreset_Click(object sender, RoutedEventArgs e) => LoadSettings(ThemeSettings.Light);
    private void MidnightPreset_Click(object sender, RoutedEventArgs e) => LoadSettings(ThemeSettings.Midnight);
    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (ThemeManager.TryApply(ReadSettings(), out var message)) StatusText.Text = message;
        else MessageBox.Show(this, $"Theme values are invalid or could not be saved. Check each color value.\n\n{message}", "Unbinder - Theme error", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
    private void ChooseImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Choose a background image", Filter = "Background images|*.png;*.jpg;*.jpeg;*.gif|PNG images|*.png|JPEG images|*.jpg;*.jpeg|GIF images|*.gif|All files|*.*", CheckFileExists = true };
        if (dialog.ShowDialog(this) == true) BackgroundImagePath.Text = dialog.FileName;
    }
    private void ClearImage_Click(object sender, RoutedEventArgs e) => BackgroundImagePath.Text = string.Empty;

    private void PickBackgroundColor_Click(object sender, RoutedEventArgs e) => PickColor(BackgroundColor);
    private void PickPanelColor_Click(object sender, RoutedEventArgs e) => PickColor(PanelColor);
    private void PickTextColor_Click(object sender, RoutedEventArgs e) => PickColor(TextColor);
    private void PickMutedColor_Click(object sender, RoutedEventArgs e) => PickColor(MutedColor);
    private void PickAccentColor_Click(object sender, RoutedEventArgs e) => PickColor(AccentColor);
    private void PickControlColor_Click(object sender, RoutedEventArgs e) => PickColor(ControlColor);
    private void PickBorderColor_Click(object sender, RoutedEventArgs e) => PickColor(BorderColor);

    private void PickColor(System.Windows.Controls.TextBox target)
    {
        var picker = new ColorWheelWindow(target.Text);
        picker.Owner = this;
        if (picker.ShowDialog() == true) target.Text = picker.SelectedHex;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
