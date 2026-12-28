# XIVHeadless

[日本語](README.md) · [English](README.en.md) · 简体中文

XIVHeadless 可以在 Windows 上启动 FFXIV，全程无需创建游戏窗口。登录后，在浏览器里打开本地地图就能查看角色位置和附近的敌人。多开时，选中角色即可切换地图和事件记录。

想看游戏画面时，从开始菜单打开 `XIVHeadless Preview`。预览每 5 帧更新一次，关闭或最小化预览窗口后就会停止渲染。

预览窗口只能查看画面，无法向游戏发送鼠标或键盘输入。要选择角色或移动，请使用开发版并单独配置 [DalamudMCP](docs/windowless.md#dalamudmcpに接続する)。

关闭预览后，角色在正常状态下保持静止时，游戏每秒最多更新 10 次。移动角色或打开预览即可解除限制。将 `xh.cmd --pid 12345 off` 中的 12345 换成游戏进程的 PID 后运行，即可停用自动暂停，直到插件重新加载。

## 首次启动

需要 Windows x64、PowerShell 7 和已更新到最新版本的 FFXIV。安装包不支持 Steam 账号。简体中文仅指界面语言。

1. 关闭游戏和平时使用的启动器，从 [Releases](https://github.com/getsetmind/XIVHeadless/releases) 下载并运行 `XIVHeadless-Setup.exe`。如果提示选择目录，请选择包含 `boot` 和 `game` 的文件夹。
2. 从开始菜单打开 `XIVHeadless`，选择启动模式后在 XIVLauncher 中手动登录。默认使用“可切换模式”，可以随时打开预览。
3. 启动 `XIVHeadless Observe`，在浏览器中[打开地图](http://127.0.0.1:17351/)。右上角可以切换显示语言。

如果不需要预览，可在登录前在 XIVHeadless 中选择“完全无窗口模式”。切换模式后需要重启游戏。

## 启动器与更新

安装程序会优先使用电脑上兼容的 [XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher)。如果没有兼容版本，安装程序会下载上游源码并在本机编译。首次安装需要联网，可能需要几分钟。若没有 .NET 10 SDK，还会临时下载约 290 MiB 的 SDK。专用配置保存在 `%LOCALAPPDATA%\XIVHeadless\Desktop` 下。

**如果专用启动器提示更新或修复，请取消。** 专用客户端与原游戏共用 `movie` 和 `sqpack` 目录。请通过平时使用的启动器更新游戏，然后重新创建专用环境。

日文文档 · [地图和命令行](docs/observer.md) · [构建方法](CONTRIBUTING.md) · [架构](docs/architecture.md) · [实测结果](docs/results.md)

XIVHeadless 的独立原创代码采用 [MIT 许可证](LICENSE)。另见[第三方许可说明](THIRD_PARTY.md)。
