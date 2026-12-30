# 完全ヘッドレス用の軽量コピー

[Windows のセットアップ](windowless.md#初回セットアップ)で、通常版から軽量版を作るか、通常版がない PC に軽量版を新規インストールできます。
どちらも背景とキャラクターの高解像度テクスチャを省き、`sqpack` と `movie` を専用フォルダーに保存します。
起動前の検査は専用フォルダーで完結します。プレビューは使えません。

## ディスク使用量

Windows 版 `2026.11.25.0000.0000` の `sqpack` と `movie` を、同じ NTFS ボリューム上で比較しました。
233 ファイルのうち 44 ファイルで、195,728 件のテクスチャから高解像度の画像を取り除きました。

| 測定対象 | 通常版 | 軽量コピー |
| --- | ---: | ---: |
| ディスク使用量 | 121.26 GiB | 66.42 GiB |
| ファイルサイズの合計 | 121.26 GiB | 121.26 GiB |

**通常版を残すと、同じ PC で約 66 GiB の追加容量が必要です。**
両方を使いながら追加容量を抑えたい場合は、通常版とデータを共有する既定の構成を選んでください。

ディスク使用量は各ファイルの [GetCompressedFileSizeW](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-getcompressedfilesizew) の戻り値を合計しました。
差の 54.84 GiB（45.22%）には NTFS 圧縮の効果も含まれます。
画像を変更したアーカイブだけを圧縮した時点では 69.93 GiB でした。
残りの SqPack ファイルにも NTFS 圧縮をかけると、内容を保ったままさらに 3.51 GiB 減りました。
ゲーム本体の実行ファイル、ランチャー、プラグイン、プロファイルは集計から除いています。

## 新規インストールと追加の削減

通常版から作る場合、上の測定例では作成開始時に約 92 GiB の空きが必要でした。変換後の見積もり 83.36 GiB に、作業用の 8 GiB を加えた値です。
通常版と軽量版の両方を残すと `sqpack` と `movie` の合計は約 187.68 GiB です。
共有する場合、この 2 つのフォルダーは通常版の 121.26 GiB だけで済みます。

通常版がない場合は、初回取得用の XIVLauncher で手動ログインし、ダウンロードを承認します。
セットアップは指定した一時保存先に `XIVHeadless-Patches-<ID>` を作ります。
起動に必要な小さなファイルは先に展開し、大きなゲームデータはパッチの索引から直接読み出して軽量版に書き込みます。
この方法では比較元のサイズとして、索引から求めた展開後のファイルサイズを記録します。

**新規インストール時の通信量と空き容量のピークは未計測です。**
完成するまでは取得したパッチ一式と索引が残るため、同じドライブを使うと軽量版の作成に必要な空き容量だけでは足りません。
一時保存先には別のドライブを指定できます。取得用ランチャーの設定は PC 側の作業フォルダーに置きます。
起動前検査に成功すると、セットアップがパッチの作業フォルダーを削除します。中断した場合は再開するまで残してください。
テスト用パッチで作成と照合を確認しました。実際の配信サーバーからの取得は[今後の検証項目](../TODO.md)です。

66.42 GiB は今回の測定値です。
長辺の目安を 64 ピクセルから 4 ピクセルに下げても、追加で省ける画像はアーカイブ内で約 436 MiB と見積もりました。
この値は NTFS 圧縮後に空く容量とは異なります。
軽量コピーのうち、画像を変更していないファイルだけで 45.64 GiB を占めます。

## 軽量コピーの作成

[ビルド手順](../CONTRIBUTING.md) に従って、リポジトリ直下で `./build/Build-Windowless.ps1` と `./build/Build-SurfaceLauncher.ps1` を実行してください。
ここからは、通常版がある PC で開発用コマンドを使う手順です。

まず、PowerShell 7 で対象と必要な空き容量を確認します。
`$root` には `boot` と `game` があるフォルダーを指定します。

```powershell
$root = "${env:ProgramFiles(x86)}\SquareEnix\FINAL FANTASY XIV - A Realm Reborn"
$trial = "$env:LOCALAPPDATA\XIVHeadless\Compact"
dotnet run --project src/Compact -c Release -- plan "$root\game"
```

作成先にはスパースファイルと圧縮を使える NTFS が必要です。
上の測定環境では、作成前の見積もりは 83.36 GiB で、これに 8 GiB の空きを加えて容量を確認します。
作成先は通常版の外にある未作成のフォルダーを指定してください。

```powershell
./tools/New-Trial.ps1 -GameRoot $root -Windowless -Compact -Trial $trial -McpDll ''
./tools/Start-Trial.ps1 -Mode Warp -Display fixed -Trial $trial -ValidateOnly
```

この例では DalamudMCP を読み込みません。
キャラクター選択などを CLI から操作するには、作成時に [DalamudMCP](windowless.md#dalamudmcpに接続する) の DLL を `-McpDll` に指定してください。

作成が完了すると `$trial\compact-assets.json` に各ファイルの測定値が残ります。
次のコマンドは通常版が手元になくても使えます。
`CompactOnDiskAtBuild` は作成時、`CurrentOnDisk` は測定時のバイト数です。

```powershell
dotnet run --project src/Compact -c Release -- measure $trial
```

起動前には実行ファイルとこの記録のハッシュ、ゲームのバージョン、ファイル一覧、サイズ、更新日時をチェックします。
同じサイズと更新日時のまま内容だけを書き換えた場合は、このチェックでは検出できません。

## 中断したコピーを再開する

作成先に `compact-progress.json` があり、`trial.json` がまだない場合は再開できます。
容量不足やファイルの使用中など、中断の原因を解消してから、最初と同じ通常版と作成先を指定します。

```powershell
./tools/New-Trial.ps1 -GameRoot $root -Windowless -Compact -Trial $trial -Resume
./tools/Start-Trial.ps1 -Mode Warp -Display fixed -Trial $trial -ValidateOnly
```

初回のプラグイン設定を引き継ぐため、再開時は `-McpDll` と `-ExtraPlugin` を省きます。
完了したファイルは元データから計算した内容とバイト単位で照合します。件数が多いと読み取りに時間がかかります。
書きかけの1ファイルは先頭から作り直します。必要な空き容量は残りのファイルと8 GiBの予備領域から計算します。

通常版を更新した場合、作成中にファイルが変わった場合、以前のツールで作業記録が残っていない場合は、新しいフォルダーを指定して作り直してください。
起動できる状態のコピーには `-Resume` を使えません。

### 更新後の確認

通常版を更新したら、異なる `-Trial` を指定して次のコピーを作ります。切り替えるまでは両方の容量が必要です。

```powershell
$next = "$trial-next"
./tools/New-Trial.ps1 -GameRoot $root -Windowless -Compact -Trial $next -McpDll ''
./tools/Start-Trial.ps1 -Mode Warp -Display fixed -Trial $next -ValidateOnly
```

検査に失敗した場合は、以前の `$trial` を指定して起動前検査をやり直せます。古い版でサーバーに接続できるかどうかは、ゲーム側の必要バージョンに依存します。
開発版は既存のフォルダーを削除したり、自動で起動先を切り替えたりしません。

## 容量の内訳を調べる

`compact-assets.json` を残しておくと、軽量コピーを削除した後でも作成時の内訳を確認できます。
`breakdown` はこの記録だけを読みます。現在の使用量を調べる場合は `measure` を使います。

```powershell
$report = dotnet run --project src/Compact -c Release -- breakdown "$trial/compact-assets.json" | ConvertFrom-Json
$report.Groups | Format-Table Name, Files, Textures, LogicalBytes, OnDisk
```

ファイル名の先頭2桁を [Luminaの分類](https://github.com/NotAdam/Lumina/blob/master/src/Lumina/Data/Repository.cs#L23-L40) と照合しました。
上の測定例で、ディスク使用量が大きい順に並べると次のとおりです。

| 分類 | ファイル数 | 画像を変更した件数 | ディスク使用量 |
| --- | ---: | ---: | ---: |
| `03` イベント | 25 | 0 | 20.06 GiB |
| `02` 背景 | 112 | 90,555 | 13.15 GiB |
| `06` UI | 6 | 0 | 8.55 GiB |
| `04` キャラクター | 9 | 80,153 | 5.68 GiB |
| `0c` 音楽 | 19 | 0 | 5.42 GiB |
| `07` 効果音など | 4 | 0 | 4.40 GiB |
| `08` 視覚効果 | 4 | 0 | 3.67 GiB |
| `movie` 動画 | 19 | 0 | 3.16 GiB |
| `01` 背景の共通データ | 4 | 25,020 | 1.97 GiB |
| その他 | 31 | 0 | 0.35 GiB |

### ほかの分類に同じ削減処理を適用できるか

`--survey` は対象外のSqPackの索引とヘッダーを読み、現在の変換条件に合う画像を数えます。
更新済みの通常版と、次節の照合に使う開発用DLLが必要です。コピーは作りません。

```powershell
dotnet run --project tests/CompactCheck -c Release -- "$root\game" --survey
```

35ファイルの690,184件を調べたところ、条件に合う画像は `00` の16件でした。
省けるデータの合計はアーカイブ内で109,440バイトです。NTFS上で同じ量の空きが増えるとは限りません。
この結果から、軽量コピーの画像変換は引き続き `01`、`02`、`04` に限定しています。

## データの照合

通常版と軽量コピーの両方がある状態で、次のコマンドで全ファイルを照合できます。
`Lumina.dll`、`Lumina.Excel.dll`、`TerraFX.Interop.Windows.dll` の参照先は [プラグインのビルド](../CONTRIBUTING.md#プラグインをビルドする) と同じです。

```powershell
dotnet run --project tests/CompactCheck -c Release -- "$root\game" $trial
```

検証プログラムは両方の画像を Lumina で展開し、解像度ごとの位置と画素データを照合します。
省いた領域は読み出すとすべてゼロになることを確認し、変更対象外は元ファイルとバイト単位で比較します。

次の 2 つのテストはゲームを起動せずに実行できます。

```powershell
dotnet run --project tests/CompactCheck -c Release -- "$root\game" $trial --zones
dotnet run --project tests/CompactCheck -c Release -- "$root\game" $trial --warp
```

`--zones` は通常版と軽量コピーのエリア一覧と地図一覧を比べ、ゲーム内のパスで読み出したデータを照合します。
上の環境で参照できたレベル定義 596 件、配置ファイル 1,192 件、地図画像 1,126 件はすべて一致しました。

`--warp` は軽量コピーのテクスチャを展開し、WARP で [Direct3D 11 のテクスチャ](https://learn.microsoft.com/windows/win32/api/d3d11/nf-d3d11-id3d11device-createtexture2d) とシェーダーから参照するためのビューを作ります。
上の環境では 8 形式の 195,728 件すべてについて、計 1,354,062 段を読み込めました。
このテストではテクスチャへの参照を 1 件ずつ解放し、1,024 件ごとに [Flush](https://learn.microsoft.com/windows/win32/api/d3d11/nf-d3d11-id3d11devicecontext-flush) を呼びます。
全件を読み込む間の検証プログラムのワーキングセットは最大 169.73 MiB でした。

## WARP でのメモリ使用量

各回を別プロセスで実行します。
通常版の測定だけで数 GiB のメモリを使います。

```powershell
foreach ($copy in 'source', 'compact', 'compact', 'source') {
    dotnet run --project tests/CompactCheck -c Release -- "$root\game" $trial "--sample-$copy"
    if ($LASTEXITCODE) { throw "Measurement failed for $copy" }
}
```

テストは変更対象を 256 件ごとに区切り、各区間の 129 件目を選びます。
各回とも、選んだ 765 件について通常版と軽量コピーの両方を展開し、サンプルに含まれない同じ画像を 1 件読み込んでウォームアップしました。
続いて測定対象の画像だけを WARP に保持させ、その前後でテストプロセスのプライベートバイトを比較しました。

| 測定順 | 読み込んだ画像 | 展開後のデータ量 | WARP で保持したときの増加量 |
| ---: | --- | ---: | ---: |
| 1 | 通常版 | 321.28 MiB | 2,455.39 MiB |
| 2 | 軽量コピー | 2.11 MiB | 20.79 MiB |
| 3 | 軽量コピー | 2.11 MiB | 20.74 MiB |
| 4 | 通常版 | 321.28 MiB | 2,455.50 MiB |

画像の選択は実際のエリアごとの読み込み頻度を反映していません。
ゲーム本体のメモリ使用量はこの値からは分かりません。

## 専用ランチャーの起動

```powershell
./tools/Start-Trial.ps1 -Mode Warp -Display fixed -Trial $trial -ManualLogin
```

**更新や修復を求められたらキャンセルしてください。**
通常版があれば更新してから、新しいフォルダーに軽量版を作り直してください。セットアップ版では[更新後の再設定](windowless.md#ゲームを更新した後の再設定)に従います。
ゲームデータの入ったフォルダーは配布物に含めないでください。

## 画像を省く仕組み

ゲーム内のテクスチャには、同じ画像が複数の解像度で格納されています。
この画像の組を **ミップマップ** と呼びます。
軽量コピーでは既存の低解像度の画像をそのまま残します。

対象は `01`、`02`、`04` で始まる Windows 用 SqPack のうち、縦横が 2 の累乗で、格納形式を確認できた 2D テクスチャです。
長辺 64 ピクセルを目安に、最低 3 段階の解像度と短辺 4 ピクセルを確保します。
モデル、地形の当たり判定、UI、音声、ムービーは元のままです。

索引が指す位置を変えずに、各画像のヘッダーと解像度ごとの位置を更新します。
取り除いた部分には [スパースファイル](https://learn.microsoft.com/windows/win32/fileio/sparse-files) を使います。
画像を変更したアーカイブと、`sqpack` 内の 1 MiB 以上のファイルには [NTFS 圧縮](https://learn.microsoft.com/windows/win32/api/winioctl/ni-winioctl-fsctl_set_compression) をかけます。
スパース領域や圧縮を維持しない方法でコピーすると、ディスク使用量が増えることがあります。
