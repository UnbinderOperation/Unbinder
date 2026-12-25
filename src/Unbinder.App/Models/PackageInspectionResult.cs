namespace Unbinder.Models;

public sealed record PackageInspectionResult(
    string PackageName,
    string? ArchiveName,
    bool CanDeserialize,
    IReadOnlyList<string> AssetKinds,
    IReadOnlyList<string> Exports,
    int TextureCount);
