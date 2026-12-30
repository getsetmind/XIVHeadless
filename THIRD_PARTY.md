# Third-party components

The Windows installer contains XIVHeadless, the renderer and the .NET runtimes for Observer, Preview and Compact. See `licenses/packages.csv` in the installed application for runtime versions and attribution.

- [ReShade 6.9.1](https://github.com/crosire/reshade/tree/564c6c1b0c5fe5861ce3adc3ce8573ef9ecd492a) provides the renderer and its setup program. See `ReShade-LICENSE.md` and `licenses/ReShade/` in the installation.
- [.NET](https://github.com/dotnet/runtime) license texts and available notices are grouped by package in `licenses/`.
- [XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher/tree/7caafa6066a9312eb661682efbb0ebfec015d8af) is a separate application under its [upstream license](https://github.com/goatcorp/FFXIVQuickLauncher/blob/7caafa6066a9312eb661682efbb0ebfec015d8af/LICENSE). The installer contains no launcher binary or upstream source archive. If the installed launcher lacks support for additional injector arguments, setup builds the runtime launcher from pinned upstream source with .NET 10 and NuGet. This build only sets package versions.
- A fresh compact install without a source game uses a separate, temporary download-only build. Its changes, patch reader and integration probe are licensed under GPLv3. The distribution includes the source and license in `build/Download`, along with the build script `build/Build-SurfaceLauncher.ps1`. The temporary build runs locally. It does not replace the user's launcher. Upstream dependencies have their own terms, including the [Xceed Community License](https://github.com/xceedsoftware/wpftoolkit/blob/master/license.md). Do not redistribute the local launcher binaries as part of an XIVHeadless release.
- [Dalamud](https://github.com/goatcorp/Dalamud), DalamudMCP and game data are not bundled.

The macOS test archive uses the same modified ReShade renderer and plugin. The archive includes `ReShade-LICENSE.md` and `licenses/ReShade/`. [XIV on Mac](https://github.com/marzent/XIV-on-Mac), Wine, [DXMT](https://github.com/3Shain/dxmt), Dalamud, FFXIVClientStructs and game files are supplied by the user's installation.

The Apple Silicon file helper is compiled from `platform/macos/clone.c` using [Zig](https://ziglang.org/download/). The archive includes `licenses/Zig-LICENSE.txt`.

The MIT license covers the independent XIVHeadless code. The download-only integration under `platform/windows/Download` and `tests/Installer/Queue` uses GPLv3. Third-party components retain their original terms.
