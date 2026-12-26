# テスト起動と復旧の手順

> 旧方式の検証用です。初めて使う場合は [README](../README.md) を参照してください。旧式の入場・終了操作は現在の DalamudMCP では使えません。

**先に通常の環境でゲームが動くことを確認してください。**
最初に試すモードはSwitchです。
ログイン時とキャラクター選択時は通常どおり映像を表示し、ワールドに入った後で描画を切り替えられます。
NULLモードは起動時の初期化でエラーが起きています。

ゲーム用ウィンドウを作らない実験は、[Windowless専用の環境と手順](windowless.md)を使います。

## 構成

テスト用フォルダの既定値は `%LOCALAPPDATA%\XIVHeadless\Trial` です。
`Client` に起動ファイル、`Profile` にXIVLauncherとDalamudのテスト設定を置きます。
通常のXIVLauncherのアカウント情報はコピーしません。
ゲーム本体のユーザー設定は共有される場合があります。

`Client\game\sqpack` と `Client\game\movie` は元のゲームデータを指すディレクトリジャンクションです。
リンク先のデータは共有されます。
**テスト環境で更新、修復、アンインストールは実行しないでください。**
更新が必要な場合はキャンセルし、通常環境で更新してからテスト環境を新しく作ります。

## 既に作成済みの環境で試す

通常のFF14とランチャーを閉じてから、ルートの `legacy/Switch.cmd` を実行します。
テスト用ライブラリの更新が必要なら、前回の記録と照合してからテスト環境に適用します。
同じアカウントの二重ログインを避けてください。

PowerShell 7で実行する場合は次のコマンドを使います。

```powershell
.\tools\Start-Switch.ps1
```

### ログイン

テスト用XIVLauncherの自動ログイン設定に従います。
設定画面を開くときは、普段用のゲームとランチャーを終了してから `legacy/TrialSettings.cmd` を実行します。
これは `.\tools\Start-Switch.ps1 -ManualLogin` と同じ動作です。
[XIVLauncher 7.0.20](https://github.com/goatcorp/FFXIVQuickLauncher/blob/11dcdceaf9d119eb6a3f7aea0c3669f35fa48f97/src/XIVLauncher/Windows/MainWindow.xaml.cs) の手動起動は自動ログインを設定上もオフにします。
元に戻すには、次回ログインするときに「自動的にログイン」を選びます。
OTPが求められたら、テスト用XIVLauncherに直接入力します。
このプロジェクトではパスワードや認証コードの入力、保存、転送は行いません。

スマホ連携を使う場合は、XIVLauncherの歯車から「ゲーム」を開き、「XL Authenticator app/OTPマクロのサポートを有効化」を選び、右下の「設定を保存」を押します。
普段用とテスト用の設定は別です。各プロファイルで有効にしてください。
このプロジェクトは認証アプリの登録や受信設定の変更を行いません。

[XIVLauncherのスマホ連携](https://goatcorp.github.io/faq/mobile_otp)には、専用のXL Authenticatorを登録する方式と、スマホから手動で共有する方式があります。
iPhoneの共有手順はスクウェア・エニックスのソフトウェアトークンを想定しています。Google Authenticatorからの直接送信は未確認です。
専用アプリはiPhone向けにIPA形式で[配布](https://github.com/goaaats/xl-authenticator/releases/latest)されています。AltStore Classicを使う場合は[アプリの有効期限](https://faq.altstore.io/altstore-classic/your-altstore)にも注意してください。
[受信にHTTPを使用する](https://github.com/goatcorp/FFXIVQuickLauncher/blob/11dcdceaf9d119eb6a3f7aea0c3669f35fa48f97/src/XIVLauncher.Common/Http/OtpListener.cs)ため、信頼できるネットワーク内だけで使ってください。
既存の認証アプリを削除せず、切り替えを検討する前に[スクウェア・エニックスの案内](https://www.jp.square-enix.com/account/otp/authenticator.html)で復旧方法を確認してください。
認証コードや登録用QRコードはチャットやログに貼り付けないでください。

### 認証後のキャラクター選択

`legacy/Play.cmd` はテスト用ゲームが起動中ならそのプロセスを使います。
未起動ならSwitch用のライブラリを確認し、テスト用のXIVLauncherを起動します。
通常版が起動中の場合、またはゲームが複数ある場合は操作せずに止まります。
`-KeepWindow` と `-ManualLogin` は新規起動時にだけ適用されます。

```powershell
./legacy/Play.cmd -Character "First Last"
./legacy/Play.cmd -Character "First Last" -Hold
```

どちらか一方を実行します。`-Hold` はワールドに入った後、通常状態を確認してから描画を止めます。
`Character.user` にキャラクター名を1行で保存しておくと `-Character` を省略できます。
このファイルはGitの追跡対象外です。アカウント名や認証情報は記入しないでください。

キャラクター選択には `session.enter` に対応したDalamudMCPと、同じパッケージの `server/DalamudMCP.Cli.exe` が必要です。[接続設定](windowless.md#dalamudmcpに接続する)を参照してください。手動で選択する場合は `legacy/Switch.cmd` でゲーム画面を表示します。

`Play.ps1` は起動したゲームのPIDと専用プロファイルの登録情報を照合し、そのゲームのDalamudMCPに入場を依頼します。MCPがキャラクターの重複や想定外の確認を検出した場合は止まります。データセンターの切り替えやエラー後の自動再ログインは行いません。Ctrl+Cで待機を中止してもゲームは終了しません。

### ワールドに入った後の確認

操作を止め、エリア移動やイベントが終わってから3秒以上待ちます。
`check-blank` は一時的に描画を止め、検証後に戻します。

```powershell
.\tools\TrialStatus.ps1
.\xh.cmd status
.\xh.cmd check-blank
```

`graphics.draw` には描画に使用している方式と累計カウンターが入ります。
`presents` はテスト用の表示確認を除いたPresentの呼び出し回数です。
`forwardedDraws` と `skippedDraws` はテスト用レンダラーを通ったDraw系の呼び出しを数えます。
ゲームが発行する描画命令のほか、Dispatch、クリア、ミップマップの生成を省略します。
リソースの確保やコピー、同期、Presentは残ります。
レンダラーを経由しない処理やデスクトップ全体の負荷は測れません。

通常は描画命令が省略されたことを確認した後にゲーム自身のウィンドウを隠します。
`-KeepWindow` を付けると表示したままになります。
`blank` は1〜300秒を指定でき、ゲーム側の3D停止と同じ条件で解除します。
レンダラー側も短い有効期限を設け、プラグインからの更新が途切れると最長2秒で次の描画命令を通します。
ウィンドウ再表示とゲーム側の3D復帰にはゲームの更新が必要です。

### 同じログイン中に負荷を比較する

ワールドに入った後、画面のフォーカスとキャラクターの位置を固定して計測します。`-KeepWindow` を付けると、起動時の設定にかかわらず、描画停止中もウィンドウを残します。

```powershell
.\benchmarks\Measure-Switch.ps1 -KeepWindow | Format-Table
```

通常、3D停止、描画命令の省略、通常、描画命令の省略、3D停止、通常の順で計測します。
比較中は同じ描画デバイスと同じエリアを使います。
WARPモードで取得しないGPU使用率の欄は空にします。

### WARPとNULLを別に試す場合

ドライバーの変更にはゲームの再起動が必要です。
WARPはソフトウェア描画のため、起動やキャラクター選択時のCPU負荷が大きくなる場合があります。
実ゲームで起動とワールド到達を確認しました。既にログインしているゲームの描画方式は変更できません。
テスト用ゲームとランチャーを閉じた状態で `./legacy/Play.cmd -Mode Warp -Character "First Last"` を実行すると、WARPを指定して起動します。
ゲームに入ったら `.\xh.cmd status` の `graphics.draw.backend` が `warp`、`graphics.activeAdapter` が `1414:008C` であることを確認し、Switchと同じ手順で `check-blank` を使えます。
`legacy/Warp.cmd` は `.\tools\Play.ps1 -Mode Warp -Hold` を起動します。描画停止中にテストをやり直す場合は、先にCtrl+Cで復帰します。
WARPでは3D停止後にPresentが3回進むまで待ち、描画命令の省略を開始します。6秒以内に進まない場合は停止を取り消します。

手動でキャラクターを選ぶ場合は、次のコマンドを使います。

```powershell
.\tools\Start-Trial.ps1 -Mode Warp -KeepWindow
```

NULLは起動時から映像が出ず、初期化の途中で停止する場合があります。
このPCでは2回ともタイトル画面より前で停止しました。`legacy/Play.cmd` からはNULLを選択できません。

```powershell
.\tools\Start-Trial.ps1 -Mode Null -KeepWindow
```

NULLモードでは次の手順でデバイスとゲームの状態を確認します。
`-KeepWindow` を指定すると、NULLデバイスが有効になってもウィンドウを隠しません。
指定しない場合は、ゲームにログインしてデバイスを確認した後に、プラグインが自分のゲームウィンドウを隠します。
起動時のモード指定はランチャーの子プロセスにだけ引き継ぎます。

```powershell
.\tools\TrialStatus.ps1
.\xh.cmd status
.\xh.cmd verify-null
```

`TrialStatus.ps1` は試験用のゲームプロセスだけを調べます。
`nullCreated` が真なら、起動ログにデバイス作成成功の記録があります。
`graphics.nullVerified` が真なら、Dalamudから取得した現行デバイスで識別情報とアダプターIDが両方一致しています。
`verify-null` は、さらに同じエリアで20回続けて更新が進み、プレイヤーと観測データが取得できたことを確認します。
ウィンドウが隠れたかどうかは別に表示します。

## 通常描画への復帰

`.\xh.cmd off` でSwitchとWarpの描画を再開し、プラグインが隠したウィンドウを再表示できます。
NULLデバイスを選んだプロセスでは再表示後も映像は出ません。
ゲームを通常終了してから、普段のXIVLauncherで起動してください。
テスト環境をそのまま使って描画だけ比較する場合は次のコマンドを実行します。

```powershell
.\tools\Start-Trial.ps1 -Mode Normal
```

開発プラグインが無効になっている場合は、テストゲームを終了してから `.\tools\Enable-TrialPlugins.ps1` を実行します。
このスクリプトはテスト環境の設定をバックアップし、既に登録されているXIVHeadlessとDalamudMCPを有効にします。
通常環境のプロファイルには変更を加えません。

## 新しいテスト環境のビルド

Visual Studio 2022のC++ビルドツール、Windows SDK、.NET 10 SDK、PowerShell 7、Git、Python 3とWindowsのPythonランチャーを使います。
`artifacts` 以下に[ReShade 6.9.1](https://github.com/crosire/reshade/tree/v6.9.1)とその依存関係、.NET Framework 4.8の参照アセンブリを取得します。
ReShade Setupは両アーキテクチャのライブラリが必要です。

```powershell
dotnet build XIVHeadless.slnx -c Release
.\native\build.cmd
.\build\Build-Renderer.ps1 -Platform x64
.\build\Build-Renderer.ps1 -Platform Win32
.\build\Build-Setup.ps1
.\tools\Test-Renderer.ps1
.\tools\New-Trial.ps1
```

`New-Trial.ps1` は新しいディレクトリにだけ作成します。
ゲームを別の場所にインストールしている場合は、`boot` と `game` の親ディレクトリを `-GameRoot` で指定します。
`-Trial` を使う場合は各スクリプトに同じ場所を指定してください。
隣のDalamudMCPのビルドがある場合は、テスト用にその開発版を登録します。
描画と観測だけを試す場合は `-McpDll ''` を指定できます。`legacy/Play.cmd`、`legacy/Warp.cmd`、`legacy/Windowless.cmd` と `legacy/ExitWindowless.cmd` はDalamudMCPの操作を利用します。

描画処理を更新するときは再ビルドとテスト後に、試験用のゲームを閉じて `.\tools\Update-TrialRenderer.ps1` を実行します。
このスクリプトは既存のテスト用ライブラリのハッシュが前回の記録と一致するときだけ、ReShadeのセットアップを実行します。

## ログインせずに動作を確認する

```powershell
.\native\out\caps.exe
.\tools\Test-Renderer.ps1 -Exercise
.\tools\Test-Web.ps1
```

`caps.exe` はGPU、WARP、NULLで取得できるDirect3Dの機能とメモリ情報を比較します。
`-Exercise` を付けると、テスト用プロセスにCLIで接続し、描画カウンター、停止と復帰、計測スクリプトを確認します。
テスト用のゲーム情報は固定したサンプルです。
接続先はテスト用プロセスのPIDに限定され、実行中のFF14には命令を送りません。
観測画面のテストにはNode.jsとnpmを使い、必要なパッケージを `artifacts/view-test` にインストールします。

## テストデータの保管

`Profile` はログイン後にアカウントに関係するデータを含む可能性があります。
`Trial` のフォルダやゲーム本体のデータ、ランチャーのログ一式を公開しないでください。
環境を片付ける場合は、まずゲームとランチャーを終了して2つのジャンクションをリンクとして外し、リンク先が削除対象に入らないことを確認してください。
