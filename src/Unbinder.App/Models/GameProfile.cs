namespace Unbinder.Models;

public sealed record GameProfile(string Name, string GameDirectory, string EngineVersion, string? MappingFilePath);
