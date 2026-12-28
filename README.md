# XIVHeadless

日本語 · [English](README.en.md) · [简体中文](README.zh-CN.md)

Windows版のFFXIVを、ゲームウィンドウを作らずに起動します。ログイン後はブラウザーの地図でキャラクターの位置や周囲の敵を確認できます。複数起動しているときは、キャラクターを選ぶと地図と履歴が切り替わります。

ゲーム画面が必要なときだけ、スタートメニューから `XIVHeadless Preview` を開きます。5フレームに1回の更新で、閉じるか最小化すると描画が止まります。

プレビューは見るだけです。マウスやキー入力はゲームに届きません。キャラクター選択や移動には、開発版で [DalamudMCP](docs/windowless.md#dalamudmcpに接続する) を別途設定してください。

プレビューを閉じて通常状態のキャラクターが静止していると、ゲームの更新は毎秒10回までに制限されます。
移動を始めるかプレビューを開くと制限が外れます。
[自動休止の条件と解除方法](docs/windowless.md#ヘッドレス起動とプレビュー)も参照してください。

## 初回起動

Windows x64、PowerShell 7、更新済みのFFXIVが必要です。配布版はSteamアカウントに対応していません。

1. 普段のゲームとランチャーを終了し、[Releases](https://github.com/getsetmind/XIVHeadless/releases) から `XIVHeadless-Setup.exe` をダウンロードして実行します。場所を聞かれたら、`boot` と `game` が入ったフォルダーを選びます。
2. スタートメニューの `XIVHeadless` で「切替モード」を選び、XIVLauncherで手動ログインします。
3. `XIVHeadless Observe` を起動して、ブラウザーで [地図を開きます](http://127.0.0.1:17351/)。画面右上で表示言語を選べます。

プレビューが不要なら「完全ヘッドレス」を選びます。次回は前回のモードが選択されています。モードの変更はゲームの起動前に行います。

## ランチャーと更新

対応する [XIVLauncher](https://github.com/goatcorp/FFXIVQuickLauncher) がインストール済みならそのまま使います。未導入または未対応の場合は、本家のソースをダウンロードしてPC上でビルドします。初回は数分かかります。.NET 10 SDK がない場合は一時的に約290 MiBのSDKも取得します。専用環境は `%LOCALAPPDATA%\XIVHeadless\Desktop` に作成します。

**専用版で更新や修復を求められたらキャンセルしてください。** `movie` と `sqpack` は普段のFFXIVと共有しています。ゲーム本体は普段の環境で更新し、その後に専用環境を作り直してください。

[地図とCLI](docs/observer.md) · [ビルド手順](CONTRIBUTING.md) · [設計](docs/architecture.md) · [実機での測定結果](docs/results.md)

[MIT License](LICENSE) · [外部ライブラリのライセンス](THIRD_PARTY.md)
