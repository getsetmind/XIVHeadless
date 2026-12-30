# 開発と検証

Windows x64のPowerShell 7で、リポジトリ直下から実行します。[設計と変更箇所](docs/architecture.md) を先に確認すると、関連するプロジェクトを絞り込めます。

## ゲームなしで確認する

.NET 10 SDK と Node.js 24 を用意します。

```powershell
./build/Check.ps1
```

PowerShell の構文と起動前の設定を確認し、Observer、Preview、Compact をビルドします。
続いて [保存方法の判定](tests/Installer/Test-DataMode.ps1)、C# のテスト、[CLI の引数チェック](tests/Observer/Test-Arguments.ps1)、地図のモデルテストを実行します。
出力は `artifacts/check` に分離します。
Lumina があれば会話テキストのテスト、Dalamud があれば静止中の状態判定のテストも実行します。
GitHub Actionsでも同じスクリプトを使います。

C#のテストは [Program.cs](tests/Program.cs) から実行します。
変更に合わせて [通信](tests/ProtocolTests.cs)、[描画](tests/Rendering)、[観測画面](tests/Observer)、[軽量コピー](tests/Compact) の各テストにケースを追加してください。

観測画面の表示を変更したときは `./tools/Test-Web.ps1` も実行します。
npmでテスト用の依存パッケージを `artifacts/view-test` にインストールし、サンプルデータで地図の描画と画面の切り替えを確認します。

実際のゲームデータを使う検証は [軽量コピーの作成と照合](docs/compact.md) を参照してください。

### 軽量コピーの中断と復帰

`Check.ps1` はNTFS上のテスト用ファイルを使って、入力の変更、データ破損、途中からの再開を検査します。
`Build-Windowless.ps1` と `Build-SurfaceLauncher.ps1` を実行済みなら、PowerShellから起動前検査まで通すテストも使えます。

```powershell
./tests/Compact/Test-Trial.ps1
```

このテストは `artifacts` に2つの小さな専用環境を作ります。更新用のコピーで読み取りエラーを起こし、再開後に前のコピーと新しいコピーを検査します。
最後に新しいコピーのファイルを1つ変更し、そちらだけが検査で止まることを確認します。ゲームやランチャーは起動しません。

## プラグインをビルドする

Dalamudの開発用DLLを用意します。既定の参照先は `%APPDATA%\XIVLauncher\addon\Hooks\dev` です。別の場所を使う場合は、DLLがあるディレクトリを `DALAMUD_HOME` に指定してください。

```powershell
dotnet build XIVHeadless.slnx -c Release
dotnet run --project tests -c Release
```

## Mac用の検証版を作る

Windows x64で、上記のDalamud開発用DLLに加えてGit、Visual Studio 2022 C++ ビルドツール、Windows SDK、Python 3と `py` ランチャー、[Zig](https://ziglang.org/download/) を用意します。
Apple Silicon用の `xiv-clone` はZig 0.15.2のCコンパイラでビルドしました。PATHにないときは `Build-Mac.ps1 -Zig` に `zig.exe` のパスを指定します。

```powershell
./packaging/Build-Mac.ps1
./tools/Test-Surface.ps1 -Texture -Exercise
./tools/Test-Surface.ps1 -Direct -Exercise
./tools/Test-MacPackage.ps1
```

出力は `artifacts/XIVHeadless-macOS.zip` です。
`-Texture` はWindowsのGPUで描画停止と再開、別プロセスへの画像転送を検査します。
`-Direct` は同じビルドのDLLをWARPで検査します。どちらも既存の専用環境のDLLを置き換えません。
テストアプリを実際のゲームとして誤認しないことも確認します。
`Test-MacPackage.ps1` はZIPを展開し、テストアプリでワールド判定と30秒間の計測を行います。
固定、切替でプレビューを閉じた状態、切替でプレビューを開いた状態の3通りを試します。
Mac上での動作確認には [XIV on Macの検証手順](docs/macos.md) を使います。

起動スクリプトのテストは、macOSかLinuxでCコンパイラとPython 3を用意し、`python3 tests/macos/test_launch.py` を実行します。
macOSではAPFS上で実行してください。Linuxでは4 KiB以下のテストデータ専用の代替関数を使い、APFSの複製そのものは検査しません。
一時フォルダーにテスト用のランチャーとゲームファイルを作るため、XIV on MacもFFXIVも不要です。

## インストーラーを作る

追加で Git、Visual Studio 2022 C++ ビルドツール、Windows SDK、.NET Framework 4.8、Python 3 と Windows 用の `py` ランチャーを使います。依存ソースは初回ビルド時に取得します。専用のゲームとランチャーを終了してから実行してください。

```powershell
./build/Build-Windowless.ps1
./tools/Test-TrialProfile.ps1
./packaging/Build-Installer.ps1
```

出力先は `artifacts/XIVHeadless-Setup.exe` です。標準パスにFFXIVがあるPCでは、以下のコマンドで一時フォルダーにインストールし、ゲームを起動せずに検査できます。テスト環境は一時フォルダーに残ります。

```powershell
./artifacts/XIVHeadless-Setup.exe --test
```

ランチャーのバイナリは配布しません。起動用のランチャーは既存の XIVLauncher が非対応の場合にビルドします。パッチの初回取得には別のビルドを使います。
開発用プロファイルで起動する場合は `./build/Build-SurfaceLauncher.ps1` を実行してください。

### 初回の保存方法を検査する

`./build/Check.ps1`、`./build/Build-SurfaceLauncher.ps1`、`./packaging/Build-Installer.ps1` を実行した後、以下を実行します。
ランチャーのビルドにはネットワーク接続が必要です。テストには合成したゲームデータとパッチを使い、ログイン画面は開きません。

```powershell
$build = Get-ChildItem artifacts -Directory -Filter 'installer-*' |
    Where-Object { Test-Path -LiteralPath "$($_.FullName)/app.zip" } |
    Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
$payload = Join-Path $build.FullName 'Payload'
$tools = Join-Path $PWD ('artifacts/Download-' + [guid]::NewGuid())
./build/Build-SurfaceLauncher.ps1 -Destination $tools `
    -DownloadSources "$PWD/platform/windows/Download" `
    -CompactDll "$payload/App/artifacts/SurfaceTrial/Compact/XIVHeadless.Compact.dll"
./tests/Installer/Test-InstallData.ps1 -Payload $payload -DownloadTools $tools
```

[インストールテスト](tests/Installer/Test-InstallData.ps1)は、共有、軽量コピーの中断と再開、元の通常版がない状態での更新、パッチからの新規作成を検査します。
パッチが破損していると作成を止め、正しいファイルに戻すと通常版から変換したものと同じデータができることも確認します。
取得用のビルドを省く場合は `-DownloadTools` を外すと、通常版を使うテストだけ実行できます。

### 上書き更新と復元を検査する

異なる描画DLLを含む2回分のビルド出力を使います。
`./build/Check.ps1` と `./build/Build-SurfaceLauncher.ps1` が完了した状態で、それぞれの `artifacts/installer-*/Payload` を指定してください。

```powershell
./tests/Installer/Test-Upgrade.ps1 -PreviousPayload $previous -Payload $next
```

テストは一時環境にコピーした更新用のプラグインを外し、起動前検査を失敗させます。
旧アプリ、描画DLL、設定が復元されたことをハッシュで確認してから、プラグインを戻して更新を再試行します。
実際のインストール先とゲームのアカウントは使いません。

## 変更を提出する前に

- 不具合修正には再現条件と、修正前に失敗するテストを添えてください。
- 描画を変更した場合は [実機検証](docs/results.md) を参考に、モード、時間、比較条件、測定できなかった項目を記録してください。
- 認証情報、キャラクター名、会話、ローカルパスを含むログやプロファイルはコミットしないでください。
- [外部ライブラリの条件](THIRD_PARTY.md) と配布対象を確認してください。
