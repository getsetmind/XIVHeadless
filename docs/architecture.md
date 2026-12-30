# プロセスと責務

ゲームの状態はDalamudの更新スレッドで読み取ります。観測画面とプレビューは別プロセスです。どちらを終了してもゲームは終了しません。

```mermaid
flowchart LR
    Mode[XIVHeadless] -->|環境変数| Launcher[XIVLauncher]
    Launcher -->|起動時の設定| Game
    Mac[XIVHeadless.command] -->|専用パスとモード| XOM[XIV on Mac]
    XOM -->|Wine / DXMT| Game
    subgraph Game[FFXIV]
        Plugin[Plugin] --> Sampler[Observation]
        Plugin --> Render[Rendering]
        Render --> Native[DXGI / D3D11]
    end
    CLI[xh] <-->|名前付きパイプ| Plugin
    Browser[観測画面] -->|localhost GET| CLI
    Native -->|共有メモリ上の画像| Preview
    Preview -->|表示中の通知| Native
    Native -->|Macの描画状態と画像| Session[XIVHeadless.Session]
    Session -->|表示中の通知| Native
    Session <-->|ワールド確認時のみ| Plugin
```

## 変更する場所

| 変更内容 | 主な実装 | 守る条件 |
| --- | --- | --- |
| ゲームの状態を読む | [Observation](../src/Plugin/Observation) | ゲームのオブジェクトを応答に持ち出さず、更新スレッド上で値に変換する |
| 描画を止める・戻す | [Rendering](../src/Plugin/Rendering) | 自分で変更したフラグだけを戻す |
| Macでゲームを起動する | [起動スクリプト](../platform/macos/XIVHeadless.command) と [描画先](../native/renderer/texture-chain.hpp) | 通常版に描画モジュールを配置しない。事前テストに失敗したら起動しない |
| 通信形式を変える | [Protocol](../src/Protocol) | 既存のコマンド番号とJSONの互換性を確認する |
| 地図とCLIを変える | [Observer](../src/Observer) | 履歴と選択状態をプロセスごとに分ける |
| 映像を表示する | [Preview](../src/Preview) と [native](../native) | ビューアーが応答しなくてもゲームの更新を止めない |
| [軽量コピー](compact.md)を作る | [Compact](../src/Compact) と [照合テスト](../tests/CompactCheck) | 作成中の専用環境にだけ書き込み、索引と各データの開始位置を保つ |
| 起動時の設定を変える | [起動モード](../tools/DisplayMode.ps1) と [起動処理](../tools/Start-Trial.ps1) | 通常版の設定に書き込まない |

### 観測と制御

[Plugin.cs](../src/Plugin/Plugin.cs) がDalamudのイベント、チャットコマンド、IPC、名前付きパイプの登録と解除を担当します。パイプの受信処理はゲームの更新スレッドに処理を渡します。Dalamud IPC のスナップショットは更新スレッドからの呼び出しだけを受け付けます。

パイプの要求は4バイトの整数です。[RenderCommand](../src/Protocol/RenderCommand.cs) が描画コマンドの範囲と意味を定義し、[Wire](../src/Protocol/Wire.cs) が送受信を担当します。CLIとゲーム内コマンドは同じ入力判定を使います。HTTPは読み取り専用です。キャラクター操作には独立したDalamudMCPを使います。

Macの `world` は同じパイプに `WLD1` を送ります。この要求だけは長さの後に24バイトの [WorldStatus](../src/Protocol/WorldStatus.cs) が続きます。
内容は形式識別子、PID、更新番号、エリアID、タイトル・ロード中・ワールドの区分です。通常のJSON応答や描画コマンドは変更しません。
[Sampler](../src/Plugin/Observation/Sampler.cs) は観測画面と `world` の両方で同じ判定を使います。
ログイン済みでエリア移動中ではなく、プレイヤーが存在し、エリア ID が 0 以外のときにワールド内と判定します。
`world` の問い合わせはここで終わり、名前、位置、所持品、会話を読みません。

[AddonReader](../src/Plugin/Observation/AddonReader.cs) は表示中の UI の一覧と会話を別々に読みます。
一覧には名前、位置、サイズなどの情報だけを入れます。
本文の読み取りはワールド内の [対象ダイアログ](../src/Plugin/Observation/DialogText.cs) に限ります。
タイトル画面では切断コード 90002 だけを識別します。

通信コードは必要なプロジェクトだけにソースとして組み込みます。プラグインに共通DLLの配布が増えず、共有メモリしか使わないプレビューは通信コードに依存しません。

[Sessions](../src/Observer/Sessions.cs) はHTTPリクエストに応じて対象のゲームを探します。
同じプロセスからデータを取得中なら、次のリクエストもその結果を使います。
複数のゲームを表示する場合は、応答の遅いゲームを待たずに他のゲームの状態を配信します。
最後の接続が閉じると、処理中の要求を終えて次のアクセスを待ちます。

### 描画の復帰条件

[RenderController](../src/Plugin/Rendering/RenderController.cs) は毎フレーム、エリア、戦闘、イベント、プレビューの状態を確認します。
[RenderLease](../src/Plugin/Rendering/RenderLease.cs) は休止の期限を管理します。
休止を開始したときのレンダーマネージャーを記録し、同じ対象に自分が設定したフラグだけを解除します。
[IdleConditions](../src/Shared/IdleConditions.cs) が通常のフィールドで休止できる条件を判定します。

切替モードではプレビューが閉じると描画の転送を停止し、条件が安定してから3D処理を休止します。描画の転送停止と3D処理の休止は別々に計測します。[実測結果](results.md) に測定条件を記載しています。

待機中の更新頻度は描画モジュールが制御します。
ゲーム内プラグインがD3D11デバイスに有効期限を書き込み、描画モジュールがPresentの間隔を100 ms以上に調整します。
有効期限は1秒で、プラグインが400 msごとに更新します。
プレビューを開いている間は、画像を転送しない4フレームも含めて制限を外します。
描画モジュールがこの機能に未対応の場合は、従来の更新頻度を維持します。

プレビューの有効期限は [PreviewClock](../src/Shared/PreviewClock.cs) と描画モジュールの両方で、Windowsの [GetTickCount64](https://learn.microsoft.com/windows/win32/api/sysinfoapi/nf-sysinfoapi-gettickcount64) を使います。
プレビュー用の共有メモリは [SEC_RESERVE](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-createfilemappinga) でアドレス範囲を予約し、転送する画像に必要なページをコミットします。
読み手が最初から全域を開くと [.NETが未使用ページもコミットする](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.IO.MemoryMappedFiles/src/System/IO/MemoryMappedFiles/MemoryMappedView.Windows.cs) ため、最初はヘッダーだけを開きます。

## ゲームウィンドウを使わない描画先

[renderer](../native/renderer) は描画モジュールに組み込むコード、[session](../native/session) はWine内の確認ツール、[probes](../native/probes) は単体検査用のプログラムです。
確認ツールは [protocol](../native/protocol) の定義を使って共有メモリを読みます。描画モジュールの実装は読み込みません。
[プレビューのヘッダー](../native/protocol/preview-header.hpp) は64バイトで、更新番号、幅、高さなどの位置をコンパイル時に検査します。
独立した [テストアプリ](../native/probes/probe.cpp) と [Windowsの読み手](../src/Preview/FrameReader.cs) でも従来の形式で読み取れることを確認します。

[描画先の作成](../native/renderer/surface-create.inl) で、WindowsはWARPと `CreateSwapChainForComposition` を使います。
[DXMTの同じ関数](https://github.com/3Shain/dxmt/blob/main/src/dxgi/dxgi_factory.cpp#L145-L151) は `E_NOTIMPL` を返すため、[Mac用の起動処理](macos.md) は `XIVHEADLESS_DRIVER` と `XIVHEADLESS_SURFACE` に `texture` を指定します。
[texture_chain](../native/renderer/texture-chain.hpp) はD3D11のテクスチャ1枚を描画先にし、画面出力を作りません。
固定モードでの描画停止、プレビューの頻度、待機中の更新制限はどちらの描画先も共通です。

[描画状態](../native/renderer/surface.hpp) の形式番号はWindowsの合成用が1、テクスチャ用が2です。
テクスチャ用は [共有メモリ](../native/protocol/surface-status.hpp) にも最初の3フレームと以降15フレームごとに状態を書き込みます。
[Session](../native/session/session.cpp) は同じWine環境にあるゲームのPIDごとにこの情報を読みます。
`verify` は描画先とサイズが同じまま15フレーム以上進むことを確認します。
`preview` は切替モードのときだけ画像を要求し、操作入力は送りません。
`world` は同じ描画先を確認しながら、400 ms以上の間隔で3回プラグインに問い合わせます。同一エリアでプレイヤーが存在し、各回でゲームの更新番号が増えた場合だけ成功します。

[`measure`](../native/session/measure.hpp) は記録中の描画カウンターの差を使います。画像の枚数はプレビュー領域への転送に成功したときだけ数えます。
ゲームのCPU時間とワーキングセットはコマンド実行中に確認ツールが取得します。
計測中に描画先やサイズが変わったり、更新が止まったりした場合は結果を破棄します。

## Macのゲームデータ

[XIV on Macの起動処理](https://github.com/marzent/XIV-on-Mac/blob/a784901e1e115badeee8c652253ea97403a5886c/XIV%20on%20Mac/Launcher/LauncherModel.swift#L318-L321) ではログイン後にパッチを適用することがあります。
[client.sh](../platform/macos/client.sh) は [xiv-clone](../platform/macos/clone.c) で `boot`、`game/sqpack`、`game/movie` のファイルを1件ずつ複製します。
APFSで [clonefile](https://github.com/apple-oss-distributions/xnu/blob/main/bsd/man/man2/clonefile.2#L42-L85) が失敗したら準備を中止します。別ボリュームへの通常コピーやリンクには切り替えません。

専用フォルダー名はゲームの実行ファイル、バージョン、描画モジュールと、各ファイルの相対パス、サイズ、更新時刻から決めます。
起動前にリンクの有無、ファイル一覧とメタデータを照合し、実行ファイルと主要な依存ファイルはバイト単位で比較します。
この検査ではゲームデータ全体の内容をハッシュ化しません。

準備中は処理ごとに異なる一時フォルダーを使います。検査が終わると [上書き禁止の名前変更](https://github.com/apple-oss-distributions/xnu/blob/main/bsd/man/man2/rename.2#L138-L145) で専用フォルダーを確定します。
別の処理が先に確定していたら、そのフォルダーを検査します。前回の強制終了で一時フォルダーが残っていても、次の準備を始められます。

## Windowsの軽量コピー

[InstallData.ps1](../packaging/InstallData.ps1) が既存の `Windowless/trial.json`、作成途中の `compact-install.json`、通常版の検出結果の順に確認します。
保存方法の選択は初回だけです。上書き更新では `trial.json` の `Compact` を参照するため、旧版の `installation.json` に保存方法がなくても引き継げます。
共有時は [New-Trial.ps1](../tools/New-Trial.ps1) が通常版の `sqpack` と `movie` へのジャンクションを作ります。

軽量版では [IAssetSource](../src/Compact/AssetSource.cs) が入力ファイルの列挙と読み出しを担当します。
`InstalledGame` は通常版のファイルを開き、[PatchFiles](../platform/windows/Download/Reader/PatchFiles.cs) は取得したパッチの索引から同じ形式のストリームを返します。
[Download.ps1](../packaging/Download.ps1) は新規取得時だけ、一時フォルダーで [XIVLauncher への変更](../platform/windows/Download)を適用してビルドします。
取得用のランチャーはゲームを起動しません。通常の起動用ランチャーとプロファイルは別に用意します。

[SqPack](../src/Compact/SqPack) が索引を解析して残す画像を決め、[Storage](../src/Compact/Storage) がNTFSの圧縮とファイルの確定を担当します。
[CompactCopy](../src/Compact/CompactCopy.cs) は作成と再開で同じ変換条件を使います。

1. `compact-progress.json` に作業IDと、入力の一覧、サイズ、更新時刻、バージョン、保存先などから計算したハッシュを保存します。処理中はこのファイルを排他的に開きます。
2. 1ファイルずつ一時ファイルに書き込み、完了後に本来の名前に変更します。再開時は完了分を [同じ変換処理](../src/Compact/SqPack/Archive.cs) に通して照合します。省いた領域もゼロであることを確認します。
3. 入力を再検査して `compact-assets.json` を保存します。[起動前の資産検査](../tools/CompactAssets.ps1) が通ると [New-Trial.ps1](../tools/New-Trial.ps1) が `trial.json` を確定します。

起動可能な環境に対しては再開を受け付けません。更新時は新しい保存先を指定し、前の環境は検査と起動に使える状態で残します。

## Windowsの開発版とインストール版

| 対象 | 開発版 | インストール版 |
| --- | --- | --- |
| 起動ファイル | リポジトリ直下 | `Desktop\App` |
| プロファイル | `Windowless\Profile` | `Desktop\Windowless\Profile` |
| テスト用クライアント | `Windowless\Client` | `Desktop\Windowless\Client` |

上の相対パスは `%LOCALAPPDATA%\XIVHeadless` が基準です。インストール時に [Install.ps1](../packaging/Install.ps1) がアプリ直下の `installation.json` に専用環境の場所を書き込みます。[Display.ps1](../tools/Display.ps1) は明示指定、インストール設定、開発版の既定値の順に参照します。

[build](../build) で依存ソフトをビルドし、[packaging](../packaging) で配布物を作成します。計測スクリプトは [benchmarks](../benchmarks) に置き、インストーラーには含めません。

上書き更新では、[描画DLLの更新処理](../tools/Update-TrialRenderer.ps1) が一時フォルダーに実行ファイルと既存のDLLをコピーし、そこでセットアップを実行します。
更新したDLLのハッシュを照合し、専用環境の `dxgi.dll` と `trial.json` を1ファイルずつ置き換えます。
起動前検査に失敗した場合はこの2ファイルを復元し、インストーラーがアプリを旧版に戻します。
この復元は検査エラー時に実行します。置き換え中にPCの電源が切れた場合の自動復旧は未対応です。
