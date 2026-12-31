# Windows でのセットアップと起動

## 初回セットアップ

[Windows 版の起動手順](../README.ja.md#windows-で起動する)に従って `XIVHeadless-Setup.exe` を開きます。
ゲーム本体と XIVLauncher は同梱していません。

### 通常版を使っている場合

セットアップが見つけた場所を確認します。別の場所にある場合は「通常版のフォルダーを指定する」から、`boot` と `game` が入ったフォルダーを選んでください。
その後、次のどちらかを選びます。

- **通常版と共有する（推奨）**　大きな `movie` と `sqpack` は元の場所を参照します。普段の FFXIV も使う場合や、プレビューが必要な場合に選びます。通常版は移動しないでください。
- **通常版から軽量版を作る**　完全ヘッドレス専用の独立したコピーを作ります。作成後は元のフォルダーがなくても起動前検査ができます。[空き容量の目安](compact.md#ディスク使用量)を確認してください。

### 通常版がない場合

「軽量版を新規インストール（実験版）」が既定です。**インストール先に加えて、パッチを一時保存する空き容量が必要です。**
実際の配信サーバーからの取得と、この方法で作った環境でのワールド入場は未確認です。

1. パッチの一時保存先を選びます。別のドライブも選べます。
2. セットアップが取得用の XIVLauncher をビルドします。開いた画面で手動ログインし、**この初回ダウンロードだけ**承認します。
3. ファイルの作成と起動前検査が終わるまで待ちます。ゲームは自動で起動しません。
4. スタートメニューの `XIVHeadless` を開き、起動用の XIVLauncher でログインします。

軽量版はどちらの作り方でも NTFS が必要です。初回の選択画面には保存先のドライブと空き容量を表示します。
途中で止まったら同じセットアップを開き、「続きから再開」を選びます。
「別の方法を選ぶ」で切り替えると、作成途中のデータは `Incomplete-…` の名前で残ります。別に指定したパッチの一時保存先も残ります。

### 保存先とランチャー

セットアップ版の保存先は `%LOCALAPPDATA%\XIVHeadless\Desktop` です。

| フォルダー | 内容 |
| --- | --- |
| `App` | 起動スクリプト、プラグイン、観測ツール |
| `Windowless\Profile` | 専用のランチャー設定と Dalamud の設定 |
| `Windowless\Client` | ゲームの実行ファイル、描画 DLL、共有先へのジャンクションまたは軽量化したデータ |

起動には、インストール済みの [XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher) を使います。
見つからない場合や `--no-wait` に対応していない場合は、セットアップが本家のソースを取得してビルドします。
ビルドには数分かかります。.NET 10 SDK がなければ、一時的に約 290 MiB の SDK も取得します。

## ゲームを更新した後の再設定

**普段の起動時に専用ランチャーがゲームの更新や修復を求めたら、キャンセルしてください。**
共有先の変更は通常版にも反映されます。軽量版の上書き更新には対応していません。

1. ゲーム、XIVLauncher、プレビュー、観測画面のサーバーを終了します。
2. 通常版があれば、普段のランチャーで FFXIV を更新し、そのランチャーも終了します。
3. `%LOCALAPPDATA%\XIVHeadless\Desktop` を開き、`Windowless` を `Windowless-backup` など未使用の名前に変更します。
4. `XIVHeadless-Setup.exe` を再実行し、[保存方法を選びます](#初回セットアップ)。通常版がなければ、パッチを再取得します。

新しい環境には初期設定のプロファイルが作られます。起動を確認するまで退避したフォルダーを残してください。
共有していた場合は、退避後も古い `Client\game\movie` と `Client\game\sqpack` が通常版を参照しています。中身を削除しないでください。

**XIVHeadless だけを更新するとき**は、`Windowless` を移動せずに新しいインストーラーを実行します。
保存方法とプロファイルを引き継ぎます。

## どの画面がなくなるか

XIVHeadlessは画面への出力先を持たないDXGIスワップチェーンを使います。ゲームのメインウィンドウ（FFXIVGAME）は作成しません。

- XIVLauncherでの手動認証とコマンドの端末は画面に表示されます。補助ウィンドウやエラーダイアログが開く可能性もあります。
- WindowsのデスクトップとDirect3Dは使います。GPUやモニターを取り外した状態では試していません。
- ワールドに入るまではWARPで描画するため、CPU負荷が高くなります。
- ゲーム内で手動の確認が必要になると、画面が見えないまま処理が止まることがあります。想定外の確認ダイアログに自動で返答しません。

## ヘッドレス起動とプレビュー

開発版のビルド手順は[開発ガイド](../CONTRIBUTING.md)を参照してください。

ゲームとランチャーを終了し、スタートメニューの `XIVHeadless` を開きます。
開発版ではリポジトリ直下の `XIVHeadless.cmd` を使います。
共有環境では「切替モード」か「完全ヘッドレス」を選ぶと、XIVLauncher が起動します。
軽量版は完全ヘッドレスで起動し、スタートメニューにプレビューは追加されません。
前回の選択は専用環境の `display-mode.txt` に保存します。
旧版の `HeadlessFixed` は初回の既定値にだけ使います。

切替モードでゲームが初期化された後、`Preview.cmd` で閲覧用の別ウィンドウを開きます。閉じるか最小化すると次のフレーム境界で描画停止に戻ります。最小化したウィンドウを戻すと、プレビューも再開します。異常終了時は約2秒で停止します。再表示するにはもう一度 `Preview.cmd` を実行します。固定モードではプレビュー用の共有メモリを作りません。

両モードとも、ウィンドウなしのWARP動作が確認できた場合に3D処理を自動休止します。
プレビューを閉じた状態で、ワールド内の通常状態、タイトルメニュー、または切断エラー90002の表示が3秒続くと、観測画面に「ヘッドレス・3D休止中」と表示します。
プレビューの要求、戦闘、イベント、エリア移動、ログイン画面への遷移などで自動休止を解除します。

タイトルメニューと90002の表示中は、休止に入ると更新回数を毎秒10回までに抑えます。
ワールド内では、休止後さらに3秒間、通常状態でキャラクターの位置と向きが変わらない場合に同じ制限をかけます。
移動、方向転換、詠唱を検出したら更新頻度の制限を外します。
3D休止は移動中も続くことがあります。

自動休止と待機時の更新制限を止めるには、[CLI](observer.md) で `xh.cmd --pid 12345 off` のようにゲームのPIDを指定します。
この指定はプラグインを再読み込みするまで有効です。
プレビューの5フレームに1回という表示間隔は変わりません。
他の機能が停止した3D描画には干渉しません。

描画の間隔はDXGIのPresent呼び出し5回につき1回です。毎秒60回なら最大約12更新です。WARPで描画するため実際の更新速度はCPU負荷に左右されます。プレビューは最大3840×2160のRGBA8またはBGRA8に対応し、同一Windowsセッション内でフレームを共有します。描画停止中もD3D11デバイス、リソースの転送、Present処理は残ります。旧来の `hold` とは併用しないでください。

切替モードでグリダニア新市街に入場し、ゲーム用ウィンドウが0個のまま30回のPresentで6回の画像更新を確認しました。専用ビューアーと同じ共有メモリを `pwsh -File tools/Test-LiveDisplay.ps1` で読み、描画停止への復帰も確認しています。ウィンドウに表示した見た目と固定モードでの実ゲーム起動は未確認です。

## DalamudMCPに接続する

キャラクターを選んだり、NPC に話しかけたりするには、[DalamudMCP](https://github.com/getsetmind/DalamudMCP) を XIVHeadless と同じプロファイルで使います。
通常版の FFXIV にインストールしたプラグインは、XIVHeadless の専用プロファイルには引き継がれません。

以下は [XIVHeadless をソースからビルド](#開発環境での再現)して新しいプロファイルを作る場合の手順です。
セットアップ版には DalamudMCP や接続用スクリプトを同梱していません。
この手順でセットアップ版の設定が変わることもありません。

1. [DalamudMCP のリリース](https://github.com/getsetmind/DalamudMCP/releases)から `latest.zip` をダウンロードして展開します。
   `DalamudMCP.dll` と同じ場所に `server` フォルダーを残してください。
2. 開発環境を作成する手順の `New-Trial.ps1` に `-McpDll` を追加し、展開した DLL を指定します。
   徒歩での移動も試す場合は、依存ファイルが揃った vnavmesh を `-ExtraPlugin` で追加します。

   ```powershell
   ./tools/New-Trial.ps1 -Windowless -McpDll "C:\Plugins\DalamudMCP\DalamudMCP.dll"
   ```

3. `XIVHeadless.cmd` を開き、XIVLauncher で手動ログインします。
   タイトル画面で [MCP クライアントを接続](#stdioの起動設定)し、`get_session_state` でゲームの状態を確認します。
   観測画面でキャラクターを切り替えても、MCP の接続先は変わりません。

読み取り以外の操作は、DalamudMCP で必要なものだけを許可してください。
下表の権限名と[設定例](https://github.com/getsetmind/DalamudMCP/blob/96fd77e07ea4633cf8457db3e8b2e20602c68468/examples/local-session-profile.json)は、操作ごとに権限を設定できる DalamudMCP の開発版に対応しています。
この設定例を使う場合は、ゲームとランチャーを閉じ、新しい専用プロファイルの `Profile/pluginConfigs/DalamudMCP.json` に配置します。
既存の設定は上書きしないでください。

| 目的 | MCPツール | 許可する権限 |
| --- | --- | --- |
| 状態を調べる | `get_session_state`、`get_nearby_interactables`、`get_addon_list`、`get_addon_strings` | 既定の読み取り |
| 操作対象を調べてボタンや行を選ぶ | `list_addon_elements`、`operate_addon_control` | 読み取り、`ui.control` |
| ゲーム内クリックを送る | `send_addon_event`（実機検証には `stageClick` 対応のローカル版を使用） | `ui.native-click` |
| 徒歩で移動して到着を確認する | `navigation_start`、`navigation_wait`、`navigation_stop` | `game.navigation` |
| 対象を選んで調べる | `target_object`、`interact_with_target` | `game.target`、`game.interact` |
| 表示中の項目を選ぶ | `select_addon_menu_item` | `ui.menu` |

### stdioの起動設定

コマンドは `pwsh` です。引数の例を示します。スクリプトのパスを実際の場所に置き換えてください。

```json
["-NoProfile", "-NonInteractive", "-File", "C:/path/to/XIVHeadless/tools/Serve-TrialMcp.ps1"]
```

このスクリプトは対象プロファイルのプラグインに同梱されたサーバーを起動し、ゲームのPIDと一致する名前付きパイプにだけ接続します。ゲームやプラグインの再起動後はMCPクライアントを再接続してください。HTTPサーバーの起動、任意のコマンドやIPCの実行権限は不要です。

### 移動と会話の確認

移動開始の応答は受付結果です。`navigation_wait` に同じ操作IDを渡し、停止と到着を確認します。現在の対象IDや選択肢は毎回取り直します。移動先、NPC、選択肢を決めるのはMCPの呼び出し側です。XIVHeadlessは移動経路を決めたり、会話を進めたりしません。

対象への操作でも、要求が受け付けられた後にダイアログが出ない場合があります。次の操作に進む前に、対象との距離や表示中の選択肢、現在のエリアを確認してください。[客室の扉と受付での検証記録](results.md#専用プロファイルでの入場と宿の往復)に実例があります。

## 初回の設定を復旧する

プラグインが応答しない場合は、ワールドへの入場を確認できません。

初回の起動で登録が空になった試験環境に限り、試験用のゲームを終了した後で次の手順を使います。元の設定を保存し、プラグインの登録と表示設定を復旧します。すでに登録がある場合は上書きしません。

```powershell
$trial = "$env:LOCALAPPDATA\XIVHeadless\Windowless"
./tools/Enable-TrialPlugins.ps1 -Trial $trial -RestoreMissing
./tools/Display.ps1 -Trial $trial -ValidateOnly
```

## 開発環境での再現

[ビルド手順](../CONTRIBUTING.md)に加えて、x64版のVisual Studio C++ビルドツールとWindows SDKを使います。コマンドはリポジトリ直下で実行します。

```powershell
# 独立したテスト。ランチャーもゲームも起動しない
./build/Build-Windowless.ps1
./tools/Test-TrialProfile.ps1

# 専用ランチャーをビルドして、未使用のテスト環境を新規作成する場合だけ実行
./build/Build-SurfaceLauncher.ps1
./tools/New-Trial.ps1 -Windowless

# 起動前の検査のみ
$trial = "$env:LOCALAPPDATA\XIVHeadless\Windowless"
./tools/Display.ps1 -Trial $trial -ValidateOnly
```

`artifacts/SurfaceBuild` で描画用ライブラリをビルドし、`artifacts/SurfaceTrial` に専用の成果物を置きます。テスト環境は `%LOCALAPPDATA%\XIVHeadless\Windowless` です。新しいプロファイルを作り、他の環境から認証情報をコピーしません。ゲームの実行ファイルをコピーし、`sqpack` と `movie` は元のゲームと共有します。**このコピーでアップデートや修復を実行しないでください。** ゲームが更新された場合は元のインストール先で更新し、新しい実験環境を作ります。

## 成功の判定

1. ゲーム用ウィンドウの作成要求を受け、Windowsに登録されていない描画用の識別値を返します。通常版の描画ライブラリはこの処理を含みません。
2. WARPのデバイス上に[合成用のスワップチェーン](https://learn.microsoft.com/windows/win32/api/dxgi1_2/nf-dxgi1_2-idxgifactory2-createswapchainforcomposition)を作り、画面に接続せずに更新します。Windowsやドライバーの組み合わせによって利用できない可能性があります。
3. DXGIから取得した `OutputWindow` が空、作成要求を出したスレッドの `FFXIVGAME` ウィンドウが0個、非表示操作なし、実デバイスがWARPであることをチェックします。描画側の最新の報告から15フレーム以上経過したデータは使いません。
4. `verify-surface` は同じエリアで、ゲームの更新回数と描画の提示回数が両方進んだデータを20回以上取得します。プレイヤー情報が欠けている場合や、描画側の報告が15フレーム以上進んでいない場合は成功になりません。テスト用プログラムでの実行時はワールド情報を模擬しています。

テストプログラムでは、ウィンドウの生成通知 `WM_NCCREATE` が0回、`IsWindow` が偽、出力先が空の状態で135フレームを処理できました。画素の読み戻しと描画の停止・再開、サイズ変更も検証しています。

誤判定を調べるため、従来のWARPで実際にワールドに入ったFF14の状態も読み取りました。ゲーム画面を隠しているときは `hiddenByPlugin=true`、`windowless=false` で、`verify-surface` は失敗しました。確認の前後でゲームのフレーム番号は進み、描画の停止状態は維持されました。

## 通常のインストールとの共存

2026年12月26日の検証では、通常版と検証用のXIVLauncherはどちらも 7.0.20 と表示されました。通常版のコミットは `11dcdce`、検証用は `7caafa6` です。バージョン番号だけでは対応を判定できません。

```powershell
# インストール済みのランチャーを起動せずに確認
./tools/Test-LauncherSupport.ps1

# 専用プロファイルとの組み合わせを確認。ゲームは起動しない
$trial = "$env:LOCALAPPDATA\XIVHeadless\Windowless"
./tools/Start-Trial.ps1 -Mode Warp -Trial $trial -InstalledLauncher -ValidateOnly

# 独立した描画テスト。FF14本体にはリンクを作らない
./tools/Test-SharedRenderer.ps1
```

`CanRequestNoWait` は、ランチャー設定と起動側の引数が両方存在するかを調べた結果です。両方そろっていても動作保証はありません。通常版 7.0.20 では両方とも存在せず、`-InstalledLauncher` はゲーム起動前に停止します。指定しなければ従来どおり専用ビルドを照合します。描画モードの指定はランチャーの子プロセス環境に限定しています。

独立テストでは、同一のテスト用EXEを2つのパスから起動しました。通常側の描画デバイスは前後ともRadeon 890Mで、分離した側だけがWARPで135フレーム進み、ゲーム用ウィンドウは0個でした。ハードリンクはファイルの内容を共有するため、片方からの書き込みも共有されます。

このPCのFF14本体ではハードリンク作成が拒否され、ファイルのシンボリックリンクも通常権限で作成できませんでした。実ゲームでは従来の分離ディレクトリを使います。通常のゲームフォルダには専用レンダラーを配置しません。

## 本家の開発版で起動する

本家の [7caafa6](https://github.com/goatcorp/FFXIVQuickLauncher/commit/7caafa6066a9312eb661682efbb0ebfec015d8af) では、表示設定のパッチを適用せずに切替モードでタイトル画面まで起動できました。ソースは変更せず、ビルド時の .NET ランタイムと一部の依存バージョンには従来どおり指定を加えています。モードはランチャーの外で選びます。

[描画モジュールとプラグイン](../CONTRIBUTING.md) をビルドしてから、リポジトリ直下で実行します。新規プロファイルの作成は初回だけです。

```powershell
./build/Build-SurfaceLauncher.ps1
$trial = "$env:LOCALAPPDATA\XIVHeadless\UpstreamTest"
./tools/New-Trial.ps1 -Windowless -Trial $trial
./tools/Start-Trial.ps1 -Mode Warp -Display switchable -Trial $trial
```

手動ログイン後に別の端末から `./tools/Display.ps1 -Mode preview -Trial "$env:LOCALAPPDATA\XIVHeadless\UpstreamTest"` でプレビューを開けます。配布版も同じ起動方法です。

2026年12月27日のタイトル画面での検証では、20回ともゲームウィンドウは0個、DXGIの出力先はNULLでした。共有メモリでプレビューを要求すると、33回のPresentで1296×759の画像が6回更新されました。要求の解除後は24回のPresentで描画の転送が0件でした。描画面の計測値は [15フレームごと](../native/renderer/surface-present.inl) に更新されます。この検証にはワールド入場と固定モードでの実ゲーム起動を含みません。

## 起動時にランチャーを分ける理由

[配布版7.0.20](https://github.com/goatcorp/FFXIVQuickLauncher/releases/tag/7.0.20)では、[Dalamudが待つゲームウィンドウ](https://github.com/goatcorp/Dalamud/blob/ccac3bfac84ca2538148ede23ff390c1bf1197e9/Dalamud.Injector/GameStart.cs)が現れず、タイムアウトする可能性があります。専用環境では、[上流で追加された設定](https://github.com/goatcorp/FFXIVQuickLauncher/blob/7caafa6066a9312eb661682efbb0ebfec015d8af/src/XIVLauncher.Common.Windows/WindowsDalamudRunner.cs#L72-L75)から[標準の `--no-wait` オプション](https://github.com/goatcorp/Dalamud/blob/ccac3bfac84ca2538148ede23ff390c1bf1197e9/Dalamud.Injector/Program.cs)を渡します。認証は通常どおり行います。

ビルドは上流のリビジョンを固定し、ランタイムと一部の.NETパッケージには10.0.16を指定しています。起動時は主要ファイルのハッシュをローカルのビルド記録と照合します。これは配布元による署名の確認とは異なります。ランチャー自身の自動更新を止める設定は専用の起動時に限り適用します。
