# Third-party components

The Windows installer contains XIVHeadless, the renderer and the .NET runtimes for Observer and Preview. See `licenses/packages.csv` in the installed application for runtime versions and attribution.

- [ReShade 6.9.1](https://github.com/crosire/reshade/tree/564c6c1b0c5fe5861ce3adc3ce8573ef9ecd492a) provides the renderer and its setup program. See `ReShade-LICENSE.md` and `licenses/ReShade/` in the installation.
- [.NET](https://github.com/dotnet/runtime) license texts and available notices are grouped by package in `licenses/`.
- [XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher/tree/7caafa6066a9312eb661682efbb0ebfec015d8af) is a separate application under its [upstream license](https://github.com/goatcorp/FFXIVQuickLauncher/blob/7caafa6066a9312eb661682efbb0ebfec015d8af/LICENSE). The installer contains no launcher binary or source archive. When the installed launcher lacks support for additional injector arguments, setup downloads the pinned upstream source and builds it locally with .NET 10 and NuGet. The build sets package versions without patching the source. Upstream dependencies have their own terms, including the [Xceed Community License](https://github.com/xceedsoftware/wpftoolkit/blob/master/license.md). Do not redistribute the local launcher build as part of an XIVHeadless release.
- [Dalamud](https://github.com/goatcorp/Dalamud), DalamudMCP and game data are not bundled.

The MIT license in this repository covers the independent XIVHeadless code. Third-party components retain their original terms.
