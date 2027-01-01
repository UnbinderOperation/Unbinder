using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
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
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Unbinder-CommunityCatalog/0.1");
        return client;
    }

    public async Task<IReadOnlyList<CommunityAsset>> GetApprovedAssetsAsync(
        CancellationToken cancellationToken = default)
    {
        const string query = "rest/v1/community_assets?select=id,creator_name,title,description,game_name,asset_type,preview_path,asset_storage_path,allow_download,created_at&moderation_status=eq.approved&order=created_at.desc&limit=200";
        using var request = new HttpRequestMessage(HttpMethod.Get, query);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", SupabaseConfiguration.PublishableKey);
        using var response = await Client.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response);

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

    public async Task<SupabaseAuthResult> SignInAsync(string email, string password,
        CancellationToken cancellationToken = default)
    {
        using var response = await Client.PostAsJsonAsync("auth/v1/token?grant_type=password",
            new { email, password }, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Supabase sign-in failed: {GetErrorMessage(body, response.StatusCode)}");

        var session = JsonSerializer.Deserialize<AuthResponse>(body, JsonOptions)
                      ?? throw new InvalidOperationException("Supabase returned an empty sign-in response.");
        if (string.IsNullOrWhiteSpace(session.AccessToken) || session.User?.Id is null)
            throw new InvalidOperationException("Supabase did not return an authenticated user session. Confirm your email if account confirmation is enabled, then sign in.");
        var displayName = session.User.UserMetadata?.FullName;
        return new SupabaseAuthResult(session.AccessToken, session.User.Id.Value,
            string.IsNullOrWhiteSpace(displayName) ? null : displayName,
            DateTimeOffset.UtcNow.AddSeconds(session.ExpiresIn > 0 ? session.ExpiresIn : 3600));
    }

    public async Task<bool> SignUpAsync(string email, string password, string creatorName,
        CancellationToken cancellationToken = default)
    {
        using var response = await Client.PostAsJsonAsync("auth/v1/signup",
            new { email, password, data = new { full_name = creatorName } }, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Supabase account creation failed: {GetErrorMessage(body, response.StatusCode)}");

        var session = JsonSerializer.Deserialize<AuthResponse>(body, JsonOptions);
        return !string.IsNullOrWhiteSpace(session?.AccessToken) && session.User?.Id is not null;
    }

    public async Task SubmitAssetAsync(SupabaseAuthResult auth, string creatorName, string title,
        string description, string gameName, string assetType, string assetFilePath,
        string? previewFilePath, bool allowDownload, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(assetFilePath))
            throw new FileNotFoundException("Select an asset file before submitting.", assetFilePath);

        var userFolder = auth.UserId.ToString("D");
        var assetPath = await UploadFileAsync(auth.AccessToken, "community-downloads",
            userFolder, assetFilePath, cancellationToken);

        string? previewPath = null;
        if (!string.IsNullOrWhiteSpace(previewFilePath))
        {
            if (!File.Exists(previewFilePath))
                throw new FileNotFoundException("The selected preview image could not be found.", previewFilePath);
            previewPath = await UploadFileAsync(auth.AccessToken, "community-previews",
                userFolder, previewFilePath, cancellationToken);
        }

        var payload = new
        {
            creator_id = auth.UserId,
            creator_name = creatorName.Trim(),
            title = title.Trim(),
            description = description.Trim(),
            game_name = gameName.Trim(),
            asset_type = assetType,
            preview_path = previewPath,
            asset_storage_path = assetPath,
            allow_download = allowDownload,
            moderation_status = "pending"
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "rest/v1/community_assets")
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        request.Headers.TryAddWithoutValidation("Prefer", "return=representation");
        using var response = await Client.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response);
    }

    private static async Task<string> UploadFileAsync(string accessToken, string bucket,
        string userFolder, string filePath, CancellationToken cancellationToken)
    {
        var fileName = Path.GetFileName(filePath);
        var safeName = string.Concat(fileName.Select(c =>
            char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_'));
        var objectPath = $"{userFolder}/{Guid.NewGuid():N}_{safeName}";
        var escapedPath = string.Join("/", objectPath.Split('/').Select(Uri.EscapeDataString));
        using var file = File.OpenRead(filePath);
        using var content = new StreamContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue(GetContentType(filePath));
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"storage/v1/object/{bucket}/{escapedPath}") { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.TryAddWithoutValidation("x-upsert", "false");
        using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await EnsureSuccessAsync(response);
        return objectPath;
    }

    private static string GetContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".zip" => "application/zip",
        ".7z" => "application/x-7z-compressed",
        ".rar" => "application/vnd.rar",
        ".glb" => "model/gltf-binary",
        ".gltf" => "model/gltf+json",
        ".fbx" => "application/octet-stream",
        ".obj" => "text/plain",
        _ => "application/octet-stream"
    };

    public static string BuildPublicPreviewUrl(string storagePath)
    {
        var escapedPath = string.Join("/", storagePath.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        return $"{SupabaseConfiguration.ProjectUrl.TrimEnd('/')}/storage/v1/object/public/community-previews/{escapedPath}";
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        var body = await response.Content.ReadAsStringAsync();
        throw new InvalidOperationException($"Supabase request failed ({(int)response.StatusCode}): {GetErrorMessage(body, response.StatusCode)}");
    }

    private static string GetErrorMessage(string body, System.Net.HttpStatusCode statusCode)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            foreach (var name in new[] { "msg", "message", "error_description", "error", "hint", "details" })
                if (json.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                    return value.GetString() ?? $"HTTP {(int)statusCode}";
        }
        catch (JsonException) { }
        return string.IsNullOrWhiteSpace(body) ? $"HTTP {(int)statusCode}" : body;
    }

    private sealed class AuthResponse
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; set; }
        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }
        public AuthUser? User { get; set; }
    }

    private sealed class AuthUser
    {
        public Guid? Id { get; set; }
        [JsonPropertyName("user_metadata")]
        public AuthMetadata? UserMetadata { get; set; }
    }

    private sealed class AuthMetadata
    {
        [JsonPropertyName("full_name")]
        public string? FullName { get; set; }
    }
}

public sealed record SupabaseAuthResult(string AccessToken, Guid UserId,
    string? DisplayName = null, DateTimeOffset ExpiresAt = default);
