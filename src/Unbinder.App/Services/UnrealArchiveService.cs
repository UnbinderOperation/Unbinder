using System;
using System.IO;
using System.Linq;
using System.Threading;
using CUE4Parse.FileProvider;
using CUE4Parse.MappingsProvider;
using CUE4Parse.UE4.Assets;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Exceptions;
using CUE4Parse.MappingsProvider.Usmap;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Assets.Exports.StaticMesh;
using CUE4Parse.UE4.Assets.Exports.Material;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse_Conversion;
using CUE4Parse_Conversion.Options;
using CUE4Parse_Conversion.Textures;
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
    public string CompatibilityProfileSummary { get; private set; } = "Compatibility profile: not selected.";

    public IReadOnlyList<AssetFileEntry> Initialize(string gameDirectory, EGame engineVersion, string? mappingFilePath = null, string? compatibilityProfileId = null)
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

            var compatibilityProfile = UnrealCompatibilityProfileCatalog.Get(compatibilityProfileId);
            var engineVersionTag = engineVersion.ToString();
            if (!UnrealCompatibilityProfileCatalog.RequiresEngineVersion(compatibilityProfile.Id, engineVersionTag))
                throw new InvalidOperationException($"The {compatibilityProfile.Name} profile requires {compatibilityProfile.RequiredEngineVersionTag}, but {engineVersionTag} was selected.");

            CompatibilityProfileSummary = $"Compatibility profile: {compatibilityProfile.Name}.";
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
                    MappingSummary = $"Property mappings: loaded {Path.GetFileName(mappingFilePath)}. Compatibility will be confirmed when cooked package properties are deserialized.";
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
            var metadataOnly = provider.MappingsContainer is null;
            if (metadataOnly)
            {
                // CUE4Parse reads the package name map, import map, export map,
                // and export bundle metadata before checking CanDeserialize.
                // Its constructor currently throws at that check when no .usmap
                // exists, even though the metadata needed by this viewer is ready.
                //
                // Supply an EMPTY mappings object only during package construction.
                // This lets CUE4Parse finish building its export metadata without
                // inventing any property layouts. Restore the real provider before
                // returning; this package must never be used to deserialize objects.
                var originalMappings = provider.MappingsContainer;
                provider.MappingsContainer = MetadataOnlyMappingsProvider.Instance;
                try
                {
                    package = provider.LoadPackage(virtualPath);
                }
                catch (MappingException mappingException)
                {
                    return InspectPackageHeaderOnly(provider, virtualPath, mappingException);
                }
                finally
                {
                    provider.MappingsContainer = originalMappings;
                }
            }
            else
            {
                try
                {
                    package = provider.LoadPackage(virtualPath);
                }
                catch (MappingException mappingException)
                {
                    return InspectPackageHeaderOnly(provider, virtualPath, mappingException);
                }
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

            var inspection = new PackageInspectionResult(
                package.Name,
                package.ArchiveName,
                !metadataOnly,
                DetectAssetKinds(exportTypes),
                exports,
                textureNames,
                staticMeshNames);

            return metadataOnly
                ? inspection with
                {
                    InspectionNote = "Export names and class metadata were read without a .usmap. UObject properties, textures, and meshes cannot be deserialized until compatible property mappings are supplied."
                }
                : inspection;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private sealed class MetadataOnlyMappingsProvider : ITypeMappingsProvider
    {
        public static MetadataOnlyMappingsProvider Instance { get; } = new();

        public TypeMappings? MappingsForGame { get; } = new();

        public void Load(string path, StringComparer? comparer = null) =>
            throw new NotSupportedException("Metadata-only mappings cannot load mapping files.");

        public void Load(byte[] bytes, StringComparer? comparer = null) =>
            throw new NotSupportedException("Metadata-only mappings cannot load mapping files.");

        public void Reload() { }
    }

    private static PackageInspectionResult InspectPackageHeaderOnly(
        DefaultFileProvider provider,
        string virtualPath,
        MappingException mappingException)
    {
        // Do not call IoPackage.GetIoPackageName here. That helper parses a
        // UE5 Zen package summary; it is not a generic header reader for UE4
        // IoStore packages. On UE4.26 packages it can read past the end of the
        // archive. Until a version-aware metadata reader is available, identify
        // the package from its virtual path and report the mapping limitation.
        var packageName = Path.GetFileNameWithoutExtension(virtualPath);
        var isLevel = string.Equals(
            Path.GetExtension(virtualPath), ".umap", StringComparison.OrdinalIgnoreCase);
        var note = isLevel
            ? "Level package identified from its virtual path only. Export names, classes, references, and properties could not be read because this cooked package requires compatible property mappings."
            : "Package identified from its virtual path only. Export names, classes, references, and properties could not be read because this cooked package requires compatible property mappings.";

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

            IPackage package;
            try
            {
                package = provider.LoadPackage(virtualPath);
            }
            catch (MappingException ex)
            {
                throw CreateMappingRequiredException(ex);
            }
            var mesh = FindExport<UStaticMesh>(package, item => string.Equals(item.Name.ToString(), meshName, StringComparison.OrdinalIgnoreCase));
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
            var package = LoadTexturePackage(provider, virtualPath);
            var textures = GetExports<UTexture>(package);
            if (textures.Length == 0)
                throw new InvalidOperationException(
                    "The package loaded, but it contains no supported UTexture exports.");

            var session = new ExportSession();
            foreach (var texture in textures)
                session.Add(texture);

            var results = await session.RunAsync(
                outputDirectory, CreateTextureExportOptions()).ConfigureAwait(false);
            var successful = results.Count(item => item.Success);
            if (successful == 0)
            {
                throw new InvalidOperationException(
                    $"CUE4Parse could not export any of the {textures.Length} texture(s). " +
                    "Check that the package has compatible property mappings and that its texture format is supported.");
            }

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
            var package = LoadTexturePackage(provider, virtualPath);
            var texture = FindExport<UTexture>(package, item => string.Equals(item.Name.ToString(), textureName, StringComparison.OrdinalIgnoreCase));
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
            var outputPath = result?.DiskFilePaths?.FirstOrDefault(File.Exists)
                ?? Directory.EnumerateFiles(
                    _previewDirectory, "*.png", SearchOption.AllDirectories).FirstOrDefault();

            if (outputPath is null)
            {
                throw new InvalidOperationException(
                    $"Texture '{texture.Name}' was loaded, but CUE4Parse did not produce a PNG file. " +
                    "The texture format may be unsupported, or its bulk image data may be unavailable.");
            }

            return outputPath;
        }
        catch (MappingException ex)
        {
            throw new InvalidOperationException(
                "This cooked package uses unversioned properties and cannot be deserialized without a compatible .usmap mapping file. " +
                "Select a mapping file in Unbinder's main window, then scan the archives again.", ex);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private static IPackage LoadTexturePackage(DefaultFileProvider provider, string virtualPath)
    {
        try
        {
            return provider.LoadPackage(virtualPath);
        }
        catch (MappingException ex)
        {
            throw new InvalidOperationException(
                "This cooked package uses unversioned properties and cannot be deserialized without a compatible .usmap mapping file. " +
                "Export names alone are not enough to reconstruct the texture object or its image data. " +
                "Select a mapping file in Unbinder's main window, then scan the archives again.",
                ex);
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
            var mesh = FindExport<UStaticMesh>(package, item => string.Equals(item.Name.ToString(), meshName, StringComparison.OrdinalIgnoreCase));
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

    private static T[] GetExports<T>(IPackage package) where T : UObject
    {
        try { return package.GetExports().OfType<T>().ToArray(); }
        catch (MappingException ex) { throw CreateMappingRequiredException(ex); }
    }

    private static T? FindExport<T>(IPackage package, Func<T, bool> predicate) where T : UObject
    {
        try { return package.GetExports().OfType<T>().FirstOrDefault(predicate); }
        catch (MappingException ex) { throw CreateMappingRequiredException(ex); }
    }

    private static InvalidOperationException CreateMappingRequiredException(MappingException innerException) =>
        new(
            "This cooked package uses unversioned properties and could not be decoded with the current mapping configuration. " +
            "Select a .usmap generated for this exact game build, then scan the archives again. " +
            "A mapping for the same Unreal Engine version may still be incompatible with a different game or release.",
            innerException);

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
