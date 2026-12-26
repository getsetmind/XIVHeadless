# XIVHeadless

日本語 · [English](README.en.md) · [简体中文](README.zh-CN.md)

Windows版のFFXIVを、ゲームウィンドウを作らずに起動します。ログイン後はブラウザーの地図でキャラクターの位置や周囲の敵を確認できます。複数起動しているときは、キャラクターを選ぶと地図と履歴が切り替わります。

ゲーム画面が必要なときだけ、スタートメニューから `XIVHeadless Preview` を開きます。5フレームに1回の更新で、閉じるか最小化すると描画が止まります。

プレビューは見るだけです。マウスやキー入力はゲームに届きません。キャラクター選択や移動には、開発版で [DalamudMCP](docs/windowless.md#dalamudmcpに接続する) を別途設定してください。

## 初回起動

Windows x64、PowerShell 7、更新済みのFFXIVが必要です。配布版はSteamアカウントに対応していません。

1. 普段のゲームとランチャーを終了し、`XIVHeadless-Setup.exe` を実行します。場所を聞かれたら、`boot` と `game` が入ったフォルダーを選びます。
2. スタートメニューの `XIVHeadless` を開き、手動でログインします。初期設定の「切替モード」でプレビューが使えます。
3. `XIVHeadless Observe` を起動して、ブラウザーで [地図を開きます](http://127.0.0.1:17351/)。画面右上で表示言語を選べます。

プレビューを使わない場合は、ログイン前に「設定 → ゲーム設定 → XIVHeadless」で「完全ヘッドレス」を選びます。起動後にモードを変更するにはゲームの再起動が必要です。

## ランチャーと更新

同梱しているのは [goatcorp/XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher) に表示設定を追加した専用版です。スクウェア・エニックス公式のランチャーは同梱していません。専用版の設定は `%LOCALAPPDATA%\XIVHeadless\Desktop` に保存します。

**専用版で更新や修復を求められたらキャンセルしてください。** `movie` と `sqpack` は普段のFFXIVと共有しています。ゲーム本体は普段の環境で更新し、その後に専用環境を作り直してください。

[地図とCLI](docs/observer.md) · [ビルド手順](CONTRIBUTING.md) · [設計](docs/architecture.md) · [実機での測定結果](docs/results.md)

独立した自作部分は [MIT](LICENSE)、XIVLauncherの改変部分は [GPLv3](launcher/LICENSE) です。[外部ライブラリのライセンス](THIRD_PARTY.md)
