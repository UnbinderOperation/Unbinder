using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Unbinder.Models;

namespace Unbinder.Services;

public sealed class CommunityCatalogService
{
    private static readonly HttpClient Client = CreateClient();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { BaseAddress = new Uri(SupabaseConfiguration.ProjectUrl.TrimEnd('/') + "/") };
        client.DefaultRequestHeaders.Add("apikey", SupabaseConfiguration.PublishableKey);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", SupabaseConfiguration.PublishableKey);
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Unbinder-CommunityCatalog/0.1");
        return client;
    }

    public async Task<IReadOnlyList<CommunityAsset>> GetApprovedAssetsAsync(
        CancellationToken cancellationToken = default)
    {
        const string query = "rest/v1/community_assets?select=id,creator_name,title,description,game_name,asset_type,preview_path,asset_storage_path,allow_download,created_at&moderation_status=eq.approved&order=created_at.desc&limit=200";
        using var response = await Client.GetAsync(query, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var assets = await JsonSerializer.DeserializeAsync<List<CommunityAsset>>(stream, JsonOptions, cancellationToken)
                     ?? new List<CommunityAsset>();

        foreach (var asset in assets)
        {
            if (!string.IsNullOrWhiteSpace(asset.PreviewPath))
                asset.PreviewUrl = BuildPublicPreviewUrl(asset.PreviewPath);
        }

        return assets;
    }

    public static string BuildPublicPreviewUrl(string storagePath)
    {
        var escapedPath = string.Join("/", storagePath.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        return $"{SupabaseConfiguration.ProjectUrl.TrimEnd('/')}/storage/v1/object/public/community-previews/{escapedPath}";
    }
}
