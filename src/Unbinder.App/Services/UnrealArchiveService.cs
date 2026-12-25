using System;
using System.IO;
using System.Linq;
using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Versions;
using Unbinder.Models;

namespace Unbinder.Services;

public sealed class UnrealArchiveService : IDisposable
{
    private DefaultFileProvider? _provider;

    public IReadOnlyList<AssetFileEntry> Files { get; private set; } = Array.Empty<AssetFileEntry>();
    public string? GameDirectory { get; private set; }
    public EGame EngineVersion { get; private set; }

    public IReadOnlyList<AssetFileEntry> Initialize(string gameDirectory, EGame engineVersion)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory))
            throw new ArgumentException("Choose a game directory first.", nameof(gameDirectory));
        if (!System.IO.Directory.Exists(gameDirectory))
            throw new DirectoryNotFoundException($"Directory not found: {gameDirectory}");

        DisposeProvider();

        var provider = new DefaultFileProvider(
            gameDirectory,
            System.IO.SearchOption.AllDirectories,
            true,
            new VersionContainer(engineVersion));

        try
        {
            provider.Initialize();
            _provider = provider;
            GameDirectory = gameDirectory;
            EngineVersion = engineVersion;
            Files = provider.Files.Keys
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(path => new AssetFileEntry(path))
                .ToArray();
            return Files;
        }
        catch
        {
            provider.Dispose();
            throw;
        }
    }

    public PackageInspectionResult InspectPackage(string virtualPath)
    {
        if (_provider is null)
            throw new InvalidOperationException("Scan a game directory before inspecting packages.");

        var package = _provider.LoadPackage(virtualPath);
        var exports = package.GetExports()
            .Select(export => $"{export.Name} — {export.ExportType}")
            .ToArray();

        var exportTypes = package.GetExports()
            .Select(export => export.ExportType.ToString())
            .ToArray();

        var assetKinds = DetectAssetKinds(exportTypes);
        return new PackageInspectionResult(
            package.Name,
            package.ArchiveName,
            package.CanDeserialize,
            assetKinds,
            exports);
    }

    private static IReadOnlyList<string> DetectAssetKinds(IEnumerable<string> exportTypes)
    {
        var types = string.Join(" ", exportTypes);
        var kinds = new List<string>();

        AddIfPresent(types, "Texture", ["Texture2D", "TextureCube", "TextureRenderTarget2D"], kinds);
        AddIfPresent(types, "Static mesh", ["StaticMesh"], kinds);
        AddIfPresent(types, "Skeletal mesh", ["SkeletalMesh"], kinds);
        AddIfPresent(types, "Animation", ["AnimSequence", "AnimMontage", "AnimBlueprint"], kinds);
        AddIfPresent(types, "Material", ["MaterialInstance", "Material"], kinds);
        AddIfPresent(types, "Blueprint", ["BlueprintGeneratedClass", "Blueprint"], kinds);
        AddIfPresent(types, "Sound", ["SoundWave", "SoundCue"], kinds);

        if (kinds.Count == 0)
            kinds.Add("Other / unclassified");

        return kinds;
    }

    private static void AddIfPresent(string source, string label, IEnumerable<string> classNames, ICollection<string> output)
    {
        if (classNames.Any(className => source.Contains(className, StringComparison.OrdinalIgnoreCase)))
            output.Add(label);
    }

    private void DisposeProvider()
    {
        _provider?.Dispose();
        _provider = null;
        Files = Array.Empty<AssetFileEntry>();
    }

    public void Dispose()
    {
        DisposeProvider();
        GC.SuppressFinalize(this);
    }
}
