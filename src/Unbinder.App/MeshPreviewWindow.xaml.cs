using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using HelixToolkit.Wpf.SharpDX;
using HelixToolkit.SharpDX;
using HelixToolkit.SharpDX.Assimp;
using Unbinder.Models;

namespace Unbinder;

public partial class MeshPreviewWindow : Window
{
    private readonly string _modelPath;

    public MeshPreviewWindow(MeshPreviewExportResult preview, string meshName)
    {
        InitializeComponent();
        _modelPath = preview.ModelPath;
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
            return;
        }

        MaterialNameText.Text = material.MaterialName;
        MaterialTextureList.ItemsSource = material.TextureNames;
        MaterialInspectorStatus.Text = material.TextureNames.Count == 0
            ? "No texture references were resolved for this material."
            : $"{material.TextureNames.Count:N0} texture reference(s) found.";
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            MeshStatusText.Text = "Loading exported mesh into the 3D viewport...";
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
            MeshStatusText.Text = $"Could not display this mesh: {ex.Message}";
            MessageBox.Show(this,
                $"Unbinder could not load this exported mesh into the viewport. The package may use unsupported mesh data or require additional mappings.\n\n{ex.Message}",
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
