# ゲーム用ウィンドウを作らずに起動する実験

**ゲーム用のウィンドウを作らずにFF14を起動し、グリダニア新市街から旅館「とまり木」の客室まで移動できました。** 新市街と客室で、ゲームと描画の両方が進んだデータをそれぞれ20回確認しました。どちらもDXGIの出力先は空で、ゲーム用ウィンドウは0個でした。[実機検証の記録](results.md)に手順と測定結果をまとめています。

## どの画面がなくなるか

対象はゲームのメインウィンドウ（クラス名 `FFXIVGAME`）です。従来の `Warp.cmd` は起動後にこのウィンドウを隠します。`Windowless.cmd` は起動時から画面への出力先を持たないDXGIスワップチェーンを使います。

- XIVLauncherでの手動認証とコマンドの端末は画面に表示されます。補助ウィンドウやエラーダイアログが開く可能性もあります。
- WindowsのデスクトップとDirect3Dは使います。GPUやモニターを取り外した状態では試していません。
- ワールドに入るまではWARPで描画するため、CPU負荷が高くなります。
- ゲーム内で手動の確認が必要になると、画面が見えないまま処理が止まることがあります。想定外の確認ダイアログに自動で返答しません。

## このPCで起動する

実験には[XIVLauncherのソースコード](https://github.com/goatcorp/FFXIVQuickLauncher/tree/7caafa6066a9312eb661682efbb0ebfec015d8af)からこのPCでビルドした版を使います。配布元がサポートするインストーラー版とは異なります。ソースとビルド方法を確認し、この版を使うことに同意した場合だけ起動してください。

1. 実行中のゲームとランチャーを通常の方法で終了します。
2. `Character.user` に対象のキャラクター名を1行で設定します。認証情報は書きません。
3. `Windowless.cmd` を開き、専用のXIVLauncherで手動認証します。ゲームの更新や修復を求められたらキャンセルします。
4. ゲーム用のウィンドウは出ない想定です。端末に `Verified WARP composition` と表示されると、ワールドでの検証が完了しています。その後は描画を止めたまま端末で待機します。

| 目的 | コマンド |
| --- | --- |
| 起動時のウィンドウの有無、接続後のエリアや描画状態を確認する | `WindowlessStatus.cmd` |
| ワールド内で再検証する | `pwsh -File tools/Windowless.ps1 -Action Verify` |
| 描画を再開する | 待機している端末で Ctrl+C。ゲーム用ウィンドウは出ません |
| ゲームの通常終了を要求する | `ExitWindowless.cmd` |

終了には専用プラグインの応答とウィンドウなしの動作確認が必要です。ワールド内では、通常状態で[ゲームの終了コマンド](https://jp.finalfantasyxiv.com/lodestone/playguide/db/text_command/6f1f3847024/)を実行し、その直後に出る通常のログアウト確認だけに応答します。参加申請の取り消しなど、別の確認には応答しません。タイトルとキャラクター選択画面ではゲームの終了処理を呼び出します。

戦闘中やロード中は受け付けません。プラグインが起動しない場合、このコマンドでは終了できません。プロセスを強制終了する機能はありません。ウィンドウを出して使う場合は、ゲームの終了後に従来の `Warp.cmd` で起動し直してください。

従来のWarpから切り替える場合は、従来版のゲームとCLIも同じ版に更新しておきます。`./xh.cmd --pid <PID> exit-warp "First Last"` は既定の `Trial` にあるWARP版で、指定したキャラクターが通常状態のときだけログアウトと終了を要求します。

## グリダニアの宿へ移動する試験

ワールド入場だけを確認する場合、この準備は不要です。移動試験には専用プロファイルのvnavmeshを使います。DalamudMCPの操作権限は不要です。起動前にPowerShell 7で次を実行します。

```powershell
./tools/Add-TrialNavigation.ps1
```

このスクリプトはインストール済みのvnavmesh 1.2.3.13とグリダニア新市街の経路データを専用環境にコピーします。バージョンごとのフォルダーは `-Source` で指定できます。経路データをコピーしない場合は `-Cache ''` を付けます。既存の別バージョンや不完全な登録は上書きしません。

試験の際は `./tools/Play.ps1 -Windowless` で起動します。認証とワールドへの入場が済んだら、`WindowlessStatus.cmd` でPIDと現在地を確認します。操作は1段階ずつ実行します。

```powershell
$xh = './artifacts/SurfaceTrial/Observer/xh.exe'
$gameId = 12345 # WindowlessStatus.cmd に表示されたPIDに置き換える
$character = (Get-Content -LiteralPath ./Character.user -Raw).Trim()
& $xh --pid $gameId status
& $xh --pid $gameId inn walk $character
```

`inn` の次に指定する操作は次の5種類です。どの操作にもPIDとキャラクター名が必要です。対象はウィンドウなしで動く新市街のキャラクターに限ります。

| 操作 | 確認すること |
| --- | --- |
| `walk` | アントアノのいる受付まで徒歩で向かいます。出発できたら、位置と経路を `status` で確認します。 |
| `stop` | この試験で開始した移動の中止を要求します。制限時間は90秒です。 |
| `interact` | 停止後、5ヤルム以内のアントアノに話しかけます。 |
| `talk` | 受付の会話を1回進めます。次の操作は `status` の `dialogs` を見て判断します。 |
| `enter` | 日本語のメニューに「客室に移動する」が1件だけある場合に選びます。続きの会話が出たら `talk` を実行します。 |

入室後はエリアIDが179に変わり、プレイヤーの状態を取得できることを確かめます。最後に `pwsh -File tools/Windowless.ps1 -Action Verify` でゲームと描画の更新が続いていることを確認します。

## 初回の設定を復旧する

プラグインが応答しない場合、`WindowlessStatus.cmd` は起動時の描画記録とプロセスのメインウィンドウの有無だけを表示します。`WindowlessAtStartup=True` でも `World=Unverified` であれば、ワールド入場の確認は済んでいません。この状態ではログを根拠にゲームを操作しません。

初回の起動で登録が空になった試験環境に限り、試験用のゲームを終了した後で次の手順を使います。元の設定を保存し、プラグインの登録と表示設定を復旧します。すでに登録がある場合は上書きしません。

```powershell
$trial = "$env:LOCALAPPDATA\XIVHeadless\Windowless"
./tools/Enable-TrialPlugins.ps1 -Trial $trial -RestoreMissing
./tools/Start-Trial.ps1 -Mode Warp -Trial $trial -ValidateOnly
```

## 開発環境での再現

[通常版のビルド条件](trial.md)に加えて、x64版のVisual Studio C++ビルドツールとWindows SDKを使います。コマンドはリポジトリ直下で実行します。

```powershell
# 独立したテスト。ランチャーもゲームも起動しない
./tools/Build-Windowless.ps1
./tools/Test-TrialProfile.ps1

# 専用ランチャーをビルドして、未使用のテスト環境を新規作成する場合だけ実行
./tools/Build-SurfaceLauncher.ps1
./tools/New-Trial.ps1 -Windowless

# 起動前の検査のみ
$trial = "$env:LOCALAPPDATA\XIVHeadless\Windowless"
./tools/Start-Trial.ps1 -Mode Warp -Trial $trial -ValidateOnly
```

`artifacts/SurfaceBuild` で描画用ライブラリをビルドし、`artifacts/SurfaceTrial` に専用の成果物を置きます。テスト環境は `%LOCALAPPDATA%\XIVHeadless\Windowless` です。新しいプロファイルを作り、他の環境から認証情報をコピーしません。ゲームの実行ファイルをコピーし、`sqpack` と `movie` は元のゲームと共有します。**このコピーでアップデートや修復を実行しないでください。** ゲームが更新された場合は元のインストール先で更新し、新しい実験環境を作ります。

## 成功の判定

1. ゲーム用ウィンドウの作成要求を受け、Windowsに登録されていない描画用の識別値を返します。通常版の描画ライブラリはこの処理を含みません。
2. WARPのデバイス上に[合成用のスワップチェーン](https://learn.microsoft.com/windows/win32/api/dxgi1_2/nf-dxgi1_2-idxgifactory2-createswapchainforcomposition)を作り、画面に接続せずに更新します。Windowsやドライバーの組み合わせによって利用できない可能性があります。
3. DXGIから取得した `OutputWindow` が空、作成要求を出したスレッドの `FFXIVGAME` ウィンドウが0個、非表示操作なし、実デバイスがWARPであることをチェックします。描画側の最新の報告から15フレーム以上経過したデータは使いません。
4. `verify-surface` は同じエリアで、ゲームの更新回数と描画の提示回数が両方進んだデータを20回以上取得します。プレイヤー情報が欠けている場合や、描画側の報告が15フレーム以上進んでいない場合は成功になりません。テスト用プログラムでの実行時はワールド情報を模擬しています。

テストプログラムでは、ウィンドウの生成通知 `WM_NCCREATE` が0回、`IsWindow` が偽、出力先が空の状態で135フレームを処理できました。画素の読み戻しと描画の停止・再開、サイズ変更も検証しています。

誤判定を調べるため、従来のWARPで実際にワールドに入ったFF14の状態も読み取りました。ゲーム画面を隠しているときは `hiddenByPlugin=true`、`windowless=false` で、`verify-surface` は失敗しました。確認の前後でゲームのフレーム番号は進み、描画の停止状態は維持されました。

## 起動時にランチャーを分ける理由

[配布版7.0.20](https://github.com/goatcorp/FFXIVQuickLauncher/releases/tag/7.0.20)では、[Dalamudが待つゲームウィンドウ](https://github.com/goatcorp/Dalamud/blob/ccac3bfac84ca2538148ede23ff390c1bf1197e9/Dalamud.Injector/GameStart.cs)が現れず、タイムアウトする可能性があります。専用環境では、[上流で追加された設定](https://github.com/goatcorp/FFXIVQuickLauncher/blob/7caafa6066a9312eb661682efbb0ebfec015d8af/src/XIVLauncher.Common.Windows/WindowsDalamudRunner.cs#L72-L75)から[標準の `--no-wait` オプション](https://github.com/goatcorp/Dalamud/blob/ccac3bfac84ca2538148ede23ff390c1bf1197e9/Dalamud.Injector/Program.cs)を渡します。認証は通常どおり行います。

ビルドは上流のリビジョンを固定し、ランタイムと一部の.NETパッケージには10.0.16を指定しています。起動時は主要ファイルのハッシュをローカルのビルド記録と照合します。これは配布元による署名の確認とは異なります。ランチャー自身の自動更新を止める設定は専用の起動時に限り適用します。
