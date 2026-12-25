using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Unbinder.Models;

namespace Unbinder;

public partial class DemoModeWindow : Window
{
    private readonly IReadOnlyList<DemoAsset> _assets =
    [
        new("T_AncientStone_Albedo", "Texture2D", "2048 × 2048 • Albedo • Fictional stone surface", "stone"),
        new("T_CopperPanel_Albedo", "Texture2D", "1024 × 1024 • Albedo • Fictional metal surface", "copper"),
        new("T_ForestMoss_Albedo", "Texture2D", "1024 × 1024 • Albedo • Fictional moss surface", "moss"),
        new("SM_Demo_Cube", "StaticMesh", "Sample mesh • 1 material slot • Generated OBJ", "mesh")
    ];

    public DemoModeWindow()
    {
        InitializeComponent();
        SampleAssetsList.ItemsSource = _assets;
        SampleAssetsList.SelectedIndex = 0;
    }

    private void SampleAssetsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SampleAssetsList.SelectedItem is not DemoAsset asset)
            return;

        AssetNameText.Text = asset.DisplayName;
        AssetMetadataText.Text = $"TYPE: {asset.Type}\n{asset.Description}\n\nSOURCE: Built-in demonstration data";
        var isTexture = asset.Kind != "mesh";
        SampleTextureImage.Source = isTexture ? CreateSampleTexture(asset.Kind) : null;
        PreviewPlaceholderText.Visibility = isTexture ? Visibility.Collapsed : Visibility.Visible;
        PreviewPlaceholderText.Text = isTexture
            ? string.Empty
            : "This sample is a 3D mesh. Use the button below to open it in the model viewer.";
        PreviewSampleMeshButton.IsEnabled = asset.Kind == "mesh";
        DemoStatusText.Text = isTexture
            ? "Procedural preview generated locally. This is not an extracted Unreal texture."
            : "Select Open sample 3D model to test the 3D viewport.";
    }

    private static BitmapSource CreateSampleTexture(string kind)
    {
        const int size = 512;
        var bitmap = new WriteableBitmap(size, size, 96, 96, PixelFormats.Bgra32, null);
        var pixels = new byte[size * size * 4];
        var random = new Random(kind.GetHashCode(StringComparison.Ordinal));
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var noise = random.Next(-18, 19);
            byte red, green, blue;
            switch (kind)
            {
                case "copper":
                    red = Clamp(166 + noise); green = Clamp(91 + noise); blue = Clamp(48 + noise);
                    break;
                case "moss":
                    red = Clamp(66 + noise); green = Clamp(103 + noise); blue = Clamp(48 + noise);
                    break;
                default:
                    red = Clamp(112 + noise); green = Clamp(119 + noise); blue = Clamp(128 + noise);
                    break;
            }

            var index = (y * size + x) * 4;
            pixels[index] = blue;
            pixels[index + 1] = green;
            pixels[index + 2] = red;
            pixels[index + 3] = 255;
        }

        bitmap.WritePixels(new Int32Rect(0, 0, size, size), pixels, size * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);

    private void PreviewSampleMesh_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var directory = Path.Combine(Path.GetTempPath(), "Unbinder", "Demo");
            Directory.CreateDirectory(directory);
            var modelPath = Path.Combine(directory, "DemoCube.obj");
            var materialPath = Path.Combine(directory, "DemoCube.mtl");
            File.WriteAllText(materialPath,
                "newmtl DemoMaterial\nKa 0.15 0.15 0.18\nKd 0.45 0.55 0.78\nKs 0.25 0.25 0.25\nNs 24\n");
            File.WriteAllText(modelPath,
                "mtllib DemoCube.mtl\n" +
                "o DemoCube\n" +
                "v -1 -1 -1\nv 1 -1 -1\nv 1 1 -1\nv -1 1 -1\n" +
                "v -1 -1 1\nv 1 -1 1\nv 1 1 1\nv -1 1 1\n" +
                "usemtl DemoMaterial\n" +
                "f 1 2 3 4\nf 5 8 7 6\nf 1 5 6 2\n" +
                "f 2 6 7 3\nf 3 7 8 4\nf 5 1 4 8\n");

            var preview = new MeshPreviewExportResult(
                modelPath,
                [new MeshMaterialInfo("Demo Slot", "DemoMaterial", Array.Empty<string>())]);
            var viewer = new MeshPreviewWindow(
                preview, "SM_Demo_Cube", "DEMO/SM_Demo_Cube", new Services.UnrealArchiveService())
            {
                Owner = this
            };
            viewer.ShowDialog();
            DemoStatusText.Text = "Sample model viewer closed. The real archive reader was not used.";
        }
        catch (Exception ex)
        {
            DemoStatusText.Text = $"Could not open the sample model: {ex.Message}";
        }
    }

    private sealed record DemoAsset(string DisplayName, string Type, string Description, string Kind);
}