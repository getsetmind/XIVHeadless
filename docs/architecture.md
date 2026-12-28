# プロセスと責務

ゲームの状態はDalamudの更新スレッドで読み取ります。観測画面とプレビューは別プロセスです。どちらを終了してもゲームは終了しません。

```mermaid
flowchart LR
    Mode[XIVHeadless] -->|環境変数| Launcher[XIVLauncher]
    Launcher -->|起動時の設定| Game
    subgraph Game[FFXIV]
        Plugin[Plugin] --> Sampler[Observation]
        Plugin --> Render[Rendering]
        Render --> Native[DXGI / D3D11]
    end
    CLI[xh] <-->|名前付きパイプ| Plugin
    Browser[観測画面] -->|localhost GET| CLI
    Native -->|共有メモリ上の画像| Preview
    Preview -->|表示中の通知| Native
```

## 変更する場所

| 変更内容 | 主な実装 | 守る条件 |
| --- | --- | --- |
| ゲームの状態を読む | [Observation](../src/Plugin/Observation) | ゲームのオブジェクトを応答に持ち出さず、更新スレッド上で値に変換する |
| 描画を止める・戻す | [Rendering](../src/Plugin/Rendering) | 自分で変更したフラグだけを戻す |
| 通信形式を変える | [Protocol](../src/Protocol) | 既存のコマンド番号とJSONの互換性を確認する |
| 地図とCLIを変える | [Observer](../src/Observer) | 履歴と選択状態をプロセスごとに分ける |
| 映像を表示する | [Preview](../src/Preview) と [native](../native) | ビューアーが応答しなくてもゲームの更新を止めない |
| 起動時の設定を変える | [起動モード](../tools/DisplayMode.ps1) と [起動処理](../tools/Start-Trial.ps1) | 通常版の設定に書き込まない |

### 観測と制御

[Plugin.cs](../src/Plugin/Plugin.cs) がDalamudのイベント、チャットコマンド、IPC、名前付きパイプの登録と解除を担当します。パイプの受信処理はゲームの更新スレッドに処理を渡します。Dalamud IPC のスナップショットは更新スレッドからの呼び出しだけを受け付けます。

パイプの要求は4バイトの整数です。[RenderCommand](../src/Protocol/RenderCommand.cs) が値の範囲とコマンドの意味を定義し、[Wire](../src/Protocol/Wire.cs) が送受信を担当します。CLIとゲーム内コマンドは同じ入力判定を使います。HTTPは読み取り専用です。キャラクター操作には独立したDalamudMCPを使います。

通信コードは必要なプロジェクトだけにソースとして組み込みます。プラグインに共通DLLの配布が増えず、共有メモリしか使わないプレビューは通信コードに依存しません。

[Sessions](../src/Observer/Sessions.cs) はHTTPリクエストに応じて対象のゲームを探します。
同じプロセスからデータを取得中なら、次のリクエストもその結果を使います。
複数のゲームを表示する場合は、応答の遅いゲームを待たずに他のゲームの状態を配信します。
最後の接続が閉じると、処理中の要求を終えて次のアクセスを待ちます。

### 描画の復帰条件

[RenderController](../src/Plugin/Rendering/RenderController.cs) は毎フレーム、エリア、戦闘、イベント、プレビューの状態を確認します。[RenderLease](../src/Plugin/Rendering/RenderLease.cs) はフラグの所有と期限を管理します。別の処理が先に停止していた場合、そのフラグを解除しません。レンダーマネージャーの変更、期限切れ、手動解除は回帰テストの対象です。

切替モードではプレビューが閉じると描画の転送を停止し、条件が安定してから3D処理を休止します。描画の転送停止と3D処理の休止は別々に計測します。[実測結果](results.md) に測定条件を記載しています。

待機中の更新頻度は描画モジュールが制御します。
ゲーム内プラグインがD3D11デバイスに有効期限を書き込み、描画モジュールがPresentの間隔を100 ms以上に調整します。
有効期限は1秒で、プラグインが400 msごとに更新します。
プレビューを開いている間は、画像を転送しない4フレームも含めて制限を外します。
描画モジュールがこの機能に未対応の場合は、従来の更新頻度を維持します。

プレビューの有効期限は [PreviewClock](../src/Shared/PreviewClock.cs) と描画モジュールの両方で、Windowsの [GetTickCount64](https://learn.microsoft.com/windows/win32/api/sysinfoapi/nf-sysinfoapi-gettickcount64) を使います。
プレビュー用の共有メモリは [SEC_RESERVE](https://learn.microsoft.com/windows/win32/api/winbase/nf-winbase-createfilemappinga) でアドレス範囲を予約し、転送する画像に必要なページをコミットします。
読み手が最初から全域を開くと [.NETが未使用ページもコミットする](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.IO.MemoryMappedFiles/src/System/IO/MemoryMappedFiles/MemoryMappedView.Windows.cs) ため、最初はヘッダーだけを開きます。

## 開発版とインストール版

| 対象 | 開発版 | インストール版 |
| --- | --- | --- |
| 起動ファイル | リポジトリ直下 | `Desktop\App` |
| プロファイル | `Windowless\Profile` | `Desktop\Windowless\Profile` |
| テスト用クライアント | `Windowless\Client` | `Desktop\Windowless\Client` |

上の相対パスは `%LOCALAPPDATA%\XIVHeadless` が基準です。インストール時に [Install.ps1](../packaging/Install.ps1) がアプリ直下の `installation.json` に専用環境の場所を書き込みます。[Display.ps1](../tools/Display.ps1) は明示指定、インストール設定、開発版の既定値の順に参照します。

[build](../build) で依存ソフトをビルドし、[packaging](../packaging) で配布物を作成します。計測スクリプトは [benchmarks](../benchmarks) に置き、インストーラーには含めません。
