using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Unbinder.Models;

namespace Unbinder.Services;

public sealed class GameProfileStore
{
    private readonly string _filePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unbinder", "profiles.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public IReadOnlyList<GameProfile> LoadProfiles()
    {
        if (!File.Exists(_filePath)) return Array.Empty<GameProfile>();
        try { return JsonSerializer.Deserialize<List<GameProfile>>(File.ReadAllText(_filePath), Options) ?? new List<GameProfile>(); }
        catch (JsonException) { return Array.Empty<GameProfile>(); }
        catch (IOException) { return Array.Empty<GameProfile>(); }
    }

    public IReadOnlyList<GameProfile> SaveProfile(GameProfile profile)
    {
        var profiles = LoadProfiles().Where(item => !string.Equals(item.Name, profile.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        profiles.Add(profile);
        Write(profiles);
        return profiles.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public IReadOnlyList<GameProfile> DeleteProfile(string name)
    {
        var profiles = LoadProfiles().Where(item => !string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase)).ToList();
        Write(profiles);
        return profiles.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private void Write(IReadOnlyList<GameProfile> profiles)
    {
        var directory = Path.GetDirectoryName(_filePath)!;
        Directory.CreateDirectory(directory);
        var temp = _filePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(profiles, Options));
        File.Move(temp, _filePath, overwrite: true);
    }
}
