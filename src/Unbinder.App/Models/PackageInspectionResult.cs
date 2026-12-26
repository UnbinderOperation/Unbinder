namespace Unbinder.Models;

public sealed record PackageInspectionResult(
    string PackageName,
    string? ArchiveName,
    bool CanDeserialize,
    IReadOnlyList<string> AssetKinds,
    IReadOnlyList<string> Exports,
    IReadOnlyList<string> TextureNames,
    IReadOnlyList<string> StaticMeshNames)
{
    public string InspectionNote { get; init; } = string.Empty;
    public int TextureCount => TextureNames.Count;
    public int StaticMeshCount => StaticMeshNames.Count;
}
