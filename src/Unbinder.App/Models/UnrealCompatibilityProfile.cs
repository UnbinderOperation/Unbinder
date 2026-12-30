namespace Unbinder.Models;

public sealed record UnrealCompatibilityProfile(
    string Id,
    string Name,
    string Description,
    string? RequiredEngineVersionTag = null,
    bool IsGameSpecific = false);
