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

### 描画の復帰条件

[RenderController](../src/Plugin/Rendering/RenderController.cs) は毎フレーム、エリア、戦闘、イベント、プレビューの状態を確認します。[RenderLease](../src/Plugin/Rendering/RenderLease.cs) はフラグの所有と期限を管理します。別の処理が先に停止していた場合、そのフラグを解除しません。レンダーマネージャーの変更、期限切れ、手動解除は回帰テストの対象です。

切替モードではプレビューが閉じると描画の転送を停止し、条件が安定してから3D処理を休止します。描画の転送停止と3D処理の休止は別々に計測します。[実測結果](results.md) に測定条件を記載しています。

## 開発版とインストール版

| 対象 | 開発版 | インストール版 |
| --- | --- | --- |
| 起動ファイル | リポジトリ直下 | `Desktop\App` |
| プロファイル | `Windowless\Profile` | `Desktop\Windowless\Profile` |
| テスト用クライアント | `Windowless\Client` | `Desktop\Windowless\Client` |

上の相対パスは `%LOCALAPPDATA%\XIVHeadless` が基準です。インストール時に [Install.ps1](../packaging/Install.ps1) がアプリ直下の `installation.json` に専用環境の場所を書き込みます。[Display.ps1](../tools/Display.ps1) は明示指定、インストール設定、開発版の既定値の順に参照します。

[build](../build) で依存ソフトをビルドし、[packaging](../packaging) で配布物を作成します。計測スクリプトは [benchmarks](../benchmarks) に置き、インストーラーには含めません。
