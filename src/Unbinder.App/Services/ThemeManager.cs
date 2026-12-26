using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace Unbinder.Services;

public sealed record ThemeSettings(string Background, string Panel, string Text, string MutedText, string Accent, string Control, string Border, bool AutoContrast = true)
{
    public static ThemeSettings Default => new("#10131A", "#191E29", "#F2F4F8", "#9AA4B5", "#8B7CFF", "#111722", "#3A4354");
    public static ThemeSettings Light => new("#F4F6FA", "#FFFFFF", "#171B24", "#5B6472", "#5D4AE8", "#E9EDF4", "#C7CFDA");
    public static ThemeSettings Midnight => new("#080B12", "#101827", "#EAF0FF", "#8D9AB3", "#42C7B8", "#0B1220", "#25334B");
}

public static class ThemeManager
{
    private static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unbinder", "theme.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static ThemeSettings Load()
    {
        try { return File.Exists(SettingsPath) ? JsonSerializer.Deserialize<ThemeSettings>(File.ReadAllText(SettingsPath), Options) ?? ThemeSettings.Default : ThemeSettings.Default; }
        catch { return ThemeSettings.Default; }
    }

    public static bool TryApply(ThemeSettings theme, out string error)
    {
        error = string.Empty;
        try
        {
            var background = Parse(theme.Background);
            var panel = Parse(theme.Panel);
            var text = theme.AutoContrast ? ContrastText(background) : Parse(theme.Text);
            var muted = Parse(theme.MutedText);
            var accent = Parse(theme.Accent);
            var control = Parse(theme.Control);
            var border = Parse(theme.Border);
            var resources = Application.Current.Resources;
            SetBrush(resources, "WindowBackground", background);
            SetBrush(resources, "PanelBackground", panel);
            SetBrush(resources, "MainText", text);
            SetBrush(resources, "MutedText", muted);
            SetBrush(resources, "AccentBrush", accent);
            SetBrush(resources, "ControlBackground", control);
            SetBrush(resources, "BorderBrush", border);
            resources["ViewportBackgroundColor"] = control;
            var normalized = theme with { Background = Hex(background), Panel = Hex(panel), Text = Hex(text), MutedText = Hex(muted), Accent = Hex(accent), Control = Hex(control), Border = Hex(border) };
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(normalized, Options));
            error = "Theme applied and saved.";
            return true;
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return false;
        }
    }

    private static Color Parse(string value) => (Color)ColorConverter.ConvertFromString(value);
    private static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    private static void SetBrush(ResourceDictionary resources, string key, Color color)
    {
        if (resources[key] is SolidColorBrush brush) brush.Color = color;
        else resources[key] = new SolidColorBrush(color);
    }
    private static Color ContrastText(Color background)
    {
        static double Linear(byte channel) { var c = channel / 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        var luminance = 0.2126 * Linear(background.R) + 0.7152 * Linear(background.G) + 0.0722 * Linear(background.B);
        return luminance > 0.48 ? Colors.Black : Colors.White;
    }
}
