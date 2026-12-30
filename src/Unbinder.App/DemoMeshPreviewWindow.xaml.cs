using System;
using System.Numerics;
using System.Windows;
using HelixToolkit.Wpf.SharpDX;
using HelixToolkit.SharpDX;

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
        try
        {
            var builder = new MeshBuilder();
            builder.AddBox(Vector3.Zero, 2, 2, 2);
            var cube = new MeshGeometryModel3D
            {
                Geometry = builder.ToMeshGeometry3D(),
                Material = PhongMaterials.Silver
            };
            DemoViewport.Items.Add(cube);
            DemoViewport.ZoomExtents();
            DemoPreviewStatus.Text = "Demo cube rendered locally — no Unreal package required.";
        }
        catch (Exception ex)
        {
            DemoPreviewStatus.Text = $"Demo preview failed: {ex.GetType().Name}: {ex.Message}";
            MessageBox.Show(this, ex.ToString(), "Demo 3D Preview",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}