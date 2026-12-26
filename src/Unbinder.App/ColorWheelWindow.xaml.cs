using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Unbinder;

public partial class ColorWheelWindow : Window
{
    private const int Size = 250;
    private double _hue = 260;
    private double _saturation = 0.45;
    private bool _updatingText;
    public string SelectedHex { get; private set; } = "#8B7CFF";

    public ColorWheelWindow(string initial)
    {
        InitializeComponent();
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(initial);
            ColorToHsv(color, out _hue, out _saturation, out var value);
            BrightnessSlider.Value = value;
        }
        catch { }
        DrawWheel();
        UpdateColor();
    }

    private void DrawWheel()
    {
        var bitmap = new WriteableBitmap(Size, Size, 96, 96, PixelFormats.Bgra32, null);
        var pixels = new byte[Size * Size * 4];
        var center = (Size - 1) / 2.0;
        var radius = center - 2;
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var dx = x - center; var dy = center - y;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            var i = (y * Size + x) * 4;
            if (distance > radius) { pixels[i + 3] = 0; continue; }
            var hue = (Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360;
            var sat = Math.Min(1, distance / radius);
            var color = FromHsv(hue, sat, 1);
            pixels[i] = color.B; pixels[i + 1] = color.G; pixels[i + 2] = color.R; pixels[i + 3] = 255;
        }
        bitmap.WritePixels(new Int32Rect(0, 0, Size, Size), pixels, Size * 4, 0);
        WheelImage.Source = bitmap;
    }

    private void WheelImage_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var p = e.GetPosition(WheelImage);
        var cx = WheelImage.ActualWidth / 2; var cy = WheelImage.ActualHeight / 2;
        var dx = p.X - cx; var dy = cy - p.Y;
        var radius = Math.Min(cx, cy) - 2;
        if (Math.Sqrt(dx * dx + dy * dy) > radius) return;
        _hue = (Math.Atan2(dy, dx) * 180 / Math.PI + 360) % 360;
        _saturation = Math.Min(1, Math.Sqrt(dx * dx + dy * dy) / radius);
        UpdateColor();
    }

    private void BrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ColorPreview != null) UpdateColor();
    }

    private void UpdateColor()
    {
        var color = FromHsv(_hue, _saturation, BrightnessSlider.Value);
        SelectedHex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        ColorPreview.Background = new SolidColorBrush(color);
        _updatingText = true; HexText.Text = SelectedHex; _updatingText = false;
    }

    private void HexText_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_updatingText) return;
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(HexText.Text);
            ColorPreview.Background = new SolidColorBrush(color);
            SelectedHex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            ColorToHsv(color, out _hue, out _saturation, out var value);
            if (BrightnessSlider != null) BrightnessSlider.Value = value;
        }
        catch { }
    }

    private static Color FromHsv(double h, double s, double v)
    {
        var c = v * s; var x = c * (1 - Math.Abs(h / 60 % 2 - 1)); var m = v - c;
        double r=0,g=0,b=0;
        if (h < 60) { r=c; g=x; } else if (h < 120) { r=x; g=c; } else if (h < 180) { g=c; b=x; } else if (h < 240) { g=x; b=c; } else if (h < 300) { r=x; b=c; } else { r=c; b=x; }
        return Color.FromRgb((byte)Math.Round((r+m)*255), (byte)Math.Round((g+m)*255), (byte)Math.Round((b+m)*255));
    }

    private static void ColorToHsv(Color color, out double h, out double s, out double v)
    {
        var r=color.R/255.0; var g=color.G/255.0; var b=color.B/255.0;
        var max=Math.Max(r,Math.Max(g,b)); var min=Math.Min(r,Math.Min(g,b)); var delta=max-min;
        h=0; if (delta>0) { if(max==r) h=60*((g-b)/delta%6); else if(max==g) h=60*((b-r)/delta+2); else h=60*((r-g)/delta+4); }
        if(h<0) h+=360; s=max==0?0:delta/max; v=max;
    }

    private void UseColor_Click(object sender, RoutedEventArgs e) { try { var c=(Color)ColorConverter.ConvertFromString(HexText.Text); SelectedHex=$"#{c.R:X2}{c.G:X2}{c.B:X2}"; DialogResult=true; } catch { MessageBox.Show(this,"Enter a valid color value.","Invalid color",MessageBoxButton.OK,MessageBoxImage.Warning); } }
    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult=false;
}