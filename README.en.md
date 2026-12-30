# XIVHeadless

[日本語](README.md) · English · [简体中文](README.zh-CN.md)

XIVHeadless runs the Windows version of FFXIV without creating the main game window. Once you enter the world, you can see your position and nearby enemies in a browser. If several clients are running, select a character to switch maps and event histories.

**The preview and map are read-only.** You still sign in through the XIVLauncher window. Character selection and movement require a separate tool. The [development guide](docs/windowless.md#dalamudmcpに接続する) explains how to use DalamudMCP with a source build.

## Start on Windows

Use Windows x64 and PowerShell 7. The installer does not support Steam accounts.
Download `XIVHeadless-Setup.exe` from [Releases](https://github.com/getsetmind/XIVHeadless/releases). Storage options are available starting with v0.1.0-beta.3.

1. Close FFXIV and XIVLauncher. Run `XIVHeadless-Setup.exe`.
2. Check the preselected option and confirm it.

   | What setup finds | Default behavior |
   | --- | --- |
   | An existing FFXIV installation | Share its data. You can also make a separate compact copy. |
   | No game detected | Install compact from scratch (experimental). If FFXIV is elsewhere, choose its folder instead. |
   | An existing XIVHeadless profile | Keep its storage mode and settings when updating. |

3. Open `XIVHeadless` from the Start menu and sign in manually through XIVLauncher. With shared data, choose **Switchable** to use `XIVHeadless Preview`. It updates every fifth frame.
4. Open `XIVHeadless Observe` and [view the map](http://127.0.0.1:17351/) on the same PC. Terrain requires a [local vnavmesh cache](docs/observer.md#現在地を確認する).

Closing or minimizing the preview stops frame transfers. Both display modes can limit game updates to 10 per second [while idle](docs/windowless.md#ヘッドレス起動とプレビュー).

**Compact is headless only and requires NTFS.** Use sharing if you want the preview or plan to keep FFXIV on this PC. Our compact copy required about 92 GiB free to start and used 66.42 GiB when complete.

For a fresh install, choose additional temporary storage for the patch files. Sign in to the one-time launcher and approve the download. We tested this route with synthetic patches. Live downloads and world entry using this route remain unverified. [Setup details](docs/windowless.md#初回セットアップ)

## After a game update

**Cancel update or repair prompts during normal launches.** Shared `sqpack` and `movie` files also belong to your regular game. Patching compact files in place invalidates the installation record.

Update the regular game if you have one, then close it and all XIVHeadless tools. Rename `%LOCALAPPDATA%\XIVHeadless\Desktop\Windowless` to an unused backup name and run setup again. Keep the backup until you have checked the [new profile](docs/windowless.md#ゲームを更新した後の再設定). To update just XIVHeadless, leave the profile in place and run the new installer.

## Testing on Mac

Download the Apple Silicon test build, `XIVHeadless-macOS.zip`, from [Releases](https://github.com/getsetmind/XIVHeadless/releases) or [build it on Windows](CONTRIBUTING.md#mac用の検証版を作る). You’ll need XIV on Mac and an up-to-date game on the same APFS volume as the dedicated clone. Game launch and world entry on a physical Mac remain unverified.

In the extracted `XIVHeadless` folder, run `./XIVHeadless.command check` and then `./XIVHeadless.command prepare`. Start with `./XIVHeadless.command switchable` or `./XIVHeadless.command fixed`. In a second terminal, run `./XIVHeadless.command verify` to check the game.

## Documentation in Japanese

- [Windows setup](docs/windowless.md) / [Mac setup](docs/macos.md) / [Map and CLI](docs/observer.md)
- [Build and test](CONTRIBUTING.md) / [Architecture](docs/architecture.md) / [Measurements](docs/results.md)
- [Create or resume a compact copy](docs/compact.md) / [Planned work](TODO.md)

[MIT](LICENSE) · [Download launcher changes under GPLv3](platform/windows/Download/COPYING) · [Third-party notices](THIRD_PARTY.md)
