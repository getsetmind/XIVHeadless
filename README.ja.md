# XIVHeadless

[English](README.md) · 日本語 · [简体中文](README.zh-CN.md)

FFXIV の Windows 版を、ゲームのメインウィンドウを作らずに起動します。
ログインは XIVLauncher の画面で行います。
ワールドに入ると、ブラウザーで現在地や周囲の敵を確認できます。

**Windows では [DalamudMCP](https://github.com/getsetmind/DalamudMCP) との併用をおすすめします。**
地図とプレビューは閲覧専用です。
キャラクターを選んだり、NPC に話しかけたりするには DalamudMCP を使います。
セットアップ版には同梱していないので、[開発版での接続手順](docs/windowless.md#dalamudmcpに接続する)に沿って別途用意してください。

## Windows で起動する

Windows x64 と PowerShell 7 が必要です。
Steam アカウントには対応していません。
[Releases](https://github.com/getsetmind/XIVHeadless/releases) から `XIVHeadless-Setup.exe` をダウンロードしてください。

1. ゲームとランチャーを閉じて `XIVHeadless-Setup.exe` を実行します。
2. 初回は、セットアップが選んだ保存方法を確認します。
   別の方法を選ぶこともできます。

   | この PC の状態 | 既定の動作 |
   | --- | --- |
   | 通常版がある | 大きなゲームデータを共有。独立した軽量版も選べます |
   | 通常版が見つからない | 軽量版を新規インストール（実験版）。通常版の場所を手動で指定することもできます |
   | XIVHeadless が導入済み | 現在の保存方法とプロファイルを引き継いで更新 |

3. スタートメニューの `XIVHeadless` を開き、XIVLauncher で手動ログインします。
   共有した場合は起動時に「切替モード」を選ぶと、`XIVHeadless Preview` で5フレームに1回、映像を確認できます。
4. `XIVHeadless Observe` を起動し、同じ PC で[観測画面](http://127.0.0.1:17351/)を開きます。
   地形を描くには [vnavmesh のキャッシュ](docs/observer.md#現在地を確認する)が必要です。

複数のクライアントを起動している場合、観測画面でキャラクターを選ぶと地図と履歴が切り替わります。
DalamudMCP の操作先は変わりません。

プレビューを閉じるか最小化すると、映像の転送が止まります。
どちらの起動モードでも、[待機中の条件](docs/windowless.md#ヘッドレス起動とプレビュー)を満たすとゲームの更新を毎秒10回までに抑えます。

**軽量版は完全ヘッドレス専用で、保存先には NTFS が必要です。**
プレビューを使う場合や、同じ PC に通常版を残す場合は共有がおすすめです。
通常版から作ったときは事前に約 92 GiB の空きが必要で、完成後は 66.42 GiB を使いました。

新規インストールでは、別途パッチの一時保存先を選び、取得用の XIVLauncher で手動ログインしてダウンロードを承認します。
テスト用パッチで作成と起動前検査を確認しました。
実際の配信サーバーからの取得と、この方法で作った環境でのワールド入場は未確認です。
詳しくは[初回セットアップ](docs/windowless.md#初回セットアップ)をご覧ください。

## ゲームを更新するとき

**普段の起動時に専用ランチャーが更新や修復を求めたら、キャンセルしてください。**
共有中の `sqpack` と `movie` への変更は通常版にも反映されます。
軽量版をそのまま更新すると、作成時の記録とファイルが一致しなくなります。
保存方法に応じて[専用環境を作り直します](docs/windowless.md#ゲームを更新した後の再設定)。

## Mac で試す

[Releases](https://github.com/getsetmind/XIVHeadless/releases) の `XIVHeadless-macOS.zip` は Apple Silicon 向けの検証版です。
XIV on Mac と更新済みの FFXIV を用意し、[Mac の手順](docs/macos.md)に沿って同じ APFS ボリュームに専用のクローンを作ります。
Mac 実機での起動とワールド入場は未確認です。
[ソースからビルドする手順](CONTRIBUTING.md#mac用の検証版を作る)もあります。

## 関連資料

- [Windows のセットアップと起動](docs/windowless.md) / [観測画面と CLI](docs/observer.md)
- [開発とテスト](CONTRIBUTING.md) / [設計](docs/architecture.md) / [測定結果](docs/results.md)
- [ゲームデータの軽量コピーと再開](docs/compact.md) / [今後の作業](TODO.md)

[MIT](LICENSE) · [初回取得用のランチャー変更は GPLv3](platform/windows/Download/COPYING) · [外部ライブラリ](THIRD_PARTY.md)
