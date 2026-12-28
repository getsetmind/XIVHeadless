# XIVHeadless

[日本語](README.md) · English · [简体中文](README.zh-CN.md)

XIVHeadless runs the Windows FFXIV client without a game window. Open the local map in a browser to see your character and nearby enemies. If you run several clients, select a character to switch between their maps and event histories.

To see the game, open `XIVHeadless Preview` from the Start menu. The preview updates once every five frames. Close or minimize it to stop rendering again.

The preview is read-only. It doesn’t forward mouse clicks or keystrokes. For character selection and movement, set up [DalamudMCP](docs/windowless.md#dalamudmcpに接続する) separately with the development build.

With the preview closed, the game caps updates at 10 per second while your character is standing idle. Moving or opening the preview lifts the cap. Run `xh.cmd --pid 12345 off` with your game PID to disable automatic pauses until the plugin reloads.

## First launch

You’ll need Windows x64, PowerShell 7 and an up-to-date copy of FFXIV. The packaged build doesn’t support Steam accounts.

1. Close FFXIV and your usual launcher. Run `XIVHeadless-Setup.exe` from [Releases](https://github.com/getsetmind/XIVHeadless/releases). If prompted, select the folder containing `boot` and `game`.
2. Open `XIVHeadless` from the Start menu, choose a mode and sign in through XIVLauncher. The default **Switchable** mode lets you open the preview at any time.
3. Start `XIVHeadless Observe` and [open the map](http://127.0.0.1:17351/). Use the language menu in the upper right to change the display language.

If you never need a preview, choose **Headless only** in XIVHeadless before signing in. Changing modes requires restarting the game.

## Launcher and updates

Setup uses an existing compatible [XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher). Otherwise it downloads the upstream source and builds it locally. This can take several minutes and requires internet access. Without .NET 10 SDK, setup downloads a temporary SDK (about 290 MiB). The dedicated profile lives under `%LOCALAPPDATA%\XIVHeadless\Desktop`.

**Cancel any update or repair prompt in the dedicated launcher.** The client shares `movie` and `sqpack` with your regular installation. Update FFXIV through your usual launcher, then recreate the dedicated environment.

Documentation in Japanese · [Map and CLI](docs/observer.md) · [Build instructions](CONTRIBUTING.md) · [Architecture](docs/architecture.md) · [Measurements](docs/results.md)

The independent XIVHeadless code uses the [MIT license](LICENSE). See [third-party notices](THIRD_PARTY.md).
