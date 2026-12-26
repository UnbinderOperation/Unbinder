# Unbinder

**Unbind the Impossible.**

Unbinder is a desktop tool for browsing Unreal Engine archives and packages, inspecting assets, previewing textures, and exploring static meshes. Built with C#/.NET and CUE4Parse, it aims to make supported Unreal content easier to inspect and extract for legitimate modding, development, and research workflows.

<sub>Early access · Open source · Windows and macOS development</sub>

Unbinder is a public, open-source application built with C#/.NET, CUE4Parse, and CUE4Parse-Conversion. The Windows edition currently uses WPF. The macOS edition is being built with Avalonia over a shared .NET Core library so the same workflows and terminology can be maintained across platforms.

## Current status

Early access / active development. Archive browsing, package inspection, CSV reports, and initial PNG texture preview/export workflows are implemented in the Windows edition. The macOS edition currently has its first cross-platform browser shell and is being ported feature by feature. Compatibility and asset coverage still need testing against real projects and game builds; this is not production-ready.

### Initial capabilities
- Select a local Unreal game directory.
- Choose an Unreal Engine version profile.
- Initialize CUE4Parse against the selected directory.
- Browse and search the virtual file paths discovered by the provider.
- Inspect package metadata when supported by the selected mappings.

### Planned
- Match Windows texture preview and export workflows.
- Port static mesh preview and material inspection.
- Port themes, profiles, localization, and export reports.
- Add native macOS integration and platform-appropriate visual materials.

## Requirements

### Windows
- Windows 10/11 x64
- .NET 10 SDK (for development)

### macOS
- macOS with Apple Silicon or Intel support to be validated
- .NET 10 SDK (for development)

## Build

Run dotnet restore Unbinder.sln followed by dotnet build Unbinder.sln -c Release.

The Windows WPF application is in src/Unbinder.App. The cross-platform Avalonia desktop application is in src/Unbinder.Desktop.

## Important notes
- Unbinder only reads files in directories the user explicitly selects.
- Some game archives are encrypted. The application does not obtain or distribute encryption keys. If a game requires a key, users must provide one they are authorized to use in a future supported workflow.
- Package compatibility depends on the selected Unreal Engine version and CUE4Parse support.
- Do not redistribute proprietary game assets. Respect the game's terms and applicable law.

## Privacy

Unbinder does not collect personal information, use analytics or advertising, or upload user-selected files to Unbinder servers. See PRIVACY.md for details.

## Third-party software

Unbinder uses CUE4Parse, licensed under Apache-2.0. See its repository for dependency notices and license details.

## License

The Unbinder source code is licensed under the MIT License. Third-party dependencies retain their own licenses.
