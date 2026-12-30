using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Unbinder;

public partial class DemoMeshPreviewWindow : Window
{
    public DemoMeshPreviewWindow()
    {
        InitializeComponent();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var mesh = CreateCubeMesh();
            var material = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(190, 198, 210)));
            var cube = new GeometryModel3D(mesh, material)
            {
                BackMaterial = material
            };

            var scene = new Model3DGroup();
            scene.Children.Add(new AmbientLight(Color.FromRgb(105, 105, 105)));
            scene.Children.Add(new DirectionalLight(Colors.White, new Vector3D(-1, -2, -3)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(110, 110, 120), new Vector3D(2, 1, 1)));
            scene.Children.Add(cube);

            DemoModelVisual.Content = scene;
            DemoPreviewStatus.Text = "Demo cube rendered locally — no Unreal package or external 3D engine required.";
        }
        catch (Exception ex)
        {
            DemoPreviewStatus.Text = $"Demo preview failed: {ex.GetType().Name}: {ex.Message}";
            MessageBox.Show(this, ex.ToString(), "Demo 3D Preview",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static MeshGeometry3D CreateCubeMesh()
    {
        var mesh = new MeshGeometry3D();

        // Separate vertices per face keep the lighting flat and predictable.
        AddFace(mesh,
            new Point3D(-1, -1,  1), new Point3D( 1, -1,  1),
            new Point3D( 1,  1,  1), new Point3D(-1,  1,  1),
            new Vector3D(0, 0, 1));
        AddFace(mesh,
            new Point3D( 1, -1, -1), new Point3D(-1, -1, -1),
            new Point3D(-1,  1, -1), new Point3D( 1,  1, -1),
            new Vector3D(0, 0, -1));
        AddFace(mesh,
            new Point3D(-1, -1, -1), new Point3D(-1, -1,  1),
            new Point3D(-1,  1,  1), new Point3D(-1,  1, -1),
            new Vector3D(-1, 0, 0));
        AddFace(mesh,
            new Point3D( 1, -1,  1), new Point3D( 1, -1, -1),
            new Point3D( 1,  1, -1), new Point3D( 1,  1,  1),
            new Vector3D(1, 0, 0));
        AddFace(mesh,
            new Point3D(-1,  1,  1), new Point3D( 1,  1,  1),
            new Point3D( 1,  1, -1), new Point3D(-1,  1, -1),
            new Vector3D(0, 1, 0));
        AddFace(mesh,
            new Point3D(-1, -1, -1), new Point3D( 1, -1, -1),
            new Point3D( 1, -1,  1), new Point3D(-1, -1,  1),
            new Vector3D(0, -1, 0));

        mesh.Freeze();
        return mesh;
    }

    private static void AddFace(
        MeshGeometry3D mesh,
        Point3D a, Point3D b, Point3D c, Point3D d,
        Vector3D normal)
    {
        var start = mesh.Positions.Count;
        mesh.Positions.Add(a);
        mesh.Positions.Add(b);
        mesh.Positions.Add(c);
        mesh.Positions.Add(d);
        for (var i = 0; i < 4; i++)
            mesh.Normals.Add(normal);

        mesh.TriangleIndices.Add(start);
        mesh.TriangleIndices.Add(start + 1);
        mesh.TriangleIndices.Add(start + 2);
        mesh.TriangleIndices.Add(start);
        mesh.TriangleIndices.Add(start + 2);
        mesh.TriangleIndices.Add(start + 3);
    }
}