# XIVLauncher modifications

The changes in this directory are licensed under [GPL-3.0-only](LICENSE).
The patch adds display settings to a separate XIVLauncher build. The MSBuild
targets select package versions for this build. Upstream files retain their
original copyright and license notices.

- [Upstream source at the pinned revision](https://github.com/goatcorp/FFXIVQuickLauncher/tree/7caafa6066a9312eb661682efbb0ebfec015d8af)
- [Display patch](LauncherDisplay.patch)
- [Dependency overrides](SurfacePackages.targets)
- [Build script](../build/Build-SurfaceLauncher.ps1)

Run `./build/Build-SurfaceLauncher.ps1 -WithDisplay` from the repository root.
The script checks the source revision and compares the applied changes against
the patch. The working tree is under `artifacts/DisplayLauncherSource`.
Keep the corresponding source, build scripts and license notices with each
binary release. The patch alone is not a complete source archive.
