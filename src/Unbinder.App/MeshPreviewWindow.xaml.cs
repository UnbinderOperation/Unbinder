using System;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Unbinder.Services;
using HelixToolkit.Wpf.SharpDX;
using HelixToolkit.Geometry;
using HelixToolkit.SharpDX;
using HelixToolkit.SharpDX.Assimp;
using Unbinder.Models;

namespace Unbinder;

public partial class MeshPreviewWindow : Window
{
    private readonly string _modelPath;
    private readonly UnrealArchiveService _archiveService;
    private readonly string _virtualPath;
    private readonly string _meshName;
    private int _texturePreviewRequestId;
    private bool _isDemoPreview;

    public MeshPreviewWindow(
        MeshPreviewExportResult preview,
        string meshName,
        string virtualPath,
        UnrealArchiveService archiveService)
    {
        InitializeComponent();
        _modelPath = preview.ModelPath;
        _meshName = meshName;
        _virtualPath = virtualPath;
        _isDemoPreview = virtualPath.StartsWith("DEMO/", StringComparison.OrdinalIgnoreCase);
        _archiveService = archiveService;
        MeshNameText.Text = meshName;
        Title = $"Unbinder - {meshName}";
        MeshViewport.EffectsManager = new DefaultEffectsManager();

        MaterialList.ItemsSource = preview.Materials;
        if (preview.Materials.Count > 0)
        {
            MaterialList.SelectedIndex = 0;
            MaterialInspectorStatus.Text =
                $"{preview.Materials.Count:N0} material slot(s) found. Texture references are listed for the selected slot.";
        }
        else
        {
            MaterialNameText.Text = "No material slots were found for this mesh.";
            MaterialInspectorStatus.Text = "This mesh may not contain material assignments, or its material data may not be available in the selected package.";
        }
    }

    private void MaterialList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (MaterialList.SelectedItem is not MeshMaterialInfo material)
        {
            MaterialNameText.Text = "Select a material slot";
            MaterialTextureList.ItemsSource = null;
            MaterialTexturePreviewImage.Source = null;
            MaterialTexturePreviewStatus.Text = "Select a texture reference to preview it.";
            return;
        }

        MaterialNameText.Text = material.MaterialName;
        MaterialTextureList.ItemsSource = material.TextureNames;
        MaterialTextureList.SelectedIndex = -1;
        MaterialTexturePreviewImage.Source = null;
        MaterialTexturePreviewStatus.Text = "Select a texture reference to preview it.";
        MaterialInspectorStatus.Text = material.TextureNames.Count == 0
            ? "No texture references were resolved for this material."
            : $"{material.TextureNames.Count:N0} texture reference(s) found.";
    }

    private async void MaterialTextureList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MaterialTextureList.SelectedItem is not string textureName)
            return;

        var requestId = ++_texturePreviewRequestId;
        MaterialTexturePreviewImage.Source = null;
        MaterialTexturePreviewStatus.Text = $"Decoding {textureName}...";

        try
        {
            var previewPath = await Task.Run(() =>
                _archiveService.PreviewMaterialTextureAsync(_virtualPath, _meshName, textureName));

            if (requestId != _texturePreviewRequestId ||
                MaterialTextureList.SelectedItem is not string currentName ||
                !string.Equals(currentName, textureName, StringComparison.Ordinal))
                return;

            if (previewPath is null || !File.Exists(previewPath))
            {
                MaterialTexturePreviewStatus.Text =
                    "The referenced texture could not be resolved or decoded from the loaded archives.";
                return;
            }

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(previewPath, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            MaterialTexturePreviewImage.Source = bitmap;
            MaterialTexturePreviewStatus.Text = $"Preview: {textureName}";
        }
        catch (Exception ex)
        {
            if (requestId == _texturePreviewRequestId)
                MaterialTexturePreviewStatus.Text = $"Texture preview failed: {ex.Message}";
        }
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            MeshStatusText.Text = _isDemoPreview
                ? "Building the built-in demo cube..."
                : "Loading exported mesh into the 3D viewport...";

            if (_isDemoPreview)
            {
                var builder = new MeshBuilder();
                builder.AddBox(Vector3.Zero, 2, 2, 2);
                var cube = new MeshGeometryModel3D
                {
                    Geometry = builder.ToMeshGeometry3D(),
                    Material = PhongMaterials.Silver
                };
                MeshViewport.Items.Add(cube);
                MeshViewport.ZoomExtents();
                MeshStatusText.Text = "Demo cube loaded. Drag to orbit, right-drag to pan, and use the mouse wheel to zoom.";
                return;
            }

            var scene = await Task.Run(() => new Importer().Load(_modelPath));
            if (scene?.Root is null)
                throw new InvalidOperationException("The mesh importer did not return a scene.");

            var sceneGroup = new SceneNodeGroupModel3D();
            sceneGroup.AddNode(scene.Root);
            MeshViewport.Items.Add(sceneGroup);
            MeshViewport.ZoomExtents();
            MeshStatusText.Text = "Mesh loaded. Drag to orbit, right-drag to pan, and use the mouse wheel to zoom.";
        }
        catch (Exception ex)
        {
            var details = ex.ToString();
            MeshStatusText.Text = $"Could not display this mesh: {ex.GetType().Name}: {ex.Message}";
            MessageBox.Show(this,
                $"Unbinder could not load this exported mesh into the viewport.\n\nFull diagnostic details (including inner exceptions):\n\n{details}",
                "Unbinder - Mesh preview error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        var directory = Path.GetDirectoryName(_modelPath);
        if (directory is null || !Directory.Exists(directory))
            return;

        try
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "Unbinder", "MeshPreview");
            if (directory.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
                Directory.Delete(directory, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
