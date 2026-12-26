# XIVLauncher modifications

The changes in this directory are licensed under [GPL-3.0-only](LICENSE).
On 2026-12-26 the XIVHeadless project added display settings to XIVLauncher
and replaced the Xceed input with a standard WPF text box. The MSBuild
targets select package versions for this build. Upstream files retain their
original copyright and license notices.

- [Upstream source at the pinned revision](https://github.com/goatcorp/FFXIVQuickLauncher/tree/7caafa6066a9312eb661682efbb0ebfec015d8af)
- [Display patch](LauncherDisplay.patch)
- [Dependency overrides](SurfacePackages.targets)
- [Build script for the source archive](Build-Source.ps1)

In the extracted XIVLauncher-Source.zip, run `./launcher/Build-Source.ps1` with
PowerShell 7 and .NET 10 SDK on Windows x64. Output goes to `out/`. Steam
native libraries and the optional aria2 executable are excluded.

In the XIVHeadless checkout, run `./build/Build-SurfaceLauncher.ps1 -Distribution` from the repository root.
The script checks the source revision and compares the applied changes against
the patch. The working tree is under `artifacts/DisplayLauncherSource-<patch hash>`.
Keep the corresponding source, build scripts and license notices with each
binary release. The patch alone is not a complete source archive.
