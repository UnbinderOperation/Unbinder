using System;
using System.IO;
using System.Linq;
using System.Threading;
using CUE4Parse.FileProvider;
using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Exceptions;
using CUE4Parse.MappingsProvider.Usmap;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Assets.Exports.StaticMesh;
using CUE4Parse.UE4.Assets.Exports.Material;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse_Conversion;
using CUE4Parse_Conversion.Options;
using CUE4Parse.UE4.Versions;
using Unbinder.Models;

namespace Unbinder.Services;

public sealed class UnrealArchiveService : IDisposable
{
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private DefaultFileProvider? _provider;
    private string? _previewDirectory;
    private bool _disposed;

    public IReadOnlyList<AssetFileEntry> Files { get; private set; } = Array.Empty<AssetFileEntry>();
    public string? GameDirectory { get; private set; }
    public EGame EngineVersion { get; private set; }
    public string EncryptionSummary { get; private set; } = "Encryption status: not scanned.";
    public string MappingSummary { get; private set; } = "Property mappings: not configured.";

    public IReadOnlyList<AssetFileEntry> Initialize(string gameDirectory, EGame engineVersion, string? mappingFilePath = null)
    {
        if (string.IsNullOrWhiteSpace(gameDirectory))
            throw new ArgumentException("Choose a game directory first.", nameof(gameDirectory));
        if (!Directory.Exists(gameDirectory))
            throw new DirectoryNotFoundException($"Directory not found: {gameDirectory}");

        _operationGate.Wait();
        try
        {
            ThrowIfDisposed();
            DisposeProvider();

            var provider = new DefaultFileProvider(
                gameDirectory,
                SearchOption.AllDirectories,
                new VersionContainer(engineVersion),
                StringComparer.OrdinalIgnoreCase);

            try
            {
                if (!string.IsNullOrWhiteSpace(mappingFilePath))
                {
                    if (!File.Exists(mappingFilePath))
                        throw new FileNotFoundException("The selected Unreal mapping file could not be found.", mappingFilePath);
                    if (!string.Equals(Path.GetExtension(mappingFilePath), ".usmap", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("The selected mapping file must use the .usmap extension.");

                    provider.MappingsContainer = new FileUsmapTypeMappingsProvider(mappingFilePath, StringComparer.OrdinalIgnoreCase);
                    MappingSummary = $"Property mappings: loaded {Path.GetFileName(mappingFilePath)}.";
                }
                else
                {
                    MappingSummary = "Property mappings: none selected. Some cooked packages with unversioned properties may not deserialize.";
                }

                provider.Initialize();

                // RegisterVfs discovers PAK and IoStore containers. Mount() indexes
                // archives that do not require a key and leaves encrypted archives
                // visible through UnloadedVfs / RequiredKeys for the next milestone.
                provider.Mount();

                var mountedArchives = provider.MountedVfs;
                var unloadedArchives = provider.UnloadedVfs;
                var encryptedArchives = mountedArchives.Concat(unloadedArchives)
                    .Where(archive => archive.IsEncrypted)
                    .ToArray();
                var awaitingKeys = unloadedArchives
                    .Where(archive => archive.IsEncrypted)
                    .ToArray();
                var requiredKeyIds = provider.RequiredKeys
                    .Select(guid => guid.ToString())
                    .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                EncryptionSummary =
                    $"Encryption: {encryptedArchives.Length:N0} encrypted archive(s) detected; " +
                    $"{awaitingKeys.Length:N0} awaiting authorized keys.\n" +
                    $"Mounted archives: {mountedArchives.Count:N0}; pending archives: {unloadedArchives.Count:N0}." +
                    (requiredKeyIds.Length == 0
                        ? string.Empty
                        : $"\nRequired key IDs: {string.Join(", ", requiredKeyIds)}");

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
        finally
        {
            _operationGate.Release();
        }
    }

    public PackageInspectionResult InspectPackage(string virtualPath)
    {
        _operationGate.Wait();
        try
        {
            ThrowIfDisposed();
            var provider = _provider ?? throw new InvalidOperationException(
                "Scan a game directory before inspecting packages.");

            IPackage package;
            try
            {
                package = provider.LoadPackage(virtualPath);
            }
            catch (MappingException mappingException)
            {
                // IoStore package construction can stop at CanDeserialize when a
                // cooked package has unversioned properties and no .usmap is loaded.
                // CUE4Parse still exposes a header/name-map reader for this case,
                // allowing Unbinder to report useful package identity instead of
                // failing the entire inspection operation.
                return InspectPackageHeaderOnly(provider, virtualPath, mappingException);
            }

            // Inspect the export map rather than calling GetExports(). GetExports()
            // materializes every UObject, which can be extremely expensive for large
            // cooked packages and can make the UI appear to hang.
            var exports = new List<string>(package.ExportMapLength);
            var exportTypes = new List<string>(package.ExportMapLength);
            var textureNames = new List<string>();
            var staticMeshNames = new List<string>();

            for (var index = 0; index < package.ExportMapLength; index++)
            {
                var resolved = new FPackageIndex(package, index + 1).ResolvedObject;
                if (resolved is null)
                    continue;

                var name = resolved.Name.Text;
                var className = resolved.Class?.Name.Text ?? "Unknown";
                exports.Add($"{name} — {className}");
                exportTypes.Add(className);

                if (className.Contains("Texture", StringComparison.OrdinalIgnoreCase))
                    textureNames.Add(name);

                if (string.Equals(className, "StaticMesh", StringComparison.OrdinalIgnoreCase))
                    staticMeshNames.Add(name);
            }

            return new PackageInspectionResult(
                package.Name,
                package.ArchiveName,
                package.CanDeserialize,
                DetectAssetKinds(exportTypes),
                exports,
                textureNames,
                staticMeshNames);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private static PackageInspectionResult InspectPackageHeaderOnly(
        DefaultFileProvider provider,
        string virtualPath,
        MappingException mappingException)
    {
        string packageName = Path.GetFileNameWithoutExtension(virtualPath);
        try
        {
            using var reader = provider[virtualPath].CreateReader();
            packageName = IoPackage.GetIoPackageName(reader);
        }
        catch (Exception headerException)
        {
            // Preserve the original mapping diagnosis, but include why the raw
            // header fallback could not identify the package.
            throw new InvalidDataException(
                $"Package inspection requires property mappings. Header-only fallback also failed: {headerException.Message}",
                mappingException);
        }

        var isLevel = string.Equals(
            Path.GetExtension(virtualPath), ".umap", StringComparison.OrdinalIgnoreCase);
        var note = isLevel
            ? "Level package header and package name were read. Export names, classes, references, and properties are not available without a compatible .usmap mapping."
            : "Package header and package name were read. Export names, classes, references, and properties are not available without a compatible .usmap mapping.";

        return new PackageInspectionResult(
            packageName,
            null,
            false,
            new[] { isLevel ? "Unreal level package (header only)" : "Unreal package (header only)" },
            Array.Empty<string>(),
            Array.Empty<string>(),
            Array.Empty<string>())
        {
            InspectionNote = $"{note}\nCUE4Parse: {mappingException.Message}"
        };
    }

    public async Task<MeshPreviewExportResult?> ExportStaticMeshPreviewAsync(string virtualPath, string meshName)
    {
        if (string.IsNullOrWhiteSpace(meshName))
            throw new ArgumentException("Choose a static mesh to preview.", nameof(meshName));

        await _operationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            var provider = _provider ?? throw new InvalidOperationException(
                "Scan a game directory before previewing meshes.");

            var package = provider.LoadPackage(virtualPath);
            var mesh = package.GetExports().OfType<UStaticMesh>()
                .FirstOrDefault(item => string.Equals(
                    item.Name.ToString(), meshName, StringComparison.OrdinalIgnoreCase));
            if (mesh is null)
                return null;

            var materialInfo = mesh.StaticMaterials.Select((slot, index) =>
            {
                var slotName = slot.MaterialSlotName?.Text;
                if (string.IsNullOrWhiteSpace(slotName))
                    slotName = $"Material Slot {index + 1}";

                var materialName = "Unresolved material";
                var textureNames = Array.Empty<string>();
                if (slot.MaterialInterface is { } materialIndex &&
                    materialIndex.TryLoad<UMaterialInterface>(out var material))
                {
                    materialName = material.Name.ToString();
                    var textureReferences = new List<FPackageIndex>();
                    material.AppendReferencedTextures(textureReferences, onlyRendered: false);
                    textureNames = textureReferences
                        .Select(reference => reference.Name.ToString())
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                }

                return new MeshMaterialInfo(slotName, materialName, textureNames);
            }).ToArray();

            var outputDirectory = Path.Combine(
                Path.GetTempPath(), "Unbinder", "MeshPreview", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(outputDirectory);

            try
            {
                var options = new ExportOptions(
                    meshFormat: EMeshFormat.Gltf2,
                    texturePlatform: new VersionContainer(EngineVersion).Platform,
                    exportMaterials: true);
                var session = new ExportSession();
                session.Add(mesh);
                var results = await session.RunAsync(outputDirectory, options).ConfigureAwait(false);

                var exportedPath = results
                    .Where(result => result.Success)
                    .SelectMany(result => result.DiskFilePaths ?? Array.Empty<string>())
                    .FirstOrDefault(path => File.Exists(path) &&
                        string.Equals(Path.GetExtension(path), ".glb", StringComparison.OrdinalIgnoreCase));

                var modelPath = exportedPath ?? Directory.EnumerateFiles(
                    outputDirectory, "*.glb", SearchOption.AllDirectories).FirstOrDefault();
                return modelPath is null
                    ? null
                    : new MeshPreviewExportResult(modelPath, materialInfo);
            }
            catch
            {
                try { Directory.Delete(outputDirectory, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                throw;
            }
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task<int> ExportTexturesAsync(string virtualPath, string outputDirectory)
    {
        if (string.IsNullOrWhiteSpace(outputDirectory))
            throw new ArgumentException("Choose an output directory.", nameof(outputDirectory));

        await _operationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            var provider = _provider ?? throw new InvalidOperationException(
                "Scan a game directory before exporting textures.");

            Directory.CreateDirectory(outputDirectory);
            var package = provider.LoadPackage(virtualPath);
            var textures = package.GetExports().OfType<UTexture>().ToArray();
            if (textures.Length == 0)
                throw new InvalidOperationException(
                    "This package does not contain supported texture exports.");

            var session = new ExportSession();
            foreach (var texture in textures)
                session.Add(texture);

            var options = CreateTextureExportOptions();
            var results = await session.RunAsync(outputDirectory, options).ConfigureAwait(false);
            var successful = results.Count(result => result.Success);
            if (successful == 0)
                throw new InvalidOperationException(
                    "No textures could be decoded. Check package compatibility and archive access.");

            return successful;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task<string?> PreviewTextureAsync(string virtualPath, string textureName)
    {
        await _operationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            var provider = _provider ?? throw new InvalidOperationException(
                "Scan a game directory before previewing textures.");

            DeletePreviewDirectory();

            var package = provider.LoadPackage(virtualPath);
            var texture = package.GetExports().OfType<UTexture>()
                .FirstOrDefault(item => string.Equals(
                    item.Name.ToString(), textureName, StringComparison.OrdinalIgnoreCase));
            if (texture is null)
                return null;

            _previewDirectory = Path.Combine(
                Path.GetTempPath(), "Unbinder", "Preview", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_previewDirectory);

            var session = new ExportSession();
            session.Add(texture);
            var results = await session.RunAsync(
                _previewDirectory, CreateTextureExportOptions()).ConfigureAwait(false);

            var result = results.FirstOrDefault(item => item.Success);
            return result?.DiskFilePaths?.FirstOrDefault(File.Exists)
                ?? Directory.EnumerateFiles(
                    _previewDirectory, "*.png", SearchOption.AllDirectories).FirstOrDefault();
        }
        finally
        {
            _operationGate.Release();
        }
    }

    public async Task<string?> PreviewMaterialTextureAsync(string virtualPath, string meshName, string textureName)
    {
        await _operationGate.WaitAsync().ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            var provider = _provider ?? throw new InvalidOperationException(
                "Scan a game directory before previewing material textures.");

            DeletePreviewDirectory();
            var package = provider.LoadPackage(virtualPath);
            var mesh = package.GetExports().OfType<UStaticMesh>()
                .FirstOrDefault(item => string.Equals(
                    item.Name.ToString(), meshName, StringComparison.OrdinalIgnoreCase));
            if (mesh is null)
                return null;

            UTexture? selectedTexture = null;
            foreach (var slot in mesh.StaticMaterials)
            {
                if (slot.MaterialInterface is not { } materialIndex ||
                    !materialIndex.TryLoad<UMaterialInterface>(out var material))
                    continue;

                var references = new List<FPackageIndex>();
                material.AppendReferencedTextures(references, onlyRendered: false);
                selectedTexture = references
                    .Where(reference => string.Equals(
                        reference.Name.ToString(), textureName, StringComparison.OrdinalIgnoreCase))
                    .Select(reference =>
                    {
                        reference.TryLoad<UTexture>(out var loadedTexture);
                        return loadedTexture;
                    })
                    .FirstOrDefault(texture => texture is not null);

                if (selectedTexture is not null)
                    break;
            }

            if (selectedTexture is null)
                return null;

            _previewDirectory = Path.Combine(
                Path.GetTempPath(), "Unbinder", "MaterialTexturePreview", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_previewDirectory);

            var session = new ExportSession();
            session.Add(selectedTexture);
            var results = await session.RunAsync(
                _previewDirectory, CreateTextureExportOptions()).ConfigureAwait(false);

            var result = results.FirstOrDefault(item => item.Success);
            return result?.DiskFilePaths?.FirstOrDefault(File.Exists)
                ?? Directory.EnumerateFiles(
                    _previewDirectory, "*.png", SearchOption.AllDirectories).FirstOrDefault();
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private ExportOptions CreateTextureExportOptions() => new(
        texturePlatform: new VersionContainer(EngineVersion).Platform,
        textureFormat: ETextureFormat.Png);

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

    private static void AddIfPresent(
        string source, string label, IEnumerable<string> classNames, ICollection<string> output)
    {
        if (classNames.Any(className =>
            source.Contains(className, StringComparison.OrdinalIgnoreCase)))
            output.Add(label);
    }

    private void DisposeProvider()
    {
        _provider?.Dispose();
        _provider = null;
        Files = Array.Empty<AssetFileEntry>();
        GameDirectory = null;
    }

    private void DeletePreviewDirectory()
    {
        if (_previewDirectory is null)
            return;

        try
        {
            if (Directory.Exists(_previewDirectory))
                Directory.Delete(_previewDirectory, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        finally
        {
            _previewDirectory = null;
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    public void Dispose()
    {
        _operationGate.Wait();
        try
        {
            if (_disposed)
                return;

            DisposeProvider();
            DeletePreviewDirectory();
            _disposed = true;
        }
        finally
        {
            _operationGate.Release();
        }

        // Keep the gate alive so callers already queued before disposal can
        // enter, observe _disposed, and exit without racing a disposed semaphore.
        GC.SuppressFinalize(this);
    }
}
