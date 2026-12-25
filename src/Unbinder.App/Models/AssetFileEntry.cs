namespace Unbinder.Models;

public sealed record AssetFileEntry(string VirtualPath)
{
    public string Name => System.IO.Path.GetFileName(VirtualPath);
    public string Extension => System.IO.Path.GetExtension(VirtualPath).TrimStart('.').ToUpperInvariant();
    public string Category => Extension switch
    {
        "UASSET" or "UMAP" => "Package",
        "UEXP" => "Export data",
        "UBULK" => "Bulk data",
        "PAK" or "UTOC" or "UCAS" => "Container",
        _ => "Other"
    };
}
