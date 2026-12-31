# XIVHeadless

[English](README.md) · [日本語](README.ja.md) · 简体中文

XIVHeadless 可以在不创建游戏主窗口的情况下运行 Windows 版 FFXIV。
你仍需通过 XIVLauncher 手动登录。
进入游戏世界后，你可以在浏览器中查看角色位置和附近的敌人。

**在 Windows 上，建议搭配 [DalamudMCP](https://github.com/getsetmind/DalamudMCP) 使用。**
地图和预览窗口仅供查看。选择角色或与 NPC 对话时，请使用 DalamudMCP。
XIVHeadless 安装包不含此插件。请单独下载，并参考[开发版配置步骤（日文）](docs/windowless.md#dalamudmcpに接続する)。

## 在 Windows 上启动

需要 Windows x64 和 PowerShell 7。安装包不支持 Steam 账号。简体中文仅指界面语言。
请从 [Releases](https://github.com/getsetmind/XIVHeadless/releases) 下载 `XIVHeadless-Setup.exe`。

1. 关闭游戏和启动器，运行 `XIVHeadless-Setup.exe`。
2. 确认安装程序预选的数据存储方式。

   | 检测结果 | 默认操作 |
   | --- | --- |
   | 已安装原游戏 | 共享游戏数据。也可以选择创建独立的轻量副本 |
   | 未找到原游戏 | 全新安装轻量版（实验性）。如果原游戏在其他位置，可手动指定目录 |
   | 已安装 XIVHeadless | 更新时保留原有存储方式和配置 |

3. 从开始菜单打开 `XIVHeadless`，在 XIVLauncher 中手动登录。使用共享数据时，选择“可切换模式”即可打开 `XIVHeadless Preview`，每 5 帧更新一次。
4. 打开 `XIVHeadless Observe`，在本机浏览器中[查看地图](http://127.0.0.1:17351/)。显示地形需要[本地 vnavmesh 缓存](docs/observer.md#現在地を確認する)。

同时运行多个客户端时，在监控页面选择角色只会切换地图和事件记录。DalamudMCP 控制的游戏客户端不会随之切换。

关闭或最小化预览窗口后，画面传输会停止。两种启动模式都可以在[空闲时](docs/windowless.md#ヘッドレス起動とプレビュー)将游戏更新频率限制为每秒 10 次。

**轻量版仅支持完全无窗口模式，目标分区须为 NTFS。** 如果要使用预览或保留原游戏，建议共享数据。
从原游戏创建轻量副本时，实测开始前需约 92 GiB 可用空间，完成后占用 66.42 GiB。

全新安装时，请另选补丁的临时保存位置，在首次下载专用的 XIVLauncher 中手动登录并确认下载。
目前已用模拟补丁验证了安装和启动前检查。尚未验证从实际服务器下载和进入游戏世界。[安装详情](docs/windowless.md#初回セットアップ)

## 更新游戏

**日常启动时，如果专用启动器提示更新或修复，请取消。**
修改共享的 `sqpack` 和 `movie` 会影响原游戏。直接更新轻量版会导致文件与安装记录不符。

若有原游戏，请先通过平时使用的启动器更新游戏。关闭游戏、启动器和相关工具，将 `%LOCALAPPDATA%\XIVHeadless\Desktop` 下的 `Windowless` 重命名为未使用的备份名称，再次运行安装程序[创建新环境](docs/windowless.md#ゲームを更新した後の再設定)。确认新环境可用前请保留备份。仅更新 XIVHeadless 时，保留原目录并直接运行新版安装程序。

## 在 Mac 上测试

请从 [Releases](https://github.com/getsetmind/XIVHeadless/releases) 下载 Apple Silicon 测试版 `XIVHeadless-macOS.zip`，也可以[在 Windows 上从源码构建](CONTRIBUTING.md#mac用の検証版を作る)。
请先安装 XIV on Mac 并更新游戏。专用副本和原游戏必须位于同一个 APFS 卷上。
尚未在 Mac 实机上验证游戏启动和进入世界。

在解压后的 `XIVHeadless` 文件夹中打开终端，依次运行 `./XIVHeadless.command check` 和 `./XIVHeadless.command prepare`。
用 `./XIVHeadless.command switchable` 或 `./XIVHeadless.command fixed` 启动，再在另一个终端中运行 `./XIVHeadless.command verify` 检查游戏。

## 日文文档

- [Windows 安装和启动](docs/windowless.md) / [Mac 测试步骤](docs/macos.md) / [地图和命令行](docs/observer.md)
- [构建和测试](CONTRIBUTING.md) / [架构](docs/architecture.md) / [实测结果](docs/results.md)
- [创建轻量副本与中断后继续复制](docs/compact.md) / [待办事项](TODO.md)

[MIT 许可证](LICENSE) · [首次下载专用启动器的改动适用 GPLv3](platform/windows/Download/COPYING) · [第三方许可说明](THIRD_PARTY.md)
