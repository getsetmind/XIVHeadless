# Components and notices

XIVHeadless's independent code is MIT licensed. The following components retain their own licenses.

| Component | Source | Use |
| --- | --- | --- |
| XIVLauncher | [FFXIVQuickLauncher at 7caafa6](https://github.com/goatcorp/FFXIVQuickLauncher/tree/7caafa6066a9312eb661682efbb0ebfec015d8af) | Dedicated launcher, modified with the GPLv3 patch and dependency overrides in `launcher/`. |
| ReShade | [ReShade 6.9.1](https://github.com/crosire/reshade/tree/564c6c1b0c5fe5861ce3adc3ce8573ef9ecd492a) | Renderer and setup program. See [upstream license](https://github.com/crosire/reshade/blob/564c6c1b0c5fe5861ce3adc3ce8573ef9ecd492a/LICENSE.md). |
| .NET | [dotnet/runtime](https://github.com/dotnet/runtime) | Runtime for the launcher, observer and preview. |
| Dalamud | [Dalamud](https://github.com/goatcorp/Dalamud) | Plugin host and development references, supplied separately. |

The distribution installer includes the modified launcher source and build instructions in `XIVLauncher-Source.zip`. The upstream licenses are `XIVLauncher-LICENSE.txt` and `ReShade-LICENSE.md`. `licenses/packages.csv` identifies the exact runtime dependencies from the three .NET manifests. License texts and available notices are grouped by package and version. The renderer notices are under `licenses/ReShade/`.

The distribution target excludes Xceed Extended WPF Toolkit, the Steam native libraries and the optional aria2 executable. The managed Facepunch Steamworks wrapper remains. Never substitute a development publish directory when preparing a distribution installer. FFXIV data, user profiles and DalamudMCP are not bundled.

For packages with legacy license URLs the build uses the following upstream notices or package author declarations. These are attribution sources, not a guarantee that the current upstream revision matches every historical release.

- [CredentialManager](https://github.com/AdysTech/CredentialManager/blob/master/LICENSE), [Dragablz](https://github.com/ButchersBoy/Dragablz/blob/master/LICENSE), [Cecil](https://github.com/jbevain/cecil/blob/master/LICENSE.txt), [SharedMemory](https://github.com/justinstenning/SharedMemory/blob/main/LICENSE.md), [Facepunch.Steamworks](https://github.com/Facepunch/Facepunch.Steamworks/blob/master/LICENSE).
- [Apache License 2.0](https://www.apache.org/licenses/LICENSE-2.0.txt) for Castle.Core and packages declaring Apache-2.0.
- The [Config.Net author statement](https://www.nuget.org/packages/Config.Net/5.2.1) covers all Config.Net binaries and NuGet packages under MIT. The original 4.14.23 license link no longer resolves. Version-specific attribution comes from the package metadata.

Inspect the generated inventory again when updating dependencies. This inventory does not certify rights in upstream branding, embedded artwork or separately installed software.
