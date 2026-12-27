using System.Text.Json;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;

namespace Unbinder.Services;

public sealed record DesktopThemeSettings(
    string Mode = "System",
    bool LiquidGlass = false,
    string? BackgroundImagePath = null,
    string BackgroundImageMode = "Fill",
    string? FrameImagePath = null,
    double FrameOpacity = 0.94,
    double PanelOpacity = 0.96);

public static class DesktopThemeManager
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Unbinder", "desktop-theme.json");

    public static DesktopThemeSettings Current { get; private set; } = new();

    public static void LoadAndApply()
    {
        try
        {
            if (File.Exists(SettingsPath))
                Current = JsonSerializer.Deserialize<DesktopThemeSettings>(File.ReadAllText(SettingsPath)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Current = new();
        }
        Apply();
    }

    public static void SaveAndApply(DesktopThemeSettings settings)
    {
        Current = settings;
        var directory = Path.GetDirectoryName(SettingsPath)!;
        Directory.CreateDirectory(directory);
        var temporaryPath = SettingsPath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporaryPath, SettingsPath, overwrite: true);
        Apply();
    }

    public static void Apply()
    {
        var app = Application.Current;
        if (app is null) return;

        var dark = Current.Mode switch
        {
            "Light" => false,
            "Dark" => true,
            _ => app.ActualThemeVariant != ThemeVariant.Light
        };
        var glass = Current.LiquidGlass;
        var background = dark ? Color.Parse("#10141C") : Color.Parse("#F2F5F9");
        var surface = dark ? Color.Parse("#171E29") : Color.Parse("#FFFFFF");
        var raised = dark ? Color.Parse("#202A38") : Color.Parse("#E5EBF2");
        var text = dark ? Color.Parse("#F3F6FB") : Color.Parse("#17202C");
        var muted = dark ? Color.Parse("#9AA8BA") : Color.Parse("#586779");
        var panelAlpha = (byte)Math.Clamp(Current.PanelOpacity * (glass ? 0.78 : 1.0) * 255, 0, 255);
        var frameAlpha = (byte)Math.Clamp(Current.FrameOpacity * (glass ? 0.82 : 1.0) * 255, 0, 255);

        app.Resources["AppBackgroundBrush"] = LoadBackgroundBrush(Current.BackgroundImagePath, Current.BackgroundImageMode)
            ?? new SolidColorBrush(background);
        app.Resources["HeaderBrush"] = new SolidColorBrush(surface);
        app.Resources["SurfaceBrush"] = new SolidColorBrush(Color.FromArgb(panelAlpha, surface.R, surface.G, surface.B));
        app.Resources["RaisedBrush"] = LoadBackgroundBrush(Current.FrameImagePath, "Fill", Current.FrameOpacity)
            ?? new SolidColorBrush(Color.FromArgb(frameAlpha, raised.R, raised.G, raised.B));
        app.Resources["InputBrush"] = new SolidColorBrush(dark ? Color.Parse("#111720") : Color.Parse("#F7F9FC"));
        app.Resources["PrimaryTextBrush"] = new SolidColorBrush(text);
        app.Resources["SecondaryTextBrush"] = new SolidColorBrush(muted);
        app.Resources["AccentTextBrush"] = new SolidColorBrush(dark ? Color.Parse("#75B7FF") : Color.Parse("#1769AA"));
        app.Resources["GlassMode"] = glass;
        app.Resources["GlassEnabled"] = glass;
    }

    private static IBrush? LoadBackgroundBrush(string? path, string mode, double opacity = 1.0)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            using var stream = File.OpenRead(path);
            var bitmap = new Bitmap(stream);
            var stretch = mode switch
            {
                "Fit" => Stretch.Uniform,
                "Stretch" => Stretch.Fill,
                "Center" or "Tile" => Stretch.None,
                _ => Stretch.UniformToFill
            };
            return new ImageBrush
            {
                Source = bitmap,
                Stretch = stretch,
                TileMode = mode == "Tile" ? TileMode.Tile : TileMode.None,
                Opacity = Math.Clamp(opacity, 0, 1)
            };
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
