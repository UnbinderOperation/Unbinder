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

        return new PackageInspectionResult(
            package.Name,
            package.ArchiveName,
            package.CanDeserialize,
            exports);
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
