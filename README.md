# Unbinder

**Unbind the Impossible.**

Unbinder is a Windows desktop tool for browsing Unreal Engine archives and packages, inspecting assets, previewing textures, and exploring static meshes. Built with C#/.NET and CUE4Parse, it aims to make supported Unreal content easier to inspect and extract for legitimate modding, development, and research workflows.

<sub>Early access · Open source · Windows x64</sub>

Unbinder is a public, open-source Windows application built with C#/.NET, [CUE4Parse](https://github.com/FabianFG/CUE4Parse), and CUE4Parse-Conversion. It focuses on browsing supported Unreal archives, inspecting packages, and exporting supported assets.

## Current status

Early access / active development. Archive browsing, package inspection, CSV reports, and initial PNG texture preview/export workflows are implemented. Compatibility and asset coverage still need testing against real projects and game builds; this is not production-ready.

### Initial capabilities
- Select a local Unreal game directory.
- Choose an Unreal Engine version profile.
- Initialize CUE4Parse against the selected directory.
- Browse and search the virtual file paths discovered by the provider.
- Surface parser errors instead of silently reporting a successful scan.

### Planned
- PAK and IoStore directory browsing and archive diagnostics.
- Package inspection and asset type classification.
- Texture decoding and preview.
- Static and skeletal mesh preview/export.
- Blender-friendly export workflows.
- MacOS Support

## Requirements
- Windows 10/11 x64
- .NET 10 SDK (for development)
- Visual Studio 2026 or another .NET 10-compatible IDE

## Build
```powershell
dotnet restore Unbinder.sln
dotnet build Unbinder.sln -c Release
dotnet run --project src/Unbinder.App/Unbinder.App.csproj
```

## Important notes
- Unbinder only reads files in directories the user explicitly selects.
- Some game archives are encrypted. The application does not obtain or distribute encryption keys. If a game requires a key, users must provide one they are authorized to use in a future supported workflow.
- Package compatibility depends on the selected Unreal Engine version and CUE4Parse support.
- Do not redistribute proprietary game assets. Respect the game's terms and applicable law.

## Privacy

Unbinder does not collect personal information, use analytics or advertising, or upload user-selected files to Unbinder servers. See the [Privacy Policy](PRIVACY.md) for details.

## Third-party software
Unbinder uses [CUE4Parse](https://github.com/FabianFG/CUE4Parse), licensed under Apache-2.0. See its repository for dependency notices and license details.

## License
The Unbinder source code is licensed under the MIT License. Third-party dependencies retain their own licenses.
