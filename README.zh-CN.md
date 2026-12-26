# XIVHeadless

[日本語](README.md) · [English](README.en.md) · 简体中文

XIVHeadless 可以在 Windows 上启动 FFXIV，全程无需创建游戏窗口。登录后，在浏览器里打开本地地图就能查看角色位置和附近的敌人。多开时，选中角色即可切换地图和事件记录。

想看游戏画面时，从开始菜单打开 `XIVHeadless Preview`。预览每 5 帧更新一次，关闭或最小化预览窗口后就会停止渲染。

预览窗口只能查看画面，无法向游戏发送鼠标或键盘输入。要选择角色或移动，请使用开发版并单独配置 [DalamudMCP](docs/windowless.md#dalamudmcpに接続する)。

## 首次启动

需要 Windows x64、PowerShell 7 和已更新到最新版本的 FFXIV。安装包不支持 Steam 账号。简体中文仅指界面语言。

1. 关闭游戏和平时使用的启动器，运行 `XIVHeadless-Setup.exe`。如果提示选择目录，请选择包含 `boot` 和 `game` 的文件夹。
2. 从开始菜单打开 `XIVHeadless`，手动登录。默认使用“可切换模式”，可以随时打开预览。
3. 启动 `XIVHeadless Observe`，在浏览器中[打开地图](http://127.0.0.1:17351/)。右上角可以切换显示语言。

如果不需要预览，可在登录前进入启动器的游戏设置，在 XIVHeadless 下选择“完全无窗口模式”。切换模式后需要重启游戏。

## 启动器与更新

安装包内含基于 [goatcorp/XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher) 修改的专用启动器，增加了 XIVHeadless 显示设置。安装包不含 Square Enix 官方启动器。专用配置保存在 `%LOCALAPPDATA%\XIVHeadless\Desktop` 下。

**如果专用启动器提示更新或修复，请取消。** 专用客户端与原游戏共用 `movie` 和 `sqpack` 目录。请通过平时使用的启动器更新游戏，然后重新创建专用环境。

日文文档 · [地图和命令行](docs/observer.md) · [构建方法](CONTRIBUTING.md) · [架构](docs/architecture.md) · [实测结果](docs/results.md)

XIVHeadless 的独立原创代码采用 [MIT 许可证](LICENSE)，XIVLauncher 修改部分采用 [GPLv3](launcher/LICENSE)。另见[第三方许可说明](THIRD_PARTY.md)。
