using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using CUE4Parse.UE4.Versions;
using Microsoft.Win32;
using Unbinder.Models;
using Unbinder.Services;

namespace Unbinder;

public partial class MainWindow : Window
{
    private readonly UnrealArchiveService _archiveService = new();
    private readonly ObservableCollection<AssetFileEntry> _visibleFiles = new();
    private IReadOnlyList<AssetFileEntry> _allFiles = Array.Empty<AssetFileEntry>();

    public MainWindow()
    {
        InitializeComponent();
        FilesGrid.ItemsSource = _visibleFiles;
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select the Unreal Engine game directory",
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == true)
        {
            GameDirectoryText.Text = dialog.FolderName;
            StatusText.Text = "Directory selected. Choose the matching Unreal Engine version and scan.";
        }
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        var directory = GameDirectoryText.Text;
        if (string.IsNullOrWhiteSpace(directory) || !System.IO.Directory.Exists(directory))
        {
            MessageBox.Show(this, "Select a valid game directory first.", "Unbinder", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (EngineVersionCombo.SelectedItem is not ComboBoxItem selected ||
            selected.Tag is not string versionName ||
            !Enum.TryParse<EGame>(versionName, out var engineVersion))
        {
            MessageBox.Show(this, "Choose a supported Unreal Engine version.", "Unbinder", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetBusy(true, "Initializing CUE4Parse and scanning supported archives...");
        try
        {
            var files = await Task.Run(() => _archiveService.Initialize(directory, engineVersion));
            _allFiles = files;
            ApplyFilter();
            ArchiveSummary.Text = $"Directory: {directory}\nEngine profile: {selected.Content}\nIndexed paths: {files.Count:N0}";
            StatusText.Text = $"Scan complete. CUE4Parse exposed {files.Count:N0} virtual file paths.";
        }
        catch (Exception ex)
        {
            _allFiles = Array.Empty<AssetFileEntry>();
            _visibleFiles.Clear();
            ArchiveSummary.Text = "Scan failed. See the error for details.";
            StatusText.Text = "Archive scan failed.";
            MessageBox.Show(this,
                $"CUE4Parse could not initialize this directory. Check the game version, archive support, and any required authorized encryption configuration.\n\nDetails:\n{ex.Message}",
                "Unbinder - Scan error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false, StatusText.Text);
        }
    }

    private async void FilesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FilesGrid.SelectedItem is not AssetFileEntry selected)
            return;

        if (selected.Extension is not ("UASSET" or "UMAP"))
        {
            PackageDetailsText.Text = $"{selected.VirtualPath}\n\nThis entry is not an Unreal package. Select a .uasset or .umap file to inspect exports.";
            return;
        }

        PackageDetailsText.Text = $"Loading package: {selected.Name}...";
        try
        {
            var result = await Task.Run(() => _archiveService.InspectPackage(selected.VirtualPath));
            var exportText = result.Exports.Count == 0
                ? "No exports were found."
                : string.Join(Environment.NewLine, result.Exports.Take(150));
            var moreText = result.Exports.Count > 150
                ? $"{Environment.NewLine}... and {result.Exports.Count - 150:N0} more exports."
                : string.Empty;

            PackageDetailsText.Text =
                $"PACKAGE: {result.PackageName}\n" +
                $"ARCHIVE: {result.ArchiveName ?? "Loose file / unknown"}\n" +
                $"DESERIALIZABLE: {(result.CanDeserialize ? "Yes" : "No")}\n" +
                $"ASSET TYPES: {string.Join(", ", result.AssetKinds)}\n" +
                $"EXPORTS: {result.Exports.Count:N0}\n\n" +
                exportText + moreText;
        }
        catch (Exception ex)
        {
            PackageDetailsText.Text = $"Could not inspect {selected.Name}.\n{ex.Message}";
        }
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void ApplyFilter()
    {
        var query = SearchTextBox?.Text?.Trim();
        var results = string.IsNullOrEmpty(query)
            ? _allFiles
            : _allFiles.Where(file => file.VirtualPath.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();

        _visibleFiles.Clear();
        foreach (var file in results.Take(100_000))
            _visibleFiles.Add(file);

        FileCountText.Text = string.IsNullOrEmpty(query)
            ? $"{_allFiles.Count:N0} files"
            : $"{results.Count:N0} matches";
    }

    private void SetBusy(bool busy, string message)
    {
        ScanProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        ScanProgress.IsIndeterminate = busy;
        StatusText.Text = message;
        IsEnabled = !busy;
    }

    protected override void OnClosed(EventArgs e)
    {
        _archiveService.Dispose();
        base.OnClosed(e);
    }
}
