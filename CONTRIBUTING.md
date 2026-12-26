# 開発と検証

Windows x64のPowerShell 7で、リポジトリ直下から実行します。[設計と変更箇所](docs/architecture.md) を先に確認すると、関連するプロジェクトを絞り込めます。

## ゲームなしで確認する

.NET 10 SDK と Node.js 24 を用意します。

```powershell
./build/Check.ps1
```

PowerShellの構文、ObserverとPreviewのビルド、C#のテスト、地図のモデルテストを確認します。出力は `artifacts/check` に分離します。Lumina がある環境では会話テキストのテストも実行します。GitHub Actionsでも同じスクリプトを使います。

## プラグインをビルドする

Dalamudの開発用DLLを用意します。既定の参照先は `%APPDATA%\XIVLauncher\addon\Hooks\dev` です。別の場所を使う場合は、DLLがあるディレクトリを `DALAMUD_HOME` に指定してください。

```powershell
dotnet build XIVHeadless.slnx -c Release
dotnet run --project tests -c Release
```

## インストーラーを作る

追加で Git、Visual Studio 2022 C++ ビルドツール、Windows SDK、.NET Framework 4.8、Python 3 と Windows 用の `py` ランチャーを使います。依存ソースは初回ビルド時に取得します。専用のゲームとランチャーを終了してから実行してください。

```powershell
./build/Build-Windowless.ps1
./build/Build-SurfaceLauncher.ps1 -Distribution
./tools/Test-TrialProfile.ps1
./packaging/Build-Installer.ps1
```

出力先は `artifacts/XIVHeadless-Setup.exe` です。標準パスにFFXIVがあるPCでは、以下のコマンドで一時フォルダーにインストールし、ゲームを起動せずに検査できます。テスト環境は一時フォルダーに残ります。

```powershell
./artifacts/XIVHeadless-Setup.exe --test
```

配布版は専用の `artifacts/DistributionLauncher` を使います。開発用の `-WithDisplay` の出力とは分けてください。パッケージ作成時には [依存関係](THIRD_PARTY.md) と [ランチャーのソース](launcher/README.md) を収録し、未登録のバイナリやライセンス文の欠落を検査します。配布前にテスト環境の `App/XIVLauncher-Source.zip` を別の場所に展開し、`./launcher/Build-Source.ps1` で再ビルドしてください。

## 変更を提出する前に

- 不具合修正には再現条件と、修正前に失敗するテストを添えてください。
- 描画を変更した場合は [実機検証](docs/results.md) を参考に、モード、時間、比較条件、測定できなかった項目を記録してください。
- 認証情報、キャラクター名、会話、ローカルパスを含むログやプロファイルはコミットしないでください。
- 自作の独立部分は [MIT](LICENSE)、ランチャー改変部分は [GPLv3](launcher/LICENSE) です。
