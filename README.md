# XIVHeadless

English · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

XIVHeadless runs the Windows client for Final Fantasy XIV (FFXIV) without opening the main game window.
You still sign in through XIVLauncher. Once you enter the world, you can see your position and nearby enemies on a map in your browser.

The map and preview are read-only. On Windows, we recommend running [DalamudMCP](https://github.com/getsetmind/DalamudMCP) alongside XIVHeadless to select your character and talk to NPCs.
The Windows installer doesn't include the plugin. Our [DalamudMCP setup guide](#using-dalamudmcp-on-windows) uses a source build of XIVHeadless.

## Start on Windows

You'll need Windows x64 and PowerShell 7. The installer doesn't support Steam accounts.
Download [`XIVHeadless-Setup.exe`](https://github.com/getsetmind/XIVHeadless/releases), close FFXIV and XIVLauncher, then run the installer.

| What setup finds | Default storage choice |
| --- | --- |
| FFXIV is installed | Share the existing game data. You can also make a separate compact copy. |
| Setup can't find FFXIV | Install a compact copy from scratch (experimental). If FFXIV is elsewhere, select the folder that contains `boot` and `game`. |
| You're updating XIVHeadless | Keep your profile and storage settings. |

If you also play FFXIV normally, choose **Share existing game data**. You avoid a second copy and can use the preview.

1. Open `XIVHeadless` from the Start menu. With shared data, choose **Switchable** for a preview or **Headless only** to run without one. Sign in through XIVLauncher.
2. Start `XIVHeadless Observe` and open [the map](http://127.0.0.1:17351/) on the same PC. To see terrain, you'll need a [local vnavmesh cache](docs/observer.md#現在地を確認する).
3. In Switchable mode, open `XIVHeadless Preview` to see every fifth frame. Close or minimize the preview to stop sending frames.

Both modes can limit game updates to 10 per second [while idle](docs/windowless.md#ヘッドレス起動とプレビュー).

### Compact storage

Compact copies require NTFS and don't support the preview. In [our test](docs/compact.md#ディスク使用量), creating one from an existing installation required about 92 GiB of free space. The finished game data used 66.42 GiB.

A fresh install also needs temporary space for the patches. Choose a location, sign in to the download launcher and approve the initial download.
We tested [this installation method](docs/windowless.md#通常版がない場合) with synthetic patches. We haven't yet downloaded live patches or entered the world with a client installed this way.

## Using DalamudMCP on Windows

XIVHeadless uses its own Dalamud profile. Plugins from your regular FFXIV installation won't load here.

Follow the [Windows build instructions (in Japanese)](docs/windowless.md#開発環境での再現) through `Build-SurfaceLauncher.ps1`.
Download `latest.zip` from [DalamudMCP releases](https://github.com/getsetmind/DalamudMCP/releases) and extract it. Keep the `server` folder next to `DalamudMCP.dll`.

Replace the `New-Trial.ps1` command in the build instructions with the one below. Run it from the repository root with the path to your DLL.
If `%LOCALAPPDATA%\XIVHeadless\Windowless` already exists, the script stops without changing that profile.

```powershell
./tools/New-Trial.ps1 -Windowless -McpDll "C:\Plugins\DalamudMCP\DalamudMCP.dll"
```

Start `XIVHeadless.cmd` and sign in. At the title screen, connect your MCP client to the game. Use this command for the client's stdio server, adjusting the path to your checkout.

```powershell
pwsh -NoProfile -NonInteractive -File "C:\Projects\XIVHeadless\tools\Serve-TrialMcp.ps1"
```

Call `get_session_state` to check the connection. DalamudMCP allows reads by default. In the plugin settings, allow only the actions you need.
The [permission examples](docs/windowless.md#dalamudmcpに接続する) use a development build of DalamudMCP.

If you run several clients, the character picker changes which map and event history you see. [The MCP connection](tools/Serve-TrialMcp.ps1) stays with the original game session.

## After a game update

**Cancel any request to update or repair FFXIV when you launch it through XIVHeadless.**
Changes to shared `sqpack` and `movie` files affect your regular installation. Patching a compact copy in place breaks its startup checks.

1. Close the game and all XIVHeadless tools. If you have a regular installation, update it through your usual launcher and close the launcher.
2. Open `%LOCALAPPDATA%\XIVHeadless\Desktop` and rename `Windowless` to an unused name such as `Windowless-backup`.
3. Run setup again. Keep the backup until you've checked the [new profile](docs/windowless.md#ゲームを更新した後の再設定).

If you're only updating XIVHeadless, leave `Windowless` in place and run the new installer.

## Testing on Mac

Download [`XIVHeadless-macOS.zip`](https://github.com/getsetmind/XIVHeadless/releases) for Apple Silicon or [build it on Windows](CONTRIBUTING.md#mac用の検証版を作る).
You'll need XIV on Mac and an up-to-date game. Keep the clone on the same APFS volume as the original.
We haven't verified game launch or world entry on a physical Mac.

In the extracted `XIVHeadless` folder, run these commands in Terminal.

```sh
./XIVHeadless.command check
./XIVHeadless.command prepare
./XIVHeadless.command switchable
```

Use `fixed` in place of `switchable` if you don't need the preview. In a second terminal, run `./XIVHeadless.command verify` from the same folder.

## Documentation in Japanese

- [Windows setup](docs/windowless.md) / [Mac setup](docs/macos.md) / [Map and CLI](docs/observer.md)
- [Build and test](CONTRIBUTING.md) / [Architecture](docs/architecture.md) / [Measurements](docs/results.md)
- [Create or resume a compact copy](docs/compact.md) / [Planned work](TODO.md)

[MIT](LICENSE) · [Download launcher changes under GPLv3](platform/windows/Download/COPYING) · [Third-party notices](THIRD_PARTY.md)
