# Components and notices

XIVHeadless's independent code is MIT licensed. The following components retain their own licenses.

| Component | Source | Use |
| --- | --- | --- |
| XIVLauncher | [FFXIVQuickLauncher at 7caafa6](https://github.com/goatcorp/FFXIVQuickLauncher/tree/7caafa6066a9312eb661682efbb0ebfec015d8af) | Dedicated launcher, modified with the GPLv3 patch and dependency overrides in `launcher/`. |
| ReShade | [ReShade 6.9.1](https://github.com/crosire/reshade/tree/564c6c1b0c5fe5861ce3adc3ce8573ef9ecd492a) | Renderer and setup program. See [upstream license](https://github.com/crosire/reshade/blob/564c6c1b0c5fe5861ce3adc3ce8573ef9ecd492a/LICENSE.md). |
| .NET | [dotnet/runtime](https://github.com/dotnet/runtime) | Runtime for the launcher, observer and preview. |
| Dalamud | [Dalamud](https://github.com/goatcorp/Dalamud) | Plugin host and development references, supplied separately. |

The installer includes the upstream launcher and renderer notices as
`XIVLauncher-LICENSE.txt` and `ReShade-LICENSE.md`. The launcher also ships
aria2 notices in its Resources directory. The installer does not contain
FFXIV game data, user profiles, or DalamudMCP.

This inventory is not a complete license audit of transitive dependencies.
Before publishing a binary release, check its actual contents, include the
applicable notices and provide the corresponding modified launcher source
and build instructions for that release.
