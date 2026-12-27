using System.Windows;
using Microsoft.Win32;
using System.Windows.Controls;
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
        PanelImagePath.Text = theme.PanelImagePath ?? string.Empty;
        UiOpacitySlider.Value = Math.Clamp(theme.UiOpacity, 0.35, 1.0);\n        ContainerOpacitySlider.Value = Math.Clamp(theme.ContainerOpacity, 0.0, 1.0);\n        UpdateContainerOpacityLabel();
        UpdateOpacityLabel();
        PreviewSettings();
    }

    private ThemeSettings ReadSettings() => new(BackgroundColor.Text.Trim(), PanelColor.Text.Trim(), TextColor.Text.Trim(), MutedColor.Text.Trim(), AccentColor.Text.Trim(), ControlColor.Text.Trim(), BorderColor.Text.Trim(), AutoContrastCheck.IsChecked == true, BackgroundImagePath.Text.Trim(), ImageModeCombo.SelectedValue as string ?? "Fill", AnimateGifCheck.IsChecked == true, PanelImagePath.Text.Trim(), UiOpacitySlider.Value, ContainerOpacitySlider.Value);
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
        var dialog = new OpenFileDialog { Title = "Choose background image", Filter = "Images|*.png;*.jpg;*.jpeg;*.gif|PNG|*.png|JPEG|*.jpg;*.jpeg|GIF|*.gif", CheckFileExists = true };
        if (dialog.ShowDialog(this) == true) BackgroundImagePath.Text = dialog.FileName;
    }
    private void ClearImage_Click(object sender, RoutedEventArgs e) => BackgroundImagePath.Text = string.Empty;
    private void ChoosePanelImage_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Choose panel background image", Filter = "Images|*.png;*.jpg;*.jpeg|PNG|*.png|JPEG|*.jpg;*.jpeg", CheckFileExists = true };
        if (dialog.ShowDialog(this) == true) PanelImagePath.Text = dialog.FileName;
    }
    private void ClearPanelImage_Click(object sender, RoutedEventArgs e) => PanelImagePath.Text = string.Empty;
    private void UiOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateOpacityLabel();
        if (IsInitialized) PreviewSettings();
    }

    private void ContainerOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)\n    {\n        UpdateContainerOpacityLabel();\n        if (IsInitialized) PreviewSettings();\n    }\n\n    private void UpdateContainerOpacityLabel()\n    {\n        if (ContainerOpacityLabel != null) ContainerOpacityLabel.Text = $"{ContainerOpacitySlider.Value:P0} opacity";\n    }\n\n    private void PreviewSettings()
    {
        if (ThemeManager.TryPreview(ReadSettings(), out var message))
            StatusText.Text = "Live preview — " + message;
        else
            StatusText.Text = "Preview could not be applied: " + message;
    }

    private void UpdateOpacityLabel()
    {
        if (UiOpacityLabel != null) UiOpacityLabel.Text = $"{UiOpacitySlider.Value:P0} opacity";
    }
    private void PickBackgroundColor_Click(object sender, RoutedEventArgs e) => PickColor(BackgroundColor);
    private void PickPanelColor_Click(object sender, RoutedEventArgs e) => PickColor(PanelColor);
    private void PickTextColor_Click(object sender, RoutedEventArgs e) => PickColor(TextColor);
    private void PickMutedColor_Click(object sender, RoutedEventArgs e) => PickColor(MutedColor);
    private void PickAccentColor_Click(object sender, RoutedEventArgs e) => PickColor(AccentColor);
    private void PickControlColor_Click(object sender, RoutedEventArgs e) => PickColor(ControlColor);
    private void PickBorderColor_Click(object sender, RoutedEventArgs e) => PickColor(BorderColor);
    private void PickColor(TextBox box)
    {
        var picker = new ColorWheelWindow(box.Text) { Owner = this };
        if (picker.ShowDialog() == true) box.Text = picker.SelectedHex;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        // Closing without Apply & Save restores the last saved theme.
        ThemeManager.TryPreview(ThemeManager.Load(), out _);
        Close();
    }
}
