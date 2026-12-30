using System;
using System.Numerics;
using System.Windows;
using HelixToolkit.Wpf.SharpDX;
using HelixToolkit.SharpDX;
using HelixToolkit.Geometry;

namespace Unbinder;

public partial class DemoMeshPreviewWindow : Window
{
    public DemoMeshPreviewWindow()
    {
        InitializeComponent();
        DemoViewport.EffectsManager = new DefaultEffectsManager();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var stage = "create cube geometry";
        try
        {
            var builder = new MeshBuilder();
            builder.AddBox(Vector3.Zero, 2, 2, 2);

            stage = "create Helix mesh model";
            var cube = new MeshGeometryModel3D
            {
                Geometry = builder.ToMeshGeometry3D(),
                Material = PhongMaterials.Silver
            };

            stage = "add model to Helix viewport";
            DemoViewport.Items.Add(cube);

            stage = "fit camera to model";
            DemoViewport.ZoomExtents();

            DemoPreviewStatus.Text = "Demo cube rendered locally — no Unreal package required.";
        }
        catch (Exception ex)
        {
            DemoPreviewStatus.Text = $"Demo preview failed during {stage}: {ex.GetType().Name}: {ex.Message}";
            MessageBox.Show(this, $"The Helix demo viewport failed during: {stage}\n\n{ex}",
                "Demo 3D Preview", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}