using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CUE4Parse.UE4.Versions;
using Unbinder.Models;
using Unbinder.Services;

namespace Unbinder;

public partial class MainWindow : Window
{
    private readonly UnrealArchiveService _archiveService = new();
    private readonly ObservableCollection<AssetFileEntry> _visibleFiles = new();
    private readonly List<GameProfile> _profiles = new();
    private readonly List<EngineOption> _engineOptions = new()
    {
        new("UE 5.6", EGame.GAME_UE5_6), new("UE 5.5", EGame.GAME_UE5_5),
        new("UE 5.4", EGame.GAME_UE5_4), new("UE 5.3", EGame.GAME_UE5_3),
        new("UE 5.2", EGame.GAME_UE5_2), new("UE 5.1", EGame.GAME_UE5_1),
        new("UE 5.0", EGame.GAME_UE5_0), new("UE 4.27", EGame.GAME_UE4_27),
        new("UE 4.26", EGame.GAME_UE4_26), new("UE 4.25", EGame.GAME_UE4_25)
    };
    private string? _gameDirectory;
    private string? _mappingFilePath;
    private IReadOnlyList<AssetFileEntry> _allFiles = Array.Empty<AssetFileEntry>();
    private string ProfileFilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Unbinder", "profiles.json");

    public MainWindow()
    {
        InitializeComponent();
        EngineVersionCombo.ItemsSource = _engineOptions;
        EngineVersionCombo.ItemTemplate = new FuncDataTemplate<EngineOption>((option, _) => new TextBlock { Text = option.Name });
        EngineVersionCombo.SelectedItem = _engineOptions[8];
        FilesList.ItemsSource = _visibleFiles;
        ProfilesCombo.ItemsSource = _profiles;
        LoadProfiles();
        Closed += (_, _) => _archiveService.Dispose();
    }

    private void Home_Click(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = "Home — choose a game directory to begin exploring Unreal archives.";
    }

    private void DemoMode_Click(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = "Demo Mode is queued for the next UI feature integration; archive browsing remains available here.";
    }

    private async void Themes_Click(object? sender, RoutedEventArgs e)
    {
        var window = new ThemeSettingsWindow(this);
        await window.ShowDialog(this);
    }

    private async void Browse_Click(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose Unreal game directory", AllowMultiple = false });
        if (folders.Count == 0) return;
        _gameDirectory = folders[0].TryGetLocalPath();
        GameDirectoryText.Text = _gameDirectory ?? string.Empty;
        StatusText.Text = _gameDirectory is null ? "The selected folder could not be resolved to a local path." : "Directory selected. Choose the engine version, then scan.";
    }

    private async void BrowseMappings_Click(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose Unreal property mappings",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("Unreal mapping files") { Patterns = new[] { "*.usmap" } } }
        });
        if (files.Count == 0) return;
        _mappingFilePath = files[0].TryGetLocalPath();
        MappingFileText.Text = _mappingFilePath ?? "Selected file is not a local path";
    }

    private async void Scan_Click(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_gameDirectory)) { StatusText.Text = "Choose a game directory first."; return; }
        if (EngineVersionCombo.SelectedItem is not EngineOption engine) { StatusText.Text = "Choose an Unreal Engine version."; return; }
        SetBusy(true, "Scanning archives and building the virtual file index…");
        try
        {
            _allFiles = await Task.Run(() => _archiveService.Initialize(_gameDirectory, engine.Version, _mappingFilePath));
            RefreshFileList();
            ArchiveSummary.Text = $"{_allFiles.Count:N0} virtual files indexed.";
            EncryptionSummaryText.Text = _archiveService.EncryptionSummary;
            StatusText.Text = $"Scan complete. {_allFiles.Count:N0} files indexed.";
        }
        catch (Exception ex) { StatusText.Text = $"Scan failed: {ex.Message}"; ArchiveSummary.Text = "The selected directory could not be scanned."; }
        finally { SetBusy(false); }
    }

    private async void OpenAsset_Click(object? sender, RoutedEventArgs e) => await InspectSelectedAssetAsync();
    private async void FilesList_DoubleTapped(object? sender, RoutedEventArgs e) => await InspectSelectedAssetAsync();

    private async Task InspectSelectedAssetAsync()
    {
        if (FilesList.SelectedItem is not AssetFileEntry asset || (asset.Extension != "UASSET" && asset.Extension != "UMAP")) return;
        SetBusy(true, $"Inspecting {asset.Name}…");
        try
        {
            var result = await Task.Run(() => _archiveService.InspectPackage(asset.VirtualPath));
            PackageDetailsText.Text =
                $"Package: {result.PackageName}\nArchive: {result.ArchiveName ?? "Not available"}\n" +
                $"Can deserialize: {(result.CanDeserialize ? "Yes" : "No")}\n" +
                $"Asset kinds: {string.Join(", ", result.AssetKinds)}\nExports: {result.Exports.Count:N0}\n" +
                $"Textures: {result.TextureCount:N0}\nStatic meshes: {result.StaticMeshCount:N0}\n\n{result.InspectionNote}";
            StatusText.Text = $"Inspection finished: {asset.Name}";
        }
        catch (Exception ex) { PackageDetailsText.Text = $"Inspection failed\n{ex}"; StatusText.Text = $"Could not inspect {asset.Name}."; }
        finally { SetBusy(false); }
    }

    private void SearchTextBox_TextChanged(object? sender, TextChangedEventArgs e) => RefreshFileList();
    private void CategoryFilterCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e) => RefreshFileList();

    private void FilesList_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        OpenAssetButton.IsEnabled = FilesList.SelectedItem is AssetFileEntry asset && (asset.Extension == "UASSET" || asset.Extension == "UMAP");
    }

    private void RefreshFileList()
    {
        var query = SearchTextBox?.Text?.Trim() ?? string.Empty;
        var category = (CategoryFilterCombo?.SelectedItem as ComboBoxItem)?.Content?.ToString();
        var filtered = _allFiles.Where(file =>
            (query.Length == 0 || file.VirtualPath.Contains(query, StringComparison.OrdinalIgnoreCase)) &&
            (category is null || category == "All file types" || category switch
            {
                "Packages" => file.Category == "Package", "Export data" => file.Category == "Export data",
                "Bulk data" => file.Category == "Bulk data", "Containers" => file.Category == "Container",
                "Other" => file.Category == "Other", _ => true
            })).ToArray();
        _visibleFiles.Clear();
        foreach (var file in filtered) _visibleFiles.Add(file);
        if (FileCountText is not null) FileCountText.Text = $"{filtered.Length:N0} / {_allFiles.Count:N0} files";
    }

    private void SaveProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_gameDirectory) || EngineVersionCombo.SelectedItem is not EngineOption engine)
        { StatusText.Text = "Choose a game directory and engine version before saving a profile."; return; }
        var name = ProfileNameText.Text?.Trim();
        if (string.IsNullOrWhiteSpace(name)) { StatusText.Text = "Enter a name for this game profile."; return; }
        var profile = new GameProfile(name, _gameDirectory, engine.Version.ToString(), _mappingFilePath);
        var existing = _profiles.FindIndex(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0) _profiles[existing] = profile; else _profiles.Add(profile);
        WriteProfiles();
        ProfilesCombo.ItemsSource = null; ProfilesCombo.ItemsSource = _profiles; ProfilesCombo.SelectedItem = profile;
        StatusText.Text = $"Saved profile: {name}";
    }

    private void DeleteProfile_Click(object? sender, RoutedEventArgs e)
    {
        if (ProfilesCombo.SelectedItem is not GameProfile profile) return;
        _profiles.Remove(profile); WriteProfiles();
        ProfilesCombo.ItemsSource = null; ProfilesCombo.ItemsSource = _profiles;
        StatusText.Text = $"Deleted profile: {profile.Name}";
    }

    private void LoadProfiles()
    {
        try
        {
            if (!File.Exists(ProfileFilePath)) return;

            var savedProfiles = JsonSerializer.Deserialize<List<GameProfile?>>(File.ReadAllText(ProfileFilePath));
            if (savedProfiles is null) return;

            foreach (var profile in savedProfiles)
            {
                if (profile is not null &&
                    !string.IsNullOrWhiteSpace(profile.Name) &&
                    !string.IsNullOrWhiteSpace(profile.GameDirectory) &&
                    !string.IsNullOrWhiteSpace(profile.EngineVersion))
                {
                    _profiles.Add(profile);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException) { StatusText.Text = $"Could not load saved profiles: {ex.Message}"; }
    }

    private void WriteProfiles()
    {
        var directory = Path.GetDirectoryName(ProfileFilePath)!;
        Directory.CreateDirectory(directory);
        var temp = ProfileFilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(_profiles, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, ProfileFilePath, overwrite: true);
    }

    private void ProfilesCombo_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ProfilesCombo.SelectedItem is not GameProfile profile) return;
        _gameDirectory = profile.GameDirectory; _mappingFilePath = profile.MappingFilePath;
        GameDirectoryText.Text = profile.GameDirectory;
        MappingFileText.Text = profile.MappingFilePath ?? "No mapping file selected";
        var engine = _engineOptions.FirstOrDefault(item => string.Equals(item.Version.ToString(), profile.EngineVersion, StringComparison.OrdinalIgnoreCase));
        if (engine is not null) EngineVersionCombo.SelectedItem = engine;
        ProfileNameText.Text = profile.Name;
        StatusText.Text = $"Loaded profile: {profile.Name}. Scan to rebuild the file index.";
    }

    private void SetBusy(bool busy, string? message = null)
    {
        BrowseButton.IsEnabled = !busy; ScanButton.IsEnabled = !busy;
        BrowseMappingsButton.IsEnabled = !busy;
        OpenAssetButton.IsEnabled = !busy && FilesList.SelectedItem is AssetFileEntry;
        if (message is not null) StatusText.Text = message;
    }

    private sealed record EngineOption(string Name, EGame Version);
}
