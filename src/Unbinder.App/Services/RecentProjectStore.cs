using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Unbinder.Services;

public sealed record RecentProject(
    string GameDirectory,
    string EngineVersion,
    string? MappingFilePath,
    DateTimeOffset LastOpenedUtc)
{
    public string DisplayName
    {
        get
        {
            var trimmed = GameDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return Path.GetFileName(trimmed) is { Length: > 0 } name ? name : GameDirectory;
        }
    }

    public string LastOpenedText => LastOpenedUtc.ToLocalTime().ToString("g");
}

public sealed class RecentProjectStore
{
    private const int MaximumProjects = 8;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static string StorePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Unbinder",
        "recent-projects.json");

    public IReadOnlyList<RecentProject> Load()
    {
        try
        {
            if (!File.Exists(StorePath))
                return Array.Empty<RecentProject>();

            var projects = JsonSerializer.Deserialize<List<RecentProject>>(File.ReadAllText(StorePath));
            return (projects ?? new List<RecentProject>())
                .Where(project => !string.IsNullOrWhiteSpace(project.GameDirectory))
                .OrderByDescending(project => project.LastOpenedUtc)
                .Take(MaximumProjects)
                .ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Array.Empty<RecentProject>();
        }
    }

    public IReadOnlyList<RecentProject> Add(string gameDirectory, string engineVersion, string? mappingFilePath)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory))
            throw new ArgumentException("A game directory is required.", nameof(gameDirectory));

        var fullPath = Path.GetFullPath(gameDirectory);
        var projects = Load()
            .Where(project => !string.Equals(
                Path.GetFullPath(project.GameDirectory),
                fullPath,
                StringComparison.OrdinalIgnoreCase))
            .ToList();

        projects.Insert(0, new RecentProject(
            fullPath,
            engineVersion,
            string.IsNullOrWhiteSpace(mappingFilePath) ? null : Path.GetFullPath(mappingFilePath),
            DateTimeOffset.UtcNow));

        var savedProjects = projects.Take(MaximumProjects).ToList();
        var directory = Path.GetDirectoryName(StorePath)!;
        Directory.CreateDirectory(directory);
        File.WriteAllText(StorePath, JsonSerializer.Serialize(savedProjects, JsonOptions));
        return savedProjects;
    }
}
