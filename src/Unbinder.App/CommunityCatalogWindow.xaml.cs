using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Unbinder.Models;
using Unbinder.Services;

namespace Unbinder;

public partial class CommunityCatalogWindow : Window
{
    private readonly CommunityCatalogService _catalogService = new();
    private readonly SupabaseAuthResult? _authSession;
    private readonly string _creatorName;
    private IReadOnlyList<CommunityAsset> _assets = Array.Empty<CommunityAsset>();

    public CommunityCatalogWindow(SupabaseAuthResult? authSession, string creatorName)
    {
        InitializeComponent();
        _authSession = authSession;
        _creatorName = creatorName;
        SubmitAssetButton.IsEnabled = _authSession is not null;
        StatusText.Text = _authSession is null
            ? "Browsing as a guest. Sign in to submit community assets."
            : $"Signed in as {_creatorName}.";
        Loaded += async (_, _) => await LoadAssetsAsync();
    }

    private async Task LoadAssetsAsync()
    {
        RefreshButton.IsEnabled = false;
        StatusText.Text = "Connecting to the Community Catalog...";
        try
        {
            _assets = await _catalogService.GetApprovedAssetsAsync();
            ApplyFilters();
            StatusText.Text = "Showing approved community submissions.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException)
        {
            _assets = Array.Empty<CommunityAsset>();
            ApplyFilters();
            StatusText.Text = "Could not load the Community Catalog. Check the connection and Supabase policies.";
            MessageBox.Show(this,
                $"The Community Catalog could not be loaded.\n\n{ex.Message}",
                "Unbinder - Community Catalog", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            RefreshButton.IsEnabled = true;
        }
    }

    private void ApplyFilters()
    {
        var search = SearchBox.Text.Trim();
        var type = (TypeFilter.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "All";

        var filtered = _assets.Where(asset =>
            (type == "All" || string.Equals(asset.AssetType, type, StringComparison.OrdinalIgnoreCase)) &&
            (string.IsNullOrWhiteSpace(search) ||
             asset.Title.Contains(search, StringComparison.OrdinalIgnoreCase) ||
             asset.Description.Contains(search, StringComparison.OrdinalIgnoreCase) ||
             asset.CreatorName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
             asset.GameName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
             asset.AssetType.Contains(search, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        AssetsItems.ItemsSource = filtered;
        EmptyStateText.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CountText.Text = $"{filtered.Count:N0} assets";
    }

    private async void SubmitAssetButton_Click(object sender, RoutedEventArgs e)
    {
        if (_authSession is null)
        {
            MessageBox.Show(this, "Sign in or create an account to submit an asset. Guests can browse the catalog.",
                "Account required", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var submission = new CommunitySubmissionWindow(_authSession, _creatorName) { Owner = this };
        if (submission.ShowDialog() == true)
            await LoadAssetsAsync();
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e) => await LoadAssetsAsync();

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilters();

    private void TypeFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) ApplyFilters();
    }

    private void DetailsButton_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not CommunityAsset asset)
            return;

        var details = $"Title: {asset.Title}\n\n" +
                      $"Creator: {asset.CreatorName}\n" +
                      $"Game: {asset.GameName}\n" +
                      $"Type: {asset.AssetType}\n" +
                      $"Downloads: {(asset.AllowDownload ? "Enabled by contributor" : "Preview only")}\n\n" +
                      $"{asset.Description}";

        if (!string.IsNullOrWhiteSpace(asset.PreviewUrl))
            details += $"\n\nPreview image: {asset.PreviewUrl}";

        MessageBox.Show(this, details, "Community Asset Details",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
