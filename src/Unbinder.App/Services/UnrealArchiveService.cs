using System;
using System.IO;
using System.Linq;
using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse_Conversion;
using CUE4Parse_Conversion.Options;
using CUE4Parse.UE4.Versions;
using Unbinder.Models;

namespace Unbinder.Services;

public sealed class UnrealArchiveService : IDisposable
{
    private DefaultFileProvider? _provider;
    private string? _previewDirectory;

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
            new VersionContainer(engineVersion),
            StringComparer.OrdinalIgnoreCase);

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
            exports,
            package.GetExports().OfType<UTexture>().Select(texture => texture.Name.ToString()).ToArray());
    }

    public async Task<int> ExportTexturesAsync(string virtualPath, string outputDirectory)
    {
        if (_provider is null)
            throw new InvalidOperationException("Scan a game directory before exporting textures.");
        if (!System.IO.Directory.Exists(outputDirectory))
            System.IO.Directory.CreateDirectory(outputDirectory);

        var package = _provider.LoadPackage(virtualPath);
        var textures = package.GetExports().OfType<UTexture>().ToArray();
        if (textures.Length == 0)
            throw new InvalidOperationException("This package does not contain supported texture exports.");

        var session = new ExportSession();
        foreach (var texture in textures)
            session.Add(texture);

        var options = new ExportOptions(
            texturePlatform: new VersionContainer(EngineVersion).Platform,
            textureFormat: ETextureFormat.Png);
        var results = await session.RunAsync(outputDirectory, options);
        var successful = results.Count(result => result.Success);
        if (successful == 0)
            throw new InvalidOperationException("No textures could be decoded. Check package compatibility and archive access.");
        return successful;
    }

    public async Task<string?> PreviewTextureAsync(string virtualPath, string textureName)
    {
        if (_provider is null)
            throw new InvalidOperationException("Scan a game directory before previewing textures.");

        if (_previewDirectory is not null && System.IO.Directory.Exists(_previewDirectory))
            System.IO.Directory.Delete(_previewDirectory, recursive: true);

        var package = _provider.LoadPackage(virtualPath);
        var texture = package.GetExports().OfType<UTexture>()
            .FirstOrDefault(item => string.Equals(item.Name.ToString(), textureName, StringComparison.OrdinalIgnoreCase));
        if (texture is null)
            return null;

        _previewDirectory = Path.Combine(Path.GetTempPath(), "Unbinder", "Preview", Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(_previewDirectory);

        var session = new ExportSession();
        session.Add(texture);
        var options = new ExportOptions(
            texturePlatform: new VersionContainer(EngineVersion).Platform,
            textureFormat: ETextureFormat.Png);
        var results = await session.RunAsync(_previewDirectory, options);
        var result = results.FirstOrDefault(item => item.Success);
        var outputPath = result?.DiskFilePaths?.FirstOrDefault(System.IO.File.Exists);
        return outputPath ?? System.IO.Directory.EnumerateFiles(_previewDirectory, "*.png", SearchOption.AllDirectories).FirstOrDefault();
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
        if (_previewDirectory is not null && System.IO.Directory.Exists(_previewDirectory))
        {
            try { System.IO.Directory.Delete(_previewDirectory, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        GC.SuppressFinalize(this);
    }
}
