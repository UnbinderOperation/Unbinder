using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Unbinder.Services;

public sealed record ThemeSettings(string Background, string Panel, string Text, string MutedText, string Accent, string Control, string Border, bool AutoContrast = true, string? BackgroundImagePath = null, string BackgroundImageMode = "Fill", bool AnimateGif = true, string? PanelImagePath = null, double UiOpacity = 0.94, double ContainerOpacity = 1.0)
{
    public static ThemeSettings Default => new("#10131A", "#191E29", "#F2F4F8", "#9AA4B5", "#8B7CFF", "#111722", "#3A4354");
    public static ThemeSettings Light => new("#F4F6FA", "#FFFFFF", "#171B24", "#5B6472", "#5D4AE8", "#E9EDF4", "#C7CFDA");
    public static ThemeSettings Midnight => new("#080B12", "#101827", "#EAF0FF", "#8D9AB3", "#42C7B8", "#0B1220", "#25334B");
}

public static class ThemeManager
{
    private static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unbinder", "theme.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private static DispatcherTimer? _gifTimer;
    private static BitmapFrame[] _gifFrames = Array.Empty<BitmapFrame>();
    private static int _gifFrameIndex;

    public static ThemeSettings Load()
    {
        try { return File.Exists(SettingsPath) ? JsonSerializer.Deserialize<ThemeSettings>(File.ReadAllText(SettingsPath), Options) ?? ThemeSettings.Default : ThemeSettings.Default; }
        catch { return ThemeSettings.Default; }
    }

    public static bool TryApply(ThemeSettings theme, out string error) =>
        TryApplyInternal(theme, save: true, out error);

    public static bool TryPreview(ThemeSettings theme, out string error) =>
        TryApplyInternal(theme, save: false, out error);

    private static bool TryApplyInternal(ThemeSettings theme, bool save, out string error)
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
            ApplyBackground(resources, background, theme);
            ApplyPanelBackground(resources, panel, theme.ContainerOpacity);
            ApplyOuterFrameBackground(resources, panel, theme);
            SetBrush(resources, "MainText", text);
            SetBrush(resources, "MutedText", muted);
            SetBrush(resources, "AccentBrush", accent);
            SetBrush(resources, "ControlBackground", control, theme.ContainerOpacity);
            SetBrush(resources, "GridBackground", control, theme.ContainerOpacity);
            SetBrush(resources, "GridRowBackground", Parse(theme.Panel), theme.ContainerOpacity);
            SetBrush(resources, "GridAlternateBackground", Parse(theme.Panel), theme.ContainerOpacity);
            SetBrush(resources, "BorderBrush", border);
            resources["ViewportBackgroundColor"] = control;
            var normalized = theme with { Background = Hex(background), Panel = Hex(panel), Text = Hex(text), MutedText = Hex(muted), Accent = Hex(accent), Control = Hex(control), Border = Hex(border), BackgroundImageMode = theme.BackgroundImageMode ?? "Fill", UiOpacity = Math.Clamp(theme.UiOpacity, 0.0, 1.0), ContainerOpacity = Math.Clamp(theme.ContainerOpacity, 0.0, 1.0) };
            if (save)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(normalized, Options));
            }
            error = save ? "Theme applied and saved." : "Theme preview applied.";
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static void ApplyBackground(ResourceDictionary resources, Color color, ThemeSettings theme)
    {
        _gifTimer?.Stop();
        _gifTimer = null;
        _gifFrames = Array.Empty<BitmapFrame>();
        _gifFrameIndex = 0;
        var path = theme.BackgroundImagePath?.Trim();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            resources["WindowBackground"] = new SolidColorBrush(color);
            return;
        }
        var stretch = theme.BackgroundImageMode switch
        {
            "Fit" => Stretch.Uniform,
            "Stretch" => Stretch.Fill,
            "Center" => Stretch.None,
            _ => Stretch.UniformToFill
        };
        BitmapSource image;
        if (string.Equals(Path.GetExtension(path), ".gif", StringComparison.OrdinalIgnoreCase))
        {
            var decoder = new GifBitmapDecoder(new Uri(path), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (theme.AnimateGif && decoder.Frames.Count > 1)
            {
                _gifFrames = decoder.Frames.ToArray();
                image = _gifFrames[0];
            }
            else image = decoder.Frames[0];
        }
        else
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(path);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmap.EndInit();
            bitmap.Freeze();
            image = bitmap;
        }
        var brush = new ImageBrush(image) { Stretch = stretch };
        if (string.Equals(theme.BackgroundImageMode, "Tile", StringComparison.OrdinalIgnoreCase))
        {
            brush.Stretch = Stretch.None;
            brush.TileMode = TileMode.Tile;
            brush.Viewport = new Rect(0, 0, image.PixelWidth, image.PixelHeight);
            brush.ViewportUnits = BrushMappingMode.Absolute;
        }
        resources["WindowBackground"] = brush;
        if (_gifFrames.Length > 1)
        {
            _gifTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _gifTimer.Tick += (_, _) =>
            {
                _gifFrameIndex = (_gifFrameIndex + 1) % _gifFrames.Length;
                resources["WindowBackground"] = new ImageBrush(_gifFrames[_gifFrameIndex]) { Stretch = stretch };
            };
            _gifTimer.Start();
        }
    }

    private static void ApplyPanelBackground(ResourceDictionary resources, Color color, double opacity)
    {
        // The smaller cards remain fully opaque; only the outer frame gets the transparency setting.
        resources["PanelBackground"] = new SolidColorBrush(color) { Opacity = Math.Clamp(opacity, 0.0, 1.0) };
    }

    private static void ApplyOuterFrameBackground(ResourceDictionary resources, Color color, ThemeSettings theme)
    {
        var path = theme.PanelImagePath?.Trim();
        Brush brush;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(path);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            brush = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        }
        else
        {
            brush = new SolidColorBrush(color);
        }
        brush.Opacity = Math.Clamp(theme.UiOpacity, 0.0, 1.0) * Math.Clamp(theme.ContainerOpacity, 0.0, 1.0);
        resources["OuterFrameBackground"] = brush;
    }

    private static Color Parse(string value) => (Color)ColorConverter.ConvertFromString(value);
    private static string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    private static void SetBrush(ResourceDictionary resources, string key, Color color, double opacity = 1.0)
    {
        // WPF resource brushes may be frozen (read-only). Replace the resource instead of mutating it.
        resources[key] = new SolidColorBrush(color) { Opacity = Math.Clamp(opacity, 0.35, 1.0) };
    }
    private static Color ContrastText(Color background)
    {
        static double Linear(byte channel) { var c = channel / 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        var luminance = 0.2126 * Linear(background.R) + 0.7152 * Linear(background.G) + 0.0722 * Linear(background.B);
        return luminance > 0.48 ? Colors.Black : Colors.White;
    }
}
