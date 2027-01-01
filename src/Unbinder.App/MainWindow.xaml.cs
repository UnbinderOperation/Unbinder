using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CUE4Parse.UE4.Versions;
using Microsoft.Win32;
using Unbinder.Models;
using Unbinder.Services;

namespace Unbinder;

public partial class MainWindow : Window
{
    private readonly UnrealArchiveService _archiveService = new();
    private readonly ObservableCollection<AssetFileEntry> _visibleFiles = new();
    private readonly ObservableCollection<AssetFileEntry> _catalogVisibleFiles = new();
    private IReadOnlyList<AssetFileEntry> _allFiles = Array.Empty<AssetFileEntry>();
    private PackageInspectionResult? _lastInspection;
    private int _inspectionRequestId;
    private int _previewRequestId;
    private bool _openWhenInspectionCompletes;
    private bool _inspectionInProgress;
    private bool _isClosing;
    private readonly Dictionary<string, TimeSpan> _knownOperationDurations = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _operationTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private Stopwatch? _operationStopwatch;
    private string? _operationKey;
    private string? _operationLabel;
    private string? _mappingFilePath;
    private readonly GameProfileStore _profileStore = new();
    private readonly RecentProjectStore _recentProjectStore = new();
    private SupabaseAuthResult? _authSession;
    private string _creatorName;
    private bool _accessChosen;

    public MainWindow(
        SupabaseAuthResult? authSession = null,
        string creatorName = "Guest",
        bool accessChosen = false)
    {
        _authSession = authSession;
        _creatorName = string.IsNullOrWhiteSpace(creatorName) ? "Guest" : creatorName;
        _accessChosen = accessChosen;

        LocalizationManager.Initialize(Application.Current.Resources);
        InitializeComponent();
        LanguageCombo.SelectedValue = LocalizationManager.CurrentLanguage;
        FilesGrid.ItemsSource = _visibleFiles;
        CatalogFilesGrid.ItemsSource = _catalogVisibleFiles;
        var mappingSettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unbinder", "mapping.txt");
        if (File.Exists(mappingSettingsPath))
        {
            try
            {
                var savedMappingPath = File.ReadAllText(mappingSettingsPath).Trim();
                if (!string.IsNullOrWhiteSpace(savedMappingPath))
                {
                    _mappingFilePath = savedMappingPath;
                    MappingFileText.Text = savedMappingPath;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        CompatibilityProfileCombo.ItemsSource = UnrealCompatibilityProfileCatalog.All;
        CompatibilityProfileCombo.SelectedValue = UnrealCompatibilityProfileCatalog.GenericId;
        ProfilesCombo.ItemsSource = _profileStore.LoadProfiles();
        RefreshRecentProjects();
        ThemeManager.TryApply(ThemeManager.Load(), out _);
        _operationTimer.Tick += (_, _) => UpdateOperationStatus();
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // SelectedValue is resolved through SelectedValuePath="Tag" in MainWindow.xaml.
        // Read it directly instead of relying on the selected container being a ComboBoxItem.
        if (LanguageCombo.SelectedValue is string code &&
            !string.Equals(code, LocalizationManager.CurrentLanguage, StringComparison.Ordinal))
        {
            LocalizationManager.SetLanguage(code);
        }
    }

    private void BrowseMappings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select an Unreal Engine property mapping file",
            Filter = "Unreal mappings (*.usmap)|*.usmap|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) != true)
            return;

        _mappingFilePath = dialog.FileName;
        MappingFileText.Text = _mappingFilePath;
        try
        {
            var settingsDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unbinder");
            Directory.CreateDirectory(settingsDirectory);
            File.WriteAllText(Path.Combine(settingsDirectory, "mapping.txt"), _mappingFilePath);
            StatusText.Text = "Property mapping selected and saved for future scans.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"Mapping selected, but its setting could not be saved: {ex.Message}";
        }
    }

    private void NavigateHome_Click(object sender, RoutedEventArgs e)
    {
        HomeContent.Visibility = Visibility.Visible;
        CatalogPage.Visibility = Visibility.Collapsed;
        SettingsPage.Visibility = Visibility.Collapsed;
    }

    private void NavigateCatalog_Click(object sender, RoutedEventArgs e)
    {
        HomeContent.Visibility = Visibility.Collapsed;
        CatalogPage.Visibility = Visibility.Visible;
        SettingsPage.Visibility = Visibility.Collapsed;
        ApplyCatalogFilter();
    }

    private void NavigateCommunityCatalog_Click(object sender, RoutedEventArgs e)
    {
        if (!_accessChosen)
        {
            var access = new CommunityAccessWindow { Owner = this };
            if (access.ShowDialog() != true)
                return;

            _authSession = access.AuthSession;
            _creatorName = access.CreatorName;
            _accessChosen = true;
        }

        var window = new CommunityCatalogWindow(_authSession, _creatorName) { Owner = this };
        window.ShowDialog();
    }

    private void NavigateSettings_Click(object sender, RoutedEventArgs e)
    {
        HomeContent.Visibility = Visibility.Collapsed;
        CatalogPage.Visibility = Visibility.Collapsed;
        SettingsPage.Visibility = Visibility.Visible;
    }

    private void Themes_Click(object sender, RoutedEventArgs e)
    {
        var window = new ThemeSettingsWindow { Owner = this };
        window.ShowDialog();
    }

    private async void CheckForUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatusText.Text = "Checking GitHub for updates...";
        try
        {
            using var client = new System.Net.Http.HttpClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Unbinder-Desktop");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            using var response = await client.GetAsync("https://api.github.com/repos/UnbinderOperation/Unbinder/releases/latest");
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                UpdateStatusText.Text = "No published release is available yet.";
                MessageBox.Show(this, "There are no published Unbinder releases yet.", "Unbinder updates",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            response.EnsureSuccessStatusCode();
            using var document = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;
            var tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() : null;
            var releaseName = root.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
            var releaseUrl = root.TryGetProperty("html_url", out var urlElement) ? urlElement.GetString() : null;
            if (string.IsNullOrWhiteSpace(tag) || string.IsNullOrWhiteSpace(releaseUrl))
                throw new InvalidOperationException("GitHub returned incomplete release information.");

            var currentVersion = typeof(MainWindow).Assembly.GetName().Version ?? new Version(0, 0);
            var latestText = tag.TrimStart('v', 'V');
            var isNewer = Version.TryParse(latestText, out var latestVersion) && latestVersion > currentVersion;
            if (isNewer)
            {
                UpdateStatusText.Text = $"Update available: {tag}";
                var result = MessageBox.Show(this,
                    $"A newer version of Unbinder is available: {releaseName ?? tag} ({tag}).\n\nYou are using {currentVersion}. Open the release page?",
                    "Unbinder update available", MessageBoxButton.YesNo, MessageBoxImage.Information);
                if (result == MessageBoxResult.Yes)
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(releaseUrl) { UseShellExecute = true });
            }
            else
            {
                UpdateStatusText.Text = $"You are up to date ({currentVersion}).";
                MessageBox.Show(this, $"You are using the latest published version ({tag}).",
                    "Unbinder is up to date", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or System.Threading.Tasks.TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            UpdateStatusText.Text = "Could not check for updates. Check your internet connection and try again.";
            MessageBox.Show(this, $"Could not check for updates.\n\n{ex.Message}",
                "Unbinder update check", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private void ProfilesCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProfilesCombo.SelectedItem is GameProfile profile)
            ProfileNameText.Text = profile.Name;
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        var name = ProfileNameText.Text.Trim();
        var directory = GameDirectoryText.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory) ||
            EngineVersionCombo.SelectedItem is not ComboBoxItem engineItem || engineItem.Tag is not string engineTag)
        {
            MessageBox.Show(this, "Enter a profile name, choose a valid game directory, and select the Unreal Engine version first.", "Unbinder - Game profile", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var compatibilityProfileId = CompatibilityProfileCombo.SelectedValue as string ?? UnrealCompatibilityProfileCatalog.GenericId;
        if (!UnrealCompatibilityProfileCatalog.RequiresEngineVersion(compatibilityProfileId, engineTag))
        {
            MessageBox.Show(this, "The selected compatibility profile requires UE 4.26. Change the engine version before saving.", "Unbinder - Compatibility profile", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var profile = new GameProfile(name, directory, engineTag, _mappingFilePath, compatibilityProfileId);
        try
        {
            var profiles = _profileStore.SaveProfile(profile);
            ProfilesCombo.ItemsSource = profiles;
            ProfilesCombo.SelectedItem = profiles.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            StatusText.Text = $"Saved game profile '{name}'. It stores the game path and settings, not a duplicate copy of the game files.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            MessageBox.Show(this, $"Could not save game profile.\n{ex.Message}", "Unbinder - Profile error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LoadProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfilesCombo.SelectedItem is not GameProfile profile)
            return;
        GameDirectoryText.Text = profile.GameDirectory;
        _mappingFilePath = profile.MappingFilePath;
        MappingFileText.Text = string.IsNullOrWhiteSpace(_mappingFilePath) ? "No mapping file selected" : _mappingFilePath;
        CompatibilityProfileCombo.SelectedValue = string.IsNullOrWhiteSpace(profile.CompatibilityProfileId)
            ? UnrealCompatibilityProfileCatalog.GenericId
            : profile.CompatibilityProfileId;
        for (var index = 0; index < EngineVersionCombo.Items.Count; index++)
        {
            if (EngineVersionCombo.Items[index] is ComboBoxItem item && string.Equals(item.Tag?.ToString(), profile.EngineVersion, StringComparison.OrdinalIgnoreCase))
            {
                EngineVersionCombo.SelectedIndex = index;
                break;
            }
        }
        StatusText.Text = $"Loaded profile '{profile.Name}'. Review its directory/version, then scan.";
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfilesCombo.SelectedItem is not GameProfile profile)
            return;
        if (MessageBox.Show(this, $"Delete profile '{profile.Name}'? This will not delete any game files.", "Unbinder - Delete profile", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        ProfilesCombo.ItemsSource = _profileStore.DeleteProfile(profile.Name);
        ProfileNameText.Clear();
        StatusText.Text = $"Deleted profile '{profile.Name}'. Game files were not touched.";
    }

    private void TryDemo_Click(object sender, RoutedEventArgs e)
    {
        var demo = new DemoModeWindow { Owner = this };
        demo.ShowDialog();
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

    private void RefreshRecentProjects()
    {
        var projects = _recentProjectStore.Load();
        RecentProjectsList.ItemsSource = projects;
        RecentProjectsEmptyText.Visibility = projects.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RecentProjectsList.Visibility = projects.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        OpenRecentButton.IsEnabled = false;
    }

    private void RecentProjectsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        OpenRecentButton.IsEnabled = RecentProjectsList.SelectedItem is RecentProject;
    }

    private void OpenRecentProject_Click(object sender, RoutedEventArgs e)
    {
        if (RecentProjectsList.SelectedItem is not RecentProject project)
            return;

        if (!Directory.Exists(project.GameDirectory))
        {
            MessageBox.Show(this,
                "This game directory no longer exists. Browse for the correct directory and scan it again.",
                "Unbinder - Recent project unavailable",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        GameDirectoryText.Text = project.GameDirectory;
        _mappingFilePath = project.MappingFilePath;
        MappingFileText.Text = string.IsNullOrWhiteSpace(_mappingFilePath)
            ? "No mapping file selected"
            : _mappingFilePath;

        var versionFound = false;
        for (var index = 0; index < EngineVersionCombo.Items.Count; index++)
        {
            if (EngineVersionCombo.Items[index] is ComboBoxItem item &&
                string.Equals(item.Tag?.ToString(), project.EngineVersion, StringComparison.OrdinalIgnoreCase))
            {
                EngineVersionCombo.SelectedIndex = index;
                versionFound = true;
                break;
            }
        }

        if (!versionFound)
        {
            MessageBox.Show(this,
                "The Unreal Engine version saved for this recent project is no longer available.",
                "Unbinder - Recent project unavailable",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        Scan_Click(sender, e);
    }

    private void RecentProjectsList_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (RecentProjectsList.SelectedItem is RecentProject)
            OpenRecentProject_Click(sender, e);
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

        var compatibilityProfileId = CompatibilityProfileCombo.SelectedValue as string ?? UnrealCompatibilityProfileCatalog.GenericId;
        var compatibilityProfile = UnrealCompatibilityProfileCatalog.Get(compatibilityProfileId);
        if (!UnrealCompatibilityProfileCatalog.RequiresEngineVersion(compatibilityProfileId, versionName))
        {
            MessageBox.Show(this, $"The {compatibilityProfile.Name} profile requires UE 4.26. Select UE 4.26 before scanning.", "Unbinder - Compatibility profile", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!string.IsNullOrWhiteSpace(_mappingFilePath) &&
            (!File.Exists(_mappingFilePath) || !string.Equals(Path.GetExtension(_mappingFilePath), ".usmap", StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "The selected mapping file is missing or is not a .usmap file. Select a valid mapping or clear the mapping selection.", "Unbinder - Mapping file", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetBusy(true, $"Initializing {compatibilityProfile.Name} compatibility profile and scanning archives...");
        var operationKey = $"scan:{directory}";
        StartOperationTimer(operationKey, "Scanning archives");
        try
        {
            var files = await Task.Run(() => _archiveService.Initialize(directory, engineVersion, _mappingFilePath, compatibilityProfileId));
            if (_isClosing) return;
            _allFiles = files;
            ApplyFilter();
            ApplyCatalogFilter();
            ArchiveSummary.Text = $"Directory: {directory}\nCompatibility profile: {compatibilityProfile.Name}\nEngine profile: {selected.Content}\nIndexed paths: {files.Count:N0}\n{_archiveService.MappingSummary}";
            EncryptionSummaryText.Text = _archiveService.EncryptionSummary;
            StatusText.Text = $"Scan complete. CUE4Parse exposed {files.Count:N0} virtual file paths.";
            try
            {
                _recentProjectStore.Add(directory, versionName, _mappingFilePath);
                RefreshRecentProjects();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
            {
                Debug.WriteLine($"Could not save recent project: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            if (_isClosing) return;
            _allFiles = Array.Empty<AssetFileEntry>();
            _visibleFiles.Clear();
            ApplyCatalogFilter();
            ArchiveSummary.Text = "Scan failed. See the error for details.";
            EncryptionSummaryText.Text = "Encryption status unavailable because archive scanning failed.";
            StatusText.Text = "Archive scan failed.";
            MessageBox.Show(this,
                $"CUE4Parse could not initialize this directory. Check the game version, archive support, and any required authorized encryption configuration.\n\nDetails:\n{ex.Message}",
                "Unbinder - Scan error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            if (!_isClosing)
            {
                var finalStatus = StatusText.Text;
                StopOperationTimer(operationKey, $"{finalStatus} Total time: {FormatDuration(_operationStopwatch?.Elapsed ?? TimeSpan.Zero)}.");
                SetBusy(false, StatusText.Text);
            }
        }
    }

    private async void FilesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var requestId = ++_inspectionRequestId;
        _openWhenInspectionCompletes = false;
        _inspectionInProgress = false;
        ++_previewRequestId;
        _lastInspection = null;
        if (FilesGrid.SelectedItem is not AssetFileEntry selected)
        {
            OpenAssetButton.IsEnabled = false;
            SaveExportsButton.IsEnabled = false;
            ExportTexturesButton.IsEnabled = false;
            PreviewMeshButton.IsEnabled = false;
            StaticMeshSelectorCombo.ItemsSource = null;
            StaticMeshSelectorCombo.IsEnabled = false;
            TexturePreviewImage.Source = null;
            TextureSelectorCombo.ItemsSource = null;
            TextureSelectorCombo.IsEnabled = false;
            TexturePreviewStatus.Text = "Select a package containing textures to preview.";
            return;
        }

        if (selected.Extension is not ("UASSET" or "UMAP"))
        {
            _lastInspection = null;
            _inspectionInProgress = false;
            OpenAssetButton.IsEnabled = false;
            SaveExportsButton.IsEnabled = false;
            ExportTexturesButton.IsEnabled = false;
            PreviewMeshButton.IsEnabled = false;
            StaticMeshSelectorCombo.ItemsSource = null;
            StaticMeshSelectorCombo.IsEnabled = false;
            TexturePreviewImage.Source = null;
            TextureSelectorCombo.ItemsSource = null;
            TextureSelectorCombo.IsEnabled = false;
            TexturePreviewStatus.Text = "This entry is not an Unreal package.";
            PackageDetailsText.Text = $"{selected.VirtualPath}\n\nThis entry is not an Unreal package. Select a .uasset or .umap file to inspect exports.";
            return;
        }

        _inspectionInProgress = true;
        OpenAssetButton.IsEnabled = true;
        var operationKey = $"inspect:{selected.VirtualPath}";
        StartOperationTimer(operationKey, $"Inspecting {selected.Name}");
        SaveExportsButton.IsEnabled = false;
        ExportTexturesButton.IsEnabled = false;
        PreviewMeshButton.IsEnabled = false;
        StaticMeshSelectorCombo.ItemsSource = null;
        StaticMeshSelectorCombo.IsEnabled = false;
        TexturePreviewImage.Source = null;
        TextureSelectorCombo.ItemsSource = null;
        TextureSelectorCombo.IsEnabled = false;
        TexturePreviewStatus.Text = "Loading package textures...";
        PackageDetailsText.Text = $"Loading package: {selected.Name}...";
        try
        {
            var result = await Task.Run(() => _archiveService.InspectPackage(selected.VirtualPath));
            if (requestId != _inspectionRequestId || FilesGrid.SelectedItem is not AssetFileEntry current || current.VirtualPath != selected.VirtualPath) return;
            _lastInspection = result;
            _inspectionInProgress = false;
            OpenAssetButton.IsEnabled = true;
            SaveExportsButton.IsEnabled = true;
            ExportTexturesButton.IsEnabled = result.TextureCount > 0;
            StaticMeshSelectorCombo.ItemsSource = result.StaticMeshNames;
            StaticMeshSelectorCombo.SelectedIndex = result.StaticMeshCount > 0 ? 0 : -1;
            StaticMeshSelectorCombo.IsEnabled = result.StaticMeshCount > 0;
            PreviewMeshButton.IsEnabled = result.StaticMeshCount > 0;
            if (result.TextureCount > 0)
            {
                TextureSelectorCombo.ItemsSource = result.TextureNames;
                TextureSelectorCombo.SelectedIndex = 0;
                TextureSelectorCombo.IsEnabled = true;
                TexturePreviewStatus.Text = $"{result.TextureCount:N0} texture(s) found. Choose one to preview.";
            }
            else
            {
                TextureSelectorCombo.ItemsSource = null;
                TextureSelectorCombo.IsEnabled = false;
                TexturePreviewStatus.Text = "No texture exports found in this package.";
            }
            var exportText = result.Exports.Count == 0
                ? (string.IsNullOrWhiteSpace(result.InspectionNote)
                    ? "No exports were found."
                    : "Header-only inspection completed; export details are unavailable.")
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
                exportText + moreText +
                (string.IsNullOrWhiteSpace(result.InspectionNote)
                    ? string.Empty
                    : $"\n\nINSPECTION NOTE:\n{result.InspectionNote}");

            if (_openWhenInspectionCompletes)
            {
                _openWhenInspectionCompletes = false;
                OpenSelectedAsset();
            }
        }
        catch (Exception ex)
        {
            if (requestId != _inspectionRequestId ||
                FilesGrid.SelectedItem is not AssetFileEntry current ||
                current.VirtualPath != selected.VirtualPath)
                return;

            _lastInspection = null;
            OpenAssetButton.IsEnabled = false;
            SaveExportsButton.IsEnabled = false;
            ExportTexturesButton.IsEnabled = false;
            PreviewMeshButton.IsEnabled = false;
            StaticMeshSelectorCombo.ItemsSource = null;
            StaticMeshSelectorCombo.IsEnabled = false;
            TexturePreviewImage.Source = null;
            TextureSelectorCombo.ItemsSource = null;
            TextureSelectorCombo.IsEnabled = false;
            TexturePreviewStatus.Text = "Preview unavailable for this package.";
            PackageDetailsText.Text = $"Could not inspect {selected.Name}.\n{ex}";
        }
        finally
        {
            if (requestId == _inspectionRequestId)
            {
                _inspectionInProgress = false;
                var finalStatus = _lastInspection is null
                    ? $"Inspection failed for {selected.Name}."
                    : string.IsNullOrWhiteSpace(_lastInspection.InspectionNote)
                        ? $"Inspection completed for {selected.Name}."
                        : $"Header inspection completed for {selected.Name}; details limited by missing mappings.";
                StopOperationTimer(operationKey, $"{finalStatus} Total time: {FormatDuration(_operationStopwatch?.Elapsed ?? TimeSpan.Zero)}.");
            }
        }
    }


    private void OpenAsset_Click(object sender, RoutedEventArgs e)
    {
        OpenSelectedAsset();
    }

    private void FilesGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (FilesGrid.SelectedItem is AssetFileEntry selected &&
            (selected.Extension is "UASSET" or "UMAP") &&
            _lastInspection is null && _inspectionInProgress)
        {
            _openWhenInspectionCompletes = true;
            StatusText.Text = $"Opening {selected.Name} when package inspection finishes...";
            return;
        }

        OpenSelectedAsset();
    }

    private void OpenSelectedAsset()
    {
        if (FilesGrid.SelectedItem is not AssetFileEntry selected)
            return;

        if (selected.Extension is not ("UASSET" or "UMAP"))
        {
            MessageBox.Show(this,
                "This file is part of an Unreal archive or package data set, but it is not itself a previewable .uasset/.umap package. Select a package to inspect its exports.",
                "Unbinder - Asset Viewer", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_lastInspection is null)
        {
            if (_inspectionInProgress)
            {
                _openWhenInspectionCompletes = true;
                StatusText.Text = $"Opening {selected.Name} when package inspection finishes...";
            }
            else
            {
                MessageBox.Show(this,
                    "This package could not be inspected, so the Asset Viewer cannot open it yet. Check the package details for the inspection error.",
                    "Unbinder - Inspection unavailable", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return;
        }

        var viewer = new AssetViewerWindow(selected.VirtualPath, _lastInspection, _archiveService)
        {
            Owner = this
        };
        viewer.ShowDialog();
    }

    private async void TextureSelectorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (FilesGrid.SelectedItem is not AssetFileEntry selected ||
            TextureSelectorCombo.SelectedItem is not string textureName)
            return;

        var requestId = ++_previewRequestId;
        TexturePreviewImage.Source = null;
        TexturePreviewStatus.Text = $"Decoding {textureName}...";
        try
        {
            var previewPath = await Task.Run(() => _archiveService.PreviewTextureAsync(selected.VirtualPath, textureName));
            if (requestId != _previewRequestId ||
                FilesGrid.SelectedItem is not AssetFileEntry current ||
                current.VirtualPath != selected.VirtualPath ||
                TextureSelectorCombo.SelectedItem is not string currentTexture ||
                currentTexture != textureName)
                return;

            if (previewPath is null)
            {
                TexturePreviewStatus.Text = "CUE4Parse could not produce a PNG preview for this texture.";
                return;
            }

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(previewPath, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            TexturePreviewImage.Source = bitmap;
            TexturePreviewStatus.Text = $"Preview: {textureName}";
        }
        catch (Exception ex)
        {
            if (requestId != _previewRequestId) return;
            TexturePreviewStatus.Text = $"Preview unavailable: {ex.Message}";
        }
    }

    private async void PreviewStaticMesh_Click(object sender, RoutedEventArgs e)
    {
        if (FilesGrid.SelectedItem is not AssetFileEntry selected ||
            _lastInspection is not { StaticMeshCount: > 0 } ||
            StaticMeshSelectorCombo.SelectedItem is not string meshName)
            return;
        SetBusy(true, $"Preparing 3D preview for {meshName}...");
        try
        {
            // Package loading and export setup can be CPU-heavy. Keep that work off
            // the WPF dispatcher so the window remains responsive while preparing a mesh.
            var preview = await Task.Run(() =>
                _archiveService.ExportStaticMeshPreviewAsync(selected.VirtualPath, meshName));
            if (preview is null || string.IsNullOrWhiteSpace(preview.ModelPath) ||
                !File.Exists(preview.ModelPath))
                throw new InvalidOperationException("CUE4Parse did not produce a GLB mesh preview.");

            StatusText.Text = $"Opening 3D preview: {meshName}";
            var previewWindow = new MeshPreviewWindow(
                preview, meshName, selected.VirtualPath, _archiveService) { Owner = this };
            previewWindow.ShowDialog();
            StatusText.Text = $"Closed 3D preview: {meshName}";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Static mesh preview failed.";
            MessageBox.Show(this,
                $"Could not prepare the static mesh preview. Check package compatibility and whether the mesh can be decoded.\n\n{ex.Message}",
                "Unbinder - Mesh preview error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (!_isClosing) SetBusy(false, StatusText.Text);
        }
    }

    private async void ExportTextures_Click(object sender, RoutedEventArgs e)
    {
        if (FilesGrid.SelectedItem is not AssetFileEntry selected || _lastInspection is null || _lastInspection.TextureCount == 0)
            return;

        var dialog = new OpenFolderDialog
        {
            Title = "Choose a folder for decoded PNG textures",
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != true)
            return;

        SetBusy(true, $"Decoding {_lastInspection.TextureCount:N0} texture(s)...");
        try
        {
            var count = await _archiveService.ExportTexturesAsync(selected.VirtualPath, dialog.FolderName);
            StatusText.Text = $"Exported {count:N0} texture(s) as PNG to {dialog.FolderName}";
            MessageBox.Show(this, $"Successfully exported {count:N0} texture(s).\n\n{dialog.FolderName}",
                "Unbinder - Texture export", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Texture export failed.";
            MessageBox.Show(this, $"Could not export textures.\n{ex.Message}", "Unbinder - Texture export error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(false, StatusText.Text);
        }
    }

    private void SaveExports_Click(object sender, RoutedEventArgs e)
    {
        if (_lastInspection is not { } report)
            return;

        var dialog = new SaveFileDialog
        {
            Title = "Export package inspection report",
            FileName = $"{report.PackageName}_report.csv",
            Filter = "CSV report (*.csv)|*.csv|Text report (*.txt)|*.txt",
            DefaultExt = ".csv",
            AddExtension = true
        };

        if (dialog.ShowDialog(this) != true)
            return;

        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        var lines = new List<string>
        {
            "Package,Archive,CanDeserialize,AssetTypes,ExportNameAndType"
        };

        if (report.Exports.Count == 0)
        {
            lines.Add(string.Join(",", Csv(report.PackageName), Csv(report.ArchiveName ?? string.Empty),
                report.CanDeserialize, Csv(string.Join("; ", report.AssetKinds)), Csv("No exports")));
        }
        else
        {
            lines.AddRange(report.Exports.Select(export => string.Join(",",
                Csv(report.PackageName), Csv(report.ArchiveName ?? string.Empty), report.CanDeserialize,
                Csv(string.Join("; ", report.AssetKinds)), Csv(export))));
        }

        try
        {
            if (string.Equals(Path.GetExtension(dialog.FileName), ".txt", StringComparison.OrdinalIgnoreCase))
            {
                var textReport =
                    $"Package: {report.PackageName}{Environment.NewLine}" +
                    $"Archive: {report.ArchiveName ?? "Loose file / unknown"}{Environment.NewLine}" +
                    $"Deserializable: {report.CanDeserialize}{Environment.NewLine}" +
                    $"Asset types: {string.Join(", ", report.AssetKinds)}{Environment.NewLine}" +
                    $"Exports: {report.Exports.Count:N0}{Environment.NewLine}" +
                    $"Inspection note: {report.InspectionNote}{Environment.NewLine}{Environment.NewLine}" +
                    string.Join(Environment.NewLine, report.Exports);
                System.IO.File.WriteAllText(dialog.FileName, textReport, System.Text.Encoding.UTF8);
            }
            else
            {
                System.IO.File.WriteAllLines(dialog.FileName, lines, System.Text.Encoding.UTF8);
            }
            StatusText.Text = $"Exported {report.Exports.Count:N0} package exports to {dialog.FileName}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save the report.\n{ex.Message}", "Unbinder - Export error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SearchTextBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void CategoryFilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsInitialized)
            ApplyFilter();
    }

    private void ApplyFilter()
    {
        var query = SearchTextBox?.Text?.Trim();
        var selectedCategory = (CategoryFilterCombo?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        var category = selectedCategory switch
        {
            "Packages" => "Package",
            "Export data" => "Export data",
            "Bulk data" => "Bulk data",
            "Containers" => "Container",
            "Other" => "Other",
            _ => null
        };

        IEnumerable<AssetFileEntry> filtered = _allFiles;
        if (category is not null)
            filtered = filtered.Where(file => file.Category == category);
        if (!string.IsNullOrWhiteSpace(query))
            filtered = filtered.Where(file => file.VirtualPath.Contains(query, StringComparison.OrdinalIgnoreCase));

        var results = filtered.ToArray();
        _visibleFiles.Clear();
        foreach (var file in results.Take(100_000))
            _visibleFiles.Add(file);

        FileCountText.Text = results.Length == _allFiles.Count
            ? $"{_allFiles.Count:N0} files"
            : $"{results.Length:N0} matches";
    }

    private void CatalogSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyCatalogFilter();

    private void CatalogCategory_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsInitialized)
            ApplyCatalogFilter();
    }

    private void ApplyCatalogFilter()
    {
        var query = CatalogSearchTextBox?.Text?.Trim();
        var category = (CatalogCategoryCombo?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        IEnumerable<AssetFileEntry> filtered = _allFiles;

        if (!string.IsNullOrWhiteSpace(category) && category != "All")
            filtered = filtered.Where(file => file.Category == category);
        if (!string.IsNullOrWhiteSpace(query))
            filtered = filtered.Where(file =>
                file.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                file.VirtualPath.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                file.Extension.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                file.Category.Contains(query, StringComparison.OrdinalIgnoreCase));

        var results = filtered.ToArray();
        _catalogVisibleFiles.Clear();
        foreach (var file in results.Take(100_000))
            _catalogVisibleFiles.Add(file);

        CatalogCountText.Text = _allFiles.Count == 0
            ? LocalizationManager.GetText("CatalogNoIndex")
            : string.IsNullOrWhiteSpace(query) && (string.IsNullOrWhiteSpace(category) || category == "All")
                ? $"{results.Length:N0} {LocalizationManager.GetText("CatalogIndexedFiles")}"
                : $"{results.Length:N0} {LocalizationManager.GetText("CatalogMatches")}";
    }

    private void CatalogFilesGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        OpenCatalogAsset_Click(sender, e);
    }

    private void OpenCatalogAsset_Click(object sender, RoutedEventArgs e)
    {
        if (CatalogFilesGrid.SelectedItem is not AssetFileEntry selected)
            return;

        FilesGrid.SelectedItem = selected;
        if (selected.Extension is not ("UASSET" or "UMAP"))
        {
            OpenSelectedAsset();
            return;
        }

        if (_lastInspection is not null &&
            FilesGrid.SelectedItem is AssetFileEntry current &&
            current.VirtualPath == selected.VirtualPath)
        {
            OpenSelectedAsset();
            return;
        }

        if (_inspectionInProgress)
        {
            _openWhenInspectionCompletes = true;
            StatusText.Text = $"Opening {selected.Name} when package inspection finishes...";
        }
        else
        {
            _openWhenInspectionCompletes = true;
            StatusText.Text = $"Inspecting {selected.Name} from the Asset Catalog...";
        }
    }

    private void StartOperationTimer(string key, string label)
    {
        _operationTimer.Stop();
        _operationKey = key;
        _operationLabel = label;
        _operationStopwatch = Stopwatch.StartNew();
        UpdateOperationStatus();
        _operationTimer.Start();
    }

    private void UpdateOperationStatus()
    {
        if (_operationStopwatch is null || string.IsNullOrWhiteSpace(_operationLabel))
            return;

        var elapsed = _operationStopwatch.Elapsed;
        if (_knownOperationDurations.TryGetValue(_operationKey ?? string.Empty, out var previous) && previous > TimeSpan.Zero)
        {
            var remaining = previous - elapsed;
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            StatusText.Text = $"{_operationLabel} • Elapsed: {FormatDuration(elapsed)} • EST remaining: {FormatDuration(remaining)} (based on the previous run)";
        }
        else
        {
            StatusText.Text = $"{_operationLabel} • Elapsed: {FormatDuration(elapsed)} • EST: calculating first-run baseline";
        }
    }

    private void StopOperationTimer(string key, string finalStatus)
    {
        if (!string.Equals(_operationKey, key, StringComparison.OrdinalIgnoreCase))
            return;

        _operationTimer.Stop();
        var elapsed = _operationStopwatch?.Elapsed ?? TimeSpan.Zero;
        if (elapsed > TimeSpan.Zero)
            _knownOperationDurations[key] = elapsed;
        _operationStopwatch?.Stop();
        StatusText.Text = finalStatus;
        _operationStopwatch = null;
        _operationKey = null;
        _operationLabel = null;
    }

    private static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalHours >= 1)
            return $"{(int)duration.TotalHours:00}:{duration.Minutes:00}:{duration.Seconds:00}";
        return $"{(int)duration.TotalMinutes:00}:{duration.Seconds:00}";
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
        _isClosing = true;
        ++_inspectionRequestId;
        ++_previewRequestId;
        _archiveService.Dispose();
        base.OnClosed(e);
    }
}
