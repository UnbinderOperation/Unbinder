using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Unbinder.Models;
using Unbinder.Services;

namespace Unbinder;

public partial class AssetViewerWindow : Window
{
    private readonly string _virtualPath;
    private readonly UnrealArchiveService _archiveService;
    private readonly ObservableCollection<AssetViewerItem> _assets = new();
    private int _previewRequestId;

    public AssetViewerWindow(
        string virtualPath,
        PackageInspectionResult inspection,
        UnrealArchiveService archiveService)
    {
        InitializeComponent();
        _virtualPath = virtualPath;
        _archiveService = archiveService;
        PackagePathText.Text = virtualPath;
        AssetList.ItemsSource = _assets;

        foreach (var name in inspection.TextureNames)
            _assets.Add(new AssetViewerItem(name, "Texture", "Texture"));

        foreach (var name in inspection.StaticMeshNames)
            _assets.Add(new AssetViewerItem(name, "Static mesh", "StaticMesh"));

        var knownNames = inspection.TextureNames
            .Concat(inspection.StaticMeshNames)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var export in inspection.Exports)
        {
            var parts = export.Split(" — ", 2, StringSplitOptions.TrimEntries);
            var name = parts[0];
            var kind = parts.Length > 1 ? parts[1] : "Unclassified export";
            if (!knownNames.Contains(name))
                _assets.Add(new AssetViewerItem(name, kind, "Other"));
        }

        Title = $"Unbinder - {inspection.PackageName}";
        if (_assets.Count > 0)
            AssetList.SelectedIndex = 0;
        else
            AssetDetailsText.Text = "This package did not expose any inspectable exports.";
    }

    private async void AssetList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var requestId = ++_previewRequestId;
        TextureImage.Source = null;
        TextureImage.Visibility = Visibility.Collapsed;
        DetailsScroll.Visibility = Visibility.Visible;
        PreviewMeshButton.IsEnabled = false;

        if (AssetList.SelectedItem is not AssetViewerItem asset)
        {
            SelectedAssetTitle.Text = "Select an asset";
            AssetDetailsText.Text = "Choose an asset from the package contents.";
            ViewerStatusText.Text = string.Empty;
            return;
        }

        SelectedAssetTitle.Text = asset.Name;
        if (asset.Category == "Texture")
        {
            AssetDetailsText.Text = $"Texture asset\n\nName: {asset.Name}\nClass: {asset.Kind}\n\nDecoding texture preview...";
            ViewerStatusText.Text = "Loading texture preview...";
            try
            {
                var previewPath = await Task.Run(() =>
                    _archiveService.PreviewTextureAsync(_virtualPath, asset.Name));
                if (requestId != _previewRequestId ||
                    AssetList.SelectedItem is not AssetViewerItem current ||
                    current.Name != asset.Name)
                    return;

                if (previewPath is null || !File.Exists(previewPath))
                {
                    ViewerStatusText.Text = "The texture could not be decoded by the current export pipeline.";
                    return;
                }

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(previewPath, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                TextureImage.Source = bitmap;
                TextureImage.Visibility = Visibility.Visible;
                DetailsScroll.Visibility = Visibility.Collapsed;
                AssetDetailsText.Text = $"Texture: {asset.Name}\nDimensions: {bitmap.PixelWidth} × {bitmap.PixelHeight}\nFormat: PNG preview";
                ViewerStatusText.Text = "Texture decoded successfully.";
            }
            catch (Exception ex)
            {
                if (requestId == _previewRequestId)
                {
                    AssetDetailsText.Text = $"Texture: {asset.Name}\nClass: {asset.Kind}\n\nPreview error: {ex.Message}";
                    ViewerStatusText.Text = "Texture preview failed.";
                }
            }
            return;
        }

        if (asset.Category == "StaticMesh")
        {
            AssetDetailsText.Text =
                $"Static mesh\n\nName: {asset.Name}\nClass: {asset.Kind}\n\n" +
                "This asset can be exported to an intermediate glTF model and opened in the 3D viewport.";
            PreviewMeshButton.IsEnabled = true;
            ViewerStatusText.Text = "Ready to prepare the 3D preview.";
            return;
        }

        AssetDetailsText.Text =
            $"Asset information\n\nName: {asset.Name}\nClass: {asset.Kind}\n\n" +
            "Unbinder can identify this export, but does not yet have a dedicated preview for this asset type. " +
            "It remains listed here so it can be inspected as viewer support expands.";
        ViewerStatusText.Text = "No dedicated preview is available for this asset type yet.";
    }

    private async void PreviewMesh_Click(object sender, RoutedEventArgs e)
    {
        if (AssetList.SelectedItem is not AssetViewerItem asset || asset.Category != "StaticMesh")
            return;

        PreviewMeshButton.IsEnabled = false;
        ViewerStatusText.Text = $"Preparing 3D preview for {asset.Name}...";
        try
        {
            var preview = await Task.Run(() =>
                _archiveService.ExportStaticMeshPreviewAsync(_virtualPath, asset.Name));
            if (preview is null || string.IsNullOrWhiteSpace(preview.ModelPath) ||
                !File.Exists(preview.ModelPath))
                throw new InvalidOperationException("CUE4Parse did not produce a GLB mesh preview.");

            var window = new MeshPreviewWindow(preview, asset.Name, _virtualPath, _archiveService)
            {
                Owner = this
            };
            window.ShowDialog();
            ViewerStatusText.Text = $"Closed 3D preview for {asset.Name}.";
        }
        catch (Exception ex)
        {
            ViewerStatusText.Text = $"3D preview failed: {ex.Message}";
            MessageBox.Show(this,
                $"Could not open the 3D preview for {asset.Name}.\n\n{ex.Message}",
                "Unbinder - Asset Viewer", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (IsLoaded && AssetList.SelectedItem is AssetViewerItem current &&
                current.Name == asset.Name)
                PreviewMeshButton.IsEnabled = true;
        }
    }

    private sealed record AssetViewerItem(string Name, string Kind, string Category);
}
