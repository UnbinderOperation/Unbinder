using Unbinder.Models;

namespace Unbinder.Services;

public static class UnrealCompatibilityProfileCatalog
{
    public const string GenericId = "generic-unreal";
    public const string Fortnite1450Id = "fortnite-14.50";
    public const string CustomId = "custom-unreal";

    private static readonly IReadOnlyList<UnrealCompatibilityProfile> Profiles =
    [
        new(GenericId, "Generic Unreal Engine", "Use the selected UE version for a game without a dedicated profile."),
        new(Fortnite1450Id, "Fortnite 14.50", "Fortnite 14.50 profile using the UE 4.26 parser configuration and a matching game mapping.", "GAME_UE4_26", true),
        new(CustomId, "Other / custom game", "Manually select the engine version and a compatible mapping for another Unreal Engine game.")
    ];

    public static IReadOnlyList<UnrealCompatibilityProfile> All => Profiles;

    public static UnrealCompatibilityProfile Get(string? id) =>
        Profiles.FirstOrDefault(profile =>
            string.Equals(profile.Id, id, StringComparison.OrdinalIgnoreCase))
        ?? Profiles[0];

    public static bool RequiresEngineVersion(string? id, string selectedEngineVersionTag)
    {
        var required = Get(id).RequiredEngineVersionTag;
        return string.IsNullOrWhiteSpace(required) ||
               string.Equals(required, selectedEngineVersionTag, StringComparison.OrdinalIgnoreCase);
    }
}
