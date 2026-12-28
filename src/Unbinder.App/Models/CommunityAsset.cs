using System;
using System.Text.Json.Serialization;

namespace Unbinder.Models;

public sealed class CommunityAsset
{
    [JsonPropertyName("id")]
    public Guid Id { get; set; }

    [JsonPropertyName("creator_name")]
    public string CreatorName { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("game_name")]
    public string GameName { get; set; } = string.Empty;

    [JsonPropertyName("asset_type")]
    public string AssetType { get; set; } = "3D Model";

    [JsonPropertyName("preview_path")]
    public string? PreviewPath { get; set; }

    [JsonPropertyName("asset_storage_path")]
    public string? AssetStoragePath { get; set; }

    [JsonPropertyName("allow_download")]
    public bool AllowDownload { get; set; }

    [JsonPropertyName("created_at")]
    public DateTimeOffset CreatedAt { get; set; }

    [JsonIgnore]
    public string? PreviewUrl { get; set; }

    [JsonIgnore]
    public string DownloadLabel => AllowDownload ? "Download available" : "Preview only";
}
