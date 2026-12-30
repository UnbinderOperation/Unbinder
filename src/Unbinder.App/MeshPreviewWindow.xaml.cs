using System;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Unbinder.Services;
using HelixToolkit.Wpf.SharpDX;
using HelixToolkit.SharpDX;
using HelixToolkit.Geometry;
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
        ArgumentNullException.ThrowIfNull(preview);
        _modelPath = preview.ModelPath ?? string.Empty;
        _meshName = meshName;
        _virtualPath = virtualPath;
        _isDemoPreview = virtualPath.StartsWith("DEMO/", StringComparison.OrdinalIgnoreCase);
        _archiveService = archiveService;
        MeshNameText.Text = meshName;
        Title = LocalizationManager.GetText("MeshViewerTitle");
        MeshViewport.EffectsManager = new DefaultEffectsManager();

        var materials = preview.Materials ?? Array.Empty<MeshMaterialInfo>();
        MaterialList.ItemsSource = materials;
        if (materials.Count > 0)
        {
            MaterialList.SelectedIndex = 0;
            MaterialInspectorStatus.Text =
                $"{materials.Count:N0} {LocalizationManager.GetText("MaterialSlots").ToLowerInvariant()}.";
        }
        else
        {
            MaterialNameText.Text = LocalizationManager.GetText("NoMaterialSlots");
            MaterialInspectorStatus.Text = LocalizationManager.GetText("NoMaterialSlots");
        }
    }

    private void MaterialList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (MaterialList.SelectedItem is not MeshMaterialInfo material)
        {
            MaterialNameText.Text = LocalizationManager.GetText("SelectMaterial");
            MaterialTextureList.ItemsSource = null;
            MaterialTexturePreviewImage.Source = null;
            MaterialTexturePreviewStatus.Text = LocalizationManager.GetText("SelectTexture");
            return;
        }

        MaterialNameText.Text = material.MaterialName;
        MaterialTextureList.ItemsSource = material.TextureNames;
        MaterialTextureList.SelectedIndex = -1;
        MaterialTexturePreviewImage.Source = null;
        MaterialTexturePreviewStatus.Text = LocalizationManager.GetText("SelectTexture");
        MaterialInspectorStatus.Text = material.TextureNames.Count == 0
            ? LocalizationManager.GetText("NoTextureRefs")
            : $"{material.TextureNames.Count:N0}{LocalizationManager.GetText("TextureRefsFound")}";
    }

    private async void MaterialTextureList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MaterialTextureList.SelectedItem is not string textureName)
            return;

        var requestId = ++_texturePreviewRequestId;
        MaterialTexturePreviewImage.Source = null;
        MaterialTexturePreviewStatus.Text = LocalizationManager.GetText("DecodingTextureName") + textureName + "...";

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
                    LocalizationManager.GetText("TextureUnresolved");
                return;
            }

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(previewPath, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            MaterialTexturePreviewImage.Source = bitmap;
            MaterialTexturePreviewStatus.Text = LocalizationManager.GetText("PreviewLabel") + textureName;
        }
        catch (Exception ex)
        {
            if (requestId == _texturePreviewRequestId)
                MaterialTexturePreviewStatus.Text = LocalizationManager.GetText("MeshTextureFailed") + ex.Message;
        }
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            MeshStatusText.Text = _isDemoPreview
                ? LocalizationManager.GetText("BuildingDemo")
                : LocalizationManager.GetText("LoadingMesh");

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
                MeshStatusText.Text = LocalizationManager.GetText("DemoCubeLoaded");
                return;
            }

            var scene = await Task.Run(() => new Importer().Load(_modelPath));
            if (scene?.Root is null)
                throw new InvalidOperationException(LocalizationManager.GetText("ImporterNoScene"));

            var sceneGroup = new SceneNodeGroupModel3D();
            sceneGroup.AddNode(scene.Root);
            MeshViewport.Items.Add(sceneGroup);
            MeshViewport.ZoomExtents();
            MeshStatusText.Text = LocalizationManager.GetText("MeshLoaded");
        }
        catch (Exception ex)
        {
            var details = ex.ToString();
            MeshStatusText.Text = $"{LocalizationManager.GetText("MeshDisplayFailed")}{ex.GetType().Name}: {ex.Message}";
            MessageBox.Show(this,
                LocalizationManager.GetText("MeshErrorIntro") + details,
                LocalizationManager.GetText("MeshViewerTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void FitModel_Click(object sender, RoutedEventArgs e)
    {
        MeshViewport.ZoomExtents();
        MeshStatusText.Text = LocalizationManager.GetText("MeshLoaded");
    }

    private void DisplayOptions_Changed(object sender, RoutedEventArgs e)
    {
        MeshViewport.ShowCoordinateSystem = ShowAxesToggle.IsChecked == true;
        MeshViewport.ShowViewCube = ShowViewCubeToggle.IsChecked == true;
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
