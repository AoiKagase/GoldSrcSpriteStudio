# ADR 0002: ビルド環境・固定依存

確認日: 2026-11-25。

## 背景・選択肢
開始環境にはSDK 11.0.100/9.0等と.NET10 runtime 10.0.15があり、SDK10はなかった。
SDK11へのroll-forwardかローカルSDK10導入を比較し、再現性のため公式dotnet-installでSDK10.0.404を`.tools/dotnet`に導入した。
`global.json`は10.0.404、rollForward disable。`scripts/dotnet.ps1`はCLI_HOMEもプロジェクト内に隔離する。OS全体のSDK設定は変更しない。

## 決定・根拠
NuGet v3 flat-containerの公開metadata/nuspecで安定版と依存を確認。
Avalonia/Desktop/Fluent/Headlessは12.2.0、MVVM Toolkit 8.4.2。
Avalonia.Skia 12.2.0 nuspecのSkiaSharp依存3.119.4に画像層も合わせ、最新4系列への無検証更新を避ける。
Linux native assetsも3.119.4。Core/FormatsはBCLのみ。
xUnitは全テストでv3 3.2.2。Avalonia.Headless.XUnit12.2.0も同じ3.2.2へ依存する。
当初VSTestを試したが、ローカルTCPが別ポートへ転送されhandshake timeoutとなることを診断ログで確認したため、Microsoft Testing Platform1.9.1による実行へ統一。アプリにネットワーク依存はない。
Test SDK18.12.0、VS runner4.0.1。詳細はDirectory.Packages.propsおよび各packages.lock.json。
Central Package Managementとlock fileを採用し、CIは`restore --locked-mode`。更新時は明示的にlockを更新する。
発行後のlocked restoreでNU1004を再現したため、全projectで`RuntimeIdentifiers=win-x64`を共通指定する。これはrestore時の候補であり、通常build/testはRIDなしのnet10.0のまま。self-contained publishと通常restoreが異なるRID集合で同じlock fileを更新することを防ぐ。Linux/macOS CIもnet10.0としてビルドする。
最小CLIの構文は少数の固定コマンドであり、System.CommandLineへの追加依存を避けて独自の厳密parserとする。契約は既存仕様を維持。

## ライセンス・影響
本アプリのライセンスは未決定であり新規宣言しない。
Avalonia、CommunityToolkit.Mvvm、SkiaSharp、xUnit等はNuGet metadata上MIT（個別依存・native componentのnoticeも配布時に確認）。
Valve SDKは仕様根拠のみ。GPLのXash3Dコードはコピーしない。
第三者ライセンス一覧は`docs/THIRD_PARTY_NOTICES.md`へ別途記録する。
サンドボックス内では外部DNSが失敗するためrestore/公式資料取得は権限付きで実施。通常build/testはオフライン可能。
MSBuildはローカルの子プロセス通信待ちを避けるためwrapperで単一ノード・再利用なし。Windows junctionの回帰テストはsandboxでは作成が拒否されるため、通常Windowsプロセスで実行する。CIでは標準runnerの権限を使う。
