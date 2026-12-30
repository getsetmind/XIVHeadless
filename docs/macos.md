# Macでゲームウィンドウを作らずに起動する

**Apple Silicon向けの検証版です。**
WindowsとLinux上のWineではテストアプリで検証しました。
Mac実機でのAPFS複製、DXMT、FFXIVの起動、ワールド入場と負荷は未確認です。

[XIV on Mac](https://www.xivmac.com/) のWineとDXMTを使います。
作成を止める対象はゲームのメインウィンドウ `FFXIVGAME` です。
XIV on Macのログイン画面とターミナルは開きます。エラー画面が表示される場合もあります。

## 初回の準備

1. 普段のXIV on MacでFFXIVを更新し、通常起動できることを確認します。
2. ゲームとXIV on Macを終了します。
3. `XIVHeadless-macOS.zip` を新しいフォルダーに展開します。ターミナルで展開先の `XIVHeadless` に移動します。
4. 次の2行を順に実行します。ここではゲームもランチャーも起動しません。

```bash
./XIVHeadless.command check
./XIVHeadless.command prepare
```

`check` はテストアプリで固定モードと切替モードを試し、別プロセスから1280×720の画像を読みます。
`fixed`、`switchable`、`session` の3件で `surface verified` と表示されたら成功です。
`session` だけが失敗した場合も、固定モードは単独で試せます。

`prepare` は専用のゲームを用意し、ファイルを検査します。
`Private client verified` が成功の目印です。次回からは起動時に自動で検査します。
準備が中断したときは、同じ設定で `prepare` をもう一度実行してください。
作成途中のフォルダーは使わず、検査が終わったものだけを起動します。

### 外付けドライブを使う場合

通常版と専用のゲームは**同じAPFSボリューム**に置いてください。
通常版が外付けドライブにある場合は、同じドライブに空のフォルダーを用意し、起動に使うターミナルで保存先を指定します。

```bash
mkdir -p "/Volumes/Games/XIVHeadless"
export XIVHEADLESS_CLIENT_ROOT="/Volumes/Games/XIVHeadless"
```

通常版の場所はXIV on Macの設定から読み取ります。
別のゲームやアプリを使うときだけ、該当するパスを指定します。

```bash
export XIVHEADLESS_GAME_ROOT="/Volumes/Games/ffxiv"
export XIVHEADLESS_XOM_APP="$HOME/Applications/XIV on Mac.app"
```

`XIVHEADLESS_GAME_ROOT` には `boot` と `game` のあるフォルダーを指定します。
`XIVHEADLESS_XOM_APP` を変更した場合、確認用のターミナルでも同じ設定を使います。

## 起動とログイン

| コマンド | 動作 |
| --- | --- |
| `./XIVHeadless.command fixed` | 完全ヘッドレス。プレビューの画像領域を作りません。 |
| `./XIVHeadless.command switchable` | プレビューを開いたときだけ5フレームに1回描画します。 |

引数を省略すると切替モードです。選んだモードの事前テストと専用ファイルの検査が通ると、XIV on Macが起動します。
この起動では自動ログインをオフにします。XIV on Macで手動ログインしてください。
通常のゲームウィンドウが開いた場合は、ウィンドウレス起動に失敗しています。

プレビューは閲覧専用です。キャラクター選択や移動には別途操作環境が必要です。
Windows用の地図サーバーとDalamudMCPはこのZIPに含まれていません。

## ゲームの確認

ゲームの初期化が終わったら、別のターミナルで同じフォルダーに移動します。
複数のゲームが見つかったときは、表示されたWineのPIDをコマンドの末尾に付けます。例は `./XIVHeadless.command verify 112` です。

| コマンド | 確認すること |
| --- | --- |
| `./XIVHeadless.command verify` | `DXMT game verified` が出れば、WineMetalを読み込み、ウィンドウのない描画先で15フレーム以上進んでいます。タイトル画面でも通ります。 |
| `./XIVHeadless.command world` | `DXMT world verified` が出れば、同じエリアで3回続けてプレイヤーを確認し、ゲームと描画の両方が進んでいます。同梱のプラグインが必要です。 |
| `./XIVHeadless.command preview` | 切替モードでプレビューを開きます。閉じるか最小化すると画像の転送が止まります。 |
| `./XIVHeadless.command measure` | 約30秒間、更新回数、転送した画像の枚数、描画命令の件数を測ります。 |

`world` と待機中の自動休止を使うには、通常起動で [Dalamudを有効にし](https://www.xivmac.com/user-guide/plugins)、[Dev Plugin Locations](https://dalamud.dev/faq/getting-started/) に同梱の `plugin/XIVHeadless.dll` を登録します。
同じフォルダーに `XIVHeadless.json` を置いてください。
他のコマンドはプラグインなしでも使えます。

### 待機中の負荷を比べる

同じ場所で静止し、プレビューを閉じてから10秒待って `measure` を実行します。
次にプレビューを開き、同じ解像度のまま再び測ります。各回の計測中はプレビューの状態を変えないでください。

- `updates` は描画処理の更新回数、`previews` は実際に転送した画像の枚数です。
- `forwarded` は描画デバイスに渡したDraw命令、`skipped` は止めたDraw命令の件数です。
- CPUは1論理コアを100%としたゲームプロセスの値です。メモリはワーキングセットの平均と測定中に観測した最大値です。どちらもWineが返した値を使い、取得できないときは `unavailable` と表示します。
- GPU使用率やMac全体の消費メモリは測定しません。

## 更新と保存場所

[XIV on Macはログイン後にパッチを自動適用する場合があります](https://github.com/marzent/XIV-on-Mac/blob/a784901e1e115badeee8c652253ea97403a5886c/XIV%20on%20Mac/Launcher/LauncherModel.swift#L318-L321)。
この版では `boot`、`sqpack`、`movie` に [APFSのクローン](https://github.com/apple-oss-distributions/xnu/blob/main/bsd/man/man2/clonefile.2#L42-L85) を使います。
最初はデータ領域を共有し、書き換えた分だけ追加の容量を使います。
クローンに失敗したら起動を中止します。以前の検証版で作った通常版へのリンクは再利用しません。

更新するときは専用環境を終了し、普段のXIV on Macでゲームを更新してください。
専用側と通常版の内容が一致しないときは、通常版の更新後に `prepare` を再実行します。
ZIPの展開先を移動しただけなら、同じ専用フォルダーを再利用します。

既定の保存先は `~/Library/Application Support/XIVHeadless` です。

| 場所 | 内容 |
| --- | --- |
| `Client-*` | 専用ゲーム。保存先を変えた場合は `XIVHEADLESS_CLIENT_ROOT` の下に作ります。古い版は自動削除しません。 |
| `Prepare.*` | 準備中の一時フォルダー。強制終了した場合に残ることがあります。 |
| `Config` | 専用のゲーム設定 |
| `check-fixed.log`、`check-switchable.log` | 各モードの事前テスト結果 |
| `check-session.log` | プレビュー転送のテスト結果 |
