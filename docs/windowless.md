# ゲーム用ウィンドウを作らずに起動する実験

**ゲーム用のウィンドウを作らずにFF14を起動し、グリダニア新市街から旅館「とまり木」の客室まで移動できました。** 新市街と客室で、ゲームと描画の両方が進んだデータをそれぞれ20回確認しました。どちらもDXGIの出力先は空で、ゲーム用ウィンドウは0個でした。[実機検証の記録](results.md)に手順と測定結果をまとめています。

## どの画面がなくなるか

対象はゲームのメインウィンドウ（クラス名 `FFXIVGAME`）です。従来の `legacy/Warp.cmd` は起動後にこのウィンドウを隠します。`legacy/Windowless.cmd` は起動時から画面への出力先を持たないDXGIスワップチェーンを使います。

- XIVLauncherでの手動認証とコマンドの端末は画面に表示されます。補助ウィンドウやエラーダイアログが開く可能性もあります。
- WindowsのデスクトップとDirect3Dは使います。GPUやモニターを取り外した状態では試していません。
- ワールドに入るまではWARPで描画するため、CPU負荷が高くなります。
- ゲーム内で手動の確認が必要になると、画面が見えないまま処理が止まることがあります。想定外の確認ダイアログに自動で返答しません。

## ヘッドレス起動とプレビュー

専用環境を用意し、`pwsh -File build/Build-Windowless.ps1` と `pwsh -File build/Build-SurfaceLauncher.ps1 -WithDisplay` を実行します。専用版は固定した上流リビジョンの別コピーに `launcher/LauncherDisplay.patch` を適用して作ります。通常のXIVLauncherに設定項目は追加されません。

ゲームとランチャーを終了して `XIVHeadless.cmd` を開きます。専用版の **設定 → ゲーム設定 → XIVHeadless** で「切替モード」（初期値）か「完全ヘッドレス」を選び、保存してログインします。選択は専用プロファイルの `HeadlessFixed` に保存され、ゲーム起動時に反映されます。起動スクリプトはキャラクター選択や入場を行いません。

切替モードでゲームが初期化された後、`Preview.cmd` で閲覧用の別ウィンドウを開きます。閉じるか最小化すると次のフレーム境界で描画停止に戻ります。最小化したウィンドウを戻すと、プレビューも再開します。異常終了時は約2秒で停止します。再表示するにはもう一度 `Preview.cmd` を実行します。固定モードではプレビュー用の共有メモリを作りません。

両モードで、ウィンドウなしのWARP動作を確認し、プレビューを要求せずにワールド内の通常状態が3秒続くと、ゲーム側の3D処理も自動休止します。観測画面には「ヘッドレス・3D休止中」と表示されます。プレビューの要求、戦闘、イベント、エリア移動などを検出すると、自動休止を解除します。別の機能が停止した3D描画には干渉しません。手動で `off` を実行した場合はプラグインの再読み込みまで自動休止を無効にします。描画を間引く設定は変わりません。

描画の間隔はDXGIのPresent呼び出し5回につき1回です。毎秒60回なら最大約12更新です。WARPで描画するため実際の更新速度はCPU負荷に左右されます。プレビューは最大3840×2160のRGBA8またはBGRA8に対応し、同一Windowsセッション内でフレームを共有します。描画停止中もD3D11デバイス、リソースの転送、Present処理は残ります。旧来の `hold` とは併用しないでください。

切替モードでグリダニア新市街に入場し、ゲーム用ウィンドウが0個のまま30回のPresentで6回の画像更新を確認しました。専用ビューアーと同じ共有メモリを `pwsh -File tools/Test-LiveDisplay.ps1` で読み、描画停止への復帰も確認しています。ウィンドウに表示した見た目と固定モードでの実ゲーム起動は未確認です。

## DalamudMCPに接続する

XIVHeadlessは描画と観測を担当します。切替モードの実機テストでは、専用プロファイルのDalamudMCPで汎用Addon操作を組み合わせました。従来のWindowless用スクリプトが要求する `session.enter` と `session.exit` は使いません。

以下は開発版での接続手順です。セットアップ版には DalamudMCP や接続用スクリプトを同梱していません。開発版の手順を実行してもセットアップ版には登録されません。

1. 新規環境の作成時に `./tools/New-Trial.ps1 -Windowless -McpDll <DalamudMCP.dllのパス>` を指定します。徒歩移動も試す場合は `-ExtraPlugin <vnavmesh.dllのパス>` で依存ファイルが揃った開発用プラグインを追加できます。既存の環境は作り直しません。
2. 専用のDalamudMCPで必要な操作だけを許可します。対応版の `examples/local-session-profile.json` は、操作を下表の範囲に限定した設定例です。ゲームとランチャーを閉じた状態で、新規プロファイルの `Profile/pluginConfigs/DalamudMCP.json` に配置します。既存の設定がある場合は上書きせず、必要な権限だけを設定してください。
3. `XIVHeadless.cmd` で起動し、XIVLauncherで手動認証します。タイトル画面から下記のstdioサーバーに接続できます。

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

プラグインが応答しない場合、`legacy/WindowlessStatus.cmd` は起動時の描画記録とプロセスのメインウィンドウの有無だけを表示します。`WindowlessAtStartup=True` でも `World=Unverified` であれば、ワールド入場の確認は済んでいません。この状態ではログを根拠にゲームを操作しません。

初回の起動で登録が空になった試験環境に限り、試験用のゲームを終了した後で次の手順を使います。元の設定を保存し、プラグインの登録と表示設定を復旧します。すでに登録がある場合は上書きしません。

```powershell
$trial = "$env:LOCALAPPDATA\XIVHeadless\Windowless"
./tools/Enable-TrialPlugins.ps1 -Trial $trial -RestoreMissing
./tools/Display.ps1 -Trial $trial -ValidateOnly
```

## 開発環境での再現

[通常版のビルド条件](trial.md)に加えて、x64版のVisual Studio C++ビルドツールとWindows SDKを使います。コマンドはリポジトリ直下で実行します。

```powershell
# 独立したテスト。ランチャーもゲームも起動しない
./build/Build-Windowless.ps1
./tools/Test-TrialProfile.ps1

# 専用ランチャーをビルドして、未使用のテスト環境を新規作成する場合だけ実行
./build/Build-SurfaceLauncher.ps1 -WithDisplay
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

## 起動時にランチャーを分ける理由

[配布版7.0.20](https://github.com/goatcorp/FFXIVQuickLauncher/releases/tag/7.0.20)では、[Dalamudが待つゲームウィンドウ](https://github.com/goatcorp/Dalamud/blob/ccac3bfac84ca2538148ede23ff390c1bf1197e9/Dalamud.Injector/GameStart.cs)が現れず、タイムアウトする可能性があります。専用環境では、[上流で追加された設定](https://github.com/goatcorp/FFXIVQuickLauncher/blob/7caafa6066a9312eb661682efbb0ebfec015d8af/src/XIVLauncher.Common.Windows/WindowsDalamudRunner.cs#L72-L75)から[標準の `--no-wait` オプション](https://github.com/goatcorp/Dalamud/blob/ccac3bfac84ca2538148ede23ff390c1bf1197e9/Dalamud.Injector/Program.cs)を渡します。認証は通常どおり行います。

ビルドは上流のリビジョンを固定し、ランタイムと一部の.NETパッケージには10.0.16を指定しています。起動時は主要ファイルのハッシュをローカルのビルド記録と照合します。これは配布元による署名の確認とは異なります。ランチャー自身の自動更新を止める設定は専用の起動時に限り適用します。

## 旧版の記録

以下は旧版の DalamudMCP を前提とした履歴です。現行版での入場と終了には使えません。

### 従来のWindowless

実験には[XIVLauncherのソースコード](https://github.com/goatcorp/FFXIVQuickLauncher/tree/7caafa6066a9312eb661682efbb0ebfec015d8af)からこのPCでビルドした版を使います。配布元がサポートするインストーラー版とは異なります。ソースとビルド方法を確認し、この版を使うことに同意した場合だけ起動してください。

1. 実行中のゲームとランチャーを通常の方法で終了し、[DalamudMCPの設定](#dalamudmcpに接続する)を確認します。
2. `Character.user` に対象のキャラクター名を1行で設定します。認証情報は書きません。
3. `legacy/Windowless.cmd` を開き、専用のXIVLauncherで手動認証します。ゲームの更新や修復を求められたらキャンセルします。
4. ゲーム用のウィンドウは出ない想定です。端末に `Verified WARP composition` と表示されると、ワールドでの検証が完了しています。その後は描画を止めたまま端末で待機します。

| 目的 | コマンド |
| --- | --- |
| 起動時のウィンドウの有無、接続後のエリアや描画状態を確認する | `legacy/WindowlessStatus.cmd` |
| ワールド内で再検証する | `pwsh -File tools/Windowless.ps1 -Action Verify` |
| 描画を再開する | 待機している端末で Ctrl+C。ゲーム用ウィンドウは出ません |
| ゲームの通常終了を要求する | `legacy/ExitWindowless.cmd` |

終了時はXIVHeadlessがウィンドウなしの動作を確認した後、同じゲームのDalamudMCPに終了を依頼します。ワールド内では、通常状態で[ゲームの終了コマンド](https://jp.finalfantasyxiv.com/lodestone/playguide/db/text_command/6f1f3847024/)を実行し、その直後に出る通常のログアウト確認だけに応答します。参加申請の取り消しなど、別の確認には応答しません。タイトルとキャラクター選択画面ではゲームの終了処理を呼び出します。

戦闘中やロード中は受け付けません。プラグインが起動しない場合、このコマンドでは終了できません。プロセスを強制終了する機能はありません。ウィンドウを出して使う場合は、ゲームの終了後に従来の `legacy/Warp.cmd` で起動し直してください。
