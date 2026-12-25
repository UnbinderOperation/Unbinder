namespace Unbinder.Models;

public sealed record MeshMaterialInfo(
    string SlotName,
    string MaterialName,
    IReadOnlyList<string> TextureNames);

public sealed record MeshPreviewExportResult(
    string ModelPath,
    IReadOnlyList<MeshMaterialInfo> Materials);
