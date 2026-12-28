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
            _assets.Add(new AssetViewerItem(name, LocalizationManager.GetText("TextureLabel"), "Texture"));

        foreach (var name in inspection.StaticMeshNames)
            _assets.Add(new AssetViewerItem(name, LocalizationManager.GetText("StaticMeshLabel"), "StaticMesh"));

        var knownNames = inspection.TextureNames
            .Concat(inspection.StaticMeshNames)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var export in inspection.Exports)
        {
            var parts = export.Split(" — ", 2, StringSplitOptions.TrimEntries);
            var name = parts[0];
            var kind = parts.Length > 1 ? parts[1] : LocalizationManager.GetText("AssetInfoLabel");
            if (!knownNames.Contains(name))
                _assets.Add(new AssetViewerItem(name, kind, "Other"));
        }

        Title = $"{LocalizationManager.GetText("AssetViewerTitle")} - {inspection.PackageName}";
        if (_assets.Count > 0)
            AssetList.SelectedIndex = 0;
        else
            AssetDetailsText.Text = LocalizationManager.GetText("AssetEmpty");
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
            SelectedAssetTitle.Text = LocalizationManager.GetText("SelectAsset");
            AssetDetailsText.Text = LocalizationManager.GetText("ChooseAssetStatus");
            ViewerStatusText.Text = string.Empty;
            return;
        }

        SelectedAssetTitle.Text = asset.Name;
        if (asset.Category == "Texture")
        {
            AssetDetailsText.Text = $"{LocalizationManager.GetText("TextureLabel")}\n\n{LocalizationManager.GetText("NameLabel")}: {asset.Name}\n{LocalizationManager.GetText("ClassLabel")}: {asset.Kind}\n\n{LocalizationManager.GetText("LoadingTexture")}";
            ViewerStatusText.Text = LocalizationManager.GetText("LoadingTexture");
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
                    ViewerStatusText.Text = LocalizationManager.GetText("TextureDecodeFailed");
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
                AssetDetailsText.Text = $"{LocalizationManager.GetText("TextureLabel")}: {asset.Name}\n{LocalizationManager.GetText("DimensionsLabel")}: {bitmap.PixelWidth} × {bitmap.PixelHeight}\n{LocalizationManager.GetText("FormatLabel")}: PNG";
                ViewerStatusText.Text = LocalizationManager.GetText("TextureDecoded");
            }
            catch (Exception ex)
            {
                if (requestId == _previewRequestId)
                {
                    AssetDetailsText.Text = $"{LocalizationManager.GetText("TextureLabel")}: {asset.Name}\n{LocalizationManager.GetText("ClassLabel")}: {asset.Kind}\n\n{LocalizationManager.GetText("TexturePreviewError")}{ex.Message}";
                    ViewerStatusText.Text = LocalizationManager.GetText("MeshTextureFailed");
                }
            }
            return;
        }

        if (asset.Category == "StaticMesh")
        {
            AssetDetailsText.Text =
                $"{LocalizationManager.GetText("StaticMeshLabel")}\n\n{LocalizationManager.GetText("NameLabel")}: {asset.Name}\n{LocalizationManager.GetText("ClassLabel")}: {asset.Kind}\n\n" +
                LocalizationManager.GetText("StaticMeshHelp");
            PreviewMeshButton.IsEnabled = true;
            ViewerStatusText.Text = LocalizationManager.GetText("Ready3D");
            return;
        }

        AssetDetailsText.Text =
            $"{LocalizationManager.GetText("AssetInfoLabel")}\n\n{LocalizationManager.GetText("NameLabel")}: {asset.Name}\n{LocalizationManager.GetText("ClassLabel")}: {asset.Kind}\n\n" +
            LocalizationManager.GetText("UnsupportedAsset");
        ViewerStatusText.Text = LocalizationManager.GetText("NoDedicatedPreview");
    }

    private async void PreviewMesh_Click(object sender, RoutedEventArgs e)
    {
        if (AssetList.SelectedItem is not AssetViewerItem asset || asset.Category != "StaticMesh")
            return;

        PreviewMeshButton.IsEnabled = false;
        ViewerStatusText.Text = LocalizationManager.GetText("Preparing3D") + asset.Name + "...";
        try
        {
            var preview = await Task.Run(() =>
                _archiveService.ExportStaticMeshPreviewAsync(_virtualPath, asset.Name));
            if (preview is null || string.IsNullOrWhiteSpace(preview.ModelPath) ||
                !File.Exists(preview.ModelPath))
                throw new InvalidOperationException(LocalizationManager.GetText("GlbPreviewError"));

            var window = new MeshPreviewWindow(preview, asset.Name, _virtualPath, _archiveService)
            {
                Owner = this
            };
            window.ShowDialog();
            ViewerStatusText.Text = LocalizationManager.GetText("Closed3D") + asset.Name + ".";
        }
        catch (Exception ex)
        {
            ViewerStatusText.Text = LocalizationManager.GetText("PreviewFailed") + ex.Message;
            MessageBox.Show(this,
                $"{LocalizationManager.GetText("CouldNotOpen3D")}{asset.Name}.\n\n{ex.Message}",
                LocalizationManager.GetText("AssetViewerTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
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
