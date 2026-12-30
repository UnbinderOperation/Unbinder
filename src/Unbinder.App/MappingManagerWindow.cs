using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using CUE4Parse.MappingsProvider.Usmap;

namespace Unbinder;

public partial class MainWindow
{
    private void MappingManager_Click(object sender, RoutedEventArgs e)
    {
        var profileId = CompatibilityProfileCombo.SelectedValue as string
            ?? Services.UnrealCompatibilityProfileCatalog.GenericId;
        var dialog = new MappingManagerWindow(profileId, _mappingFilePath) { Owner = this };
        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.SelectedMappingPath))
            return;

        _mappingFilePath = dialog.SelectedMappingPath;
        MappingFileText.Text = _mappingFilePath;
        try
        {
            var settingsDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unbinder");
            Directory.CreateDirectory(settingsDirectory);
            File.WriteAllText(Path.Combine(settingsDirectory, "mapping.txt"), _mappingFilePath);
            StatusText.Text = "Mapping selected from the Mapping Manager. Scan archives again to apply it.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = $"Mapping selected, but its setting could not be saved: {ex.Message}";
        }
    }
}

internal sealed class MappingManagerWindow : Window
{
    private const string FortniteLatestEndpoint = "https://uedb.dev/svc/api/v1/fortnite/mappings";
    private static readonly HttpClient Http = CreateHttpClient();
    private readonly string _profileId;
    private readonly string _cacheDirectory;
    private readonly ListBox _mappingList = new();
    private readonly TextBlock _status = new();
    private readonly Button _downloadButton = new();
    public string? SelectedMappingPath { get; private set; }

    public MappingManagerWindow(string profileId, string? currentMapping)
    {
        _profileId = profileId;
        _cacheDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Unbinder", "Mappings");

        Title = "Unbinder - Mapping Manager";
        Width = 760;
        Height = 510;
        MinWidth = 620;
        MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = System.Windows.Media.Brushes.WhiteSmoke;

        var root = new DockPanel { Margin = new Thickness(16) };
        var header = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        header.Children.Add(new TextBlock
        {
            Text = "Unreal property mappings",
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Foreground = System.Windows.Media.Brushes.Black
        });
        header.Children.Add(new TextBlock
        {
            Text = "Manage cached .usmap files. A matching Unreal Engine version alone does not prove game-build compatibility.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 5, 0, 0),
            Foreground = System.Windows.Media.Brushes.DimGray
        });
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var import = new Button { Content = "Import .usmap...", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 8, 0) };
        import.Click += Import_Click;
        var refresh = new Button { Content = "Check online source", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 8, 0) };
        refresh.Click += async (_, _) => await CheckOnlineAsync();
        _downloadButton.Content = "Download matching mapping";
        _downloadButton.Padding = new Thickness(12, 7, 12, 7);
        _downloadButton.IsEnabled = false;
        _downloadButton.Click += async (_, _) => await DownloadMatchingAsync();
        var apply = new Button { Content = "Use selected mapping", Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(8, 0, 0, 0), IsDefault = true };
        apply.Click += (_, _) => ApplySelected();
        actions.Children.Add(import);
        actions.Children.Add(refresh);
        actions.Children.Add(_downloadButton);
        actions.Children.Add(apply);
        DockPanel.SetDock(actions, Dock.Bottom);
        root.Children.Add(actions);

        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _mappingList.Margin = new Thickness(0, 0, 0, 10);
        _mappingList.SelectionChanged += (_, _) => { };
        Grid.SetRow(_mappingList, 0);
        content.Children.Add(_mappingList);
        _status.TextWrapping = TextWrapping.Wrap;
        _status.Foreground = System.Windows.Media.Brushes.DimGray;
        _status.Margin = new Thickness(0, 0, 0, 4);
        Grid.SetRow(_status, 1);
        content.Children.Add(_status);
        root.Children.Add(content);
        Content = root;

        RefreshMappings(currentMapping);
        _status.Text = _profileId == Services.UnrealCompatibilityProfileCatalog.Fortnite1450Id
            ? "Target: Fortnite 14.50 (UE 4.26). The online lookup will only accept a source explicitly identifying build 14.50."
            : "Target: other/custom Unreal game. Import a mapping known to match the selected game's exact build.";
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Unbinder-Desktop/0.1");
        return client;
    }

    private void RefreshMappings(string? currentMapping = null)
    {
        Directory.CreateDirectory(_cacheDirectory);
        _mappingList.Items.Clear();
        foreach (var file in Directory.EnumerateFiles(_cacheDirectory, "*.usmap")
                     .OrderByDescending(File.GetLastWriteTimeUtc))
        {
            var metadataPath = file + ".json";
            var detail = "Imported mapping — build and compatibility not verified";
            if (File.Exists(metadataPath))
            {
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(metadataPath));
                    var root = document.RootElement;
                    var build = root.TryGetProperty("build", out var b) ? b.GetString() : null;
                    var source = root.TryGetProperty("source", out var s) ? s.GetString() : null;
                    var verified = root.TryGetProperty("sourceMatchedBuild", out var v) && v.GetBoolean();
                    detail = $"{(verified ? "Source build match" : "Compatibility unverified")} · {build ?? "Unassigned"} · {source ?? "Manual import"}";
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
            }

            var item = new MappingListItem(file, $"{Path.GetFileName(file)}\n{detail}");
            _mappingList.Items.Add(item);
            if (!string.IsNullOrWhiteSpace(currentMapping) &&
                string.Equals(Path.GetFullPath(file), Path.GetFullPath(currentMapping), StringComparison.OrdinalIgnoreCase))
                _mappingList.SelectedItem = item;
        }
        if (_mappingList.Items.Count == 0)
            _status.Text = "No cached mappings yet. Import a .usmap file or check the supported online source.";
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog
        {
            Title = "Import Unreal property mapping",
            Filter = "Unreal mappings (*.usmap)|*.usmap",
            CheckFileExists = true,
            Multiselect = false
        };
        if (picker.ShowDialog(this) != true) return;

        try
        {
            ValidateMapping(picker.FileName);
            Directory.CreateDirectory(_cacheDirectory);
            var destination = Path.Combine(_cacheDirectory, Path.GetFileName(picker.FileName));
            if (string.Equals(Path.GetFullPath(picker.FileName), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
            {
                _status.Text = "This mapping is already in the cache.";
                RefreshMappings(destination);
                return;
            }

            var baseName = Path.GetFileNameWithoutExtension(destination);
            var extension = Path.GetExtension(destination);
            var suffix = 1;
            while (File.Exists(destination))
                destination = Path.Combine(_cacheDirectory, $"{baseName}-{suffix++}{extension}");

            File.Copy(picker.FileName, destination, false);
            WriteMetadata(destination, "Manual import", "Unassigned", false);
            RefreshMappings(destination);
            _status.Text = "Mapping imported and parsed successfully. Its game/build compatibility is still unverified.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            MessageBox.Show(this, $"Could not import this mapping.\n\n{ex.Message}", "Mapping import failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task CheckOnlineAsync()
    {
        _downloadButton.IsEnabled = false;
        if (_profileId != Services.UnrealCompatibilityProfileCatalog.Fortnite1450Id)
        {
            _status.Text = "No automatic mapping provider is configured for this custom game. Import its exact-build .usmap file.";
            return;
        }

        _status.Text = "Checking the public Fortnite mapping endpoint...";
        try
        {
            using var response = await Http.GetAsync(FortniteLatestEndpoint);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = document.RootElement;
            var version = root.TryGetProperty("version", out var versionElement) ? versionElement.GetString() : null;
            var mappings = root.TryGetProperty("mappings", out var mappingsElement) ? mappingsElement : default;
            var url = mappings.ValueKind == JsonValueKind.Object &&
                      mappings.TryGetProperty("ZStandard", out var mappingElement)
                ? mappingElement.GetString()
                : null;

            if (string.IsNullOrWhiteSpace(version) || string.IsNullOrWhiteSpace(url))
                throw new InvalidDataException("The mapping service returned incomplete metadata.");

            var normalizedVersion = Uri.UnescapeDataString(version);
            if (!Regex.IsMatch(normalizedVersion, @"(?<!\d)14\.50(?!\d)", RegexOptions.IgnoreCase))
            {
                _status.Text = $"No exact Fortnite 14.50 mapping is available from this source. It currently advertises '{normalizedVersion}'. No file was downloaded.";
                return;
            }

            _status.Text = $"Exact build label found: {normalizedVersion}. You can download and validate this mapping.";
            _downloadButton.IsEnabled = Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
            _pendingDownloadUrl = url;
            _pendingVersion = normalizedVersion;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException)
        {
            _status.Text = $"Online mapping lookup failed: {ex.Message}";
        }
    }

    private string? _pendingDownloadUrl;
    private string? _pendingVersion;

    private async Task DownloadMatchingAsync()
    {
        if (string.IsNullOrWhiteSpace(_pendingDownloadUrl) || string.IsNullOrWhiteSpace(_pendingVersion))
            return;

        _downloadButton.IsEnabled = false;
        var temporaryPath = Path.Combine(Path.GetTempPath(), $"unbinder-{Guid.NewGuid():N}.usmap");
        try
        {
            _status.Text = "Downloading the exact-build mapping...";
            using var response = await Http.GetAsync(_pendingDownloadUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength is > 128 * 1024 * 1024)
                throw new InvalidDataException("The mapping download exceeded the 128 MB safety limit.");

            await using (var output = File.Create(temporaryPath))
                await response.Content.CopyToAsync(output);

            ValidateMapping(temporaryPath);
            Directory.CreateDirectory(_cacheDirectory);
            var destination = Path.Combine(_cacheDirectory, $"Fortnite-14.50-{Path.GetFileName(new Uri(_pendingDownloadUrl).AbsolutePath)}");
            File.Move(temporaryPath, destination, true);
            WriteMetadata(destination, "UEDB public Fortnite mappings endpoint", _pendingVersion, true);
            RefreshMappings(destination);
            _status.Text = "Mapping downloaded, parsed, and cached. The source metadata matched Fortnite 14.50; confirm preview compatibility by testing an asset.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or ArgumentException)
        {
            _status.Text = $"Mapping download or validation failed: {ex.Message}";
        }
        finally
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); } catch (IOException) { }
            _downloadButton.IsEnabled = !string.IsNullOrWhiteSpace(_pendingDownloadUrl);
        }
    }

    private static void ValidateMapping(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length < 16 || info.Length > 128L * 1024 * 1024)
            throw new InvalidDataException("The file is empty or outside the supported mapping size range.");

        // Parsing the provider validates the .usmap structure before it enters the cache.
        _ = new FileUsmapTypeMappingsProvider(path, StringComparer.OrdinalIgnoreCase);
    }

    private static void WriteMetadata(string mappingPath, string source, string build, bool sourceMatchedBuild)
    {
        var metadata = new
        {
            source,
            build,
            sourceMatchedBuild,
            importedUtc = DateTimeOffset.UtcNow
        };
        File.WriteAllText(mappingPath + ".json", JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true }));
    }

    private void ApplySelected()
    {
        if (_mappingList.SelectedItem is not MappingListItem item)
        {
            MessageBox.Show(this, "Select a mapping from the cache first.", "Mapping Manager", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SelectedMappingPath = item.Path;
        DialogResult = true;
        Close();
    }

    private sealed record MappingListItem(string Path, string Display)
    {
        public override string ToString() => Display;
    }
}
