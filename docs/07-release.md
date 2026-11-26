# CI・配布・ライセンス

GitHub ActionsでWindows/Linux/macOSのrestore/build/testを段階的に実行。Windows x64を必須配布対象にし、Linux/macOSはネイティブ依存の実機検証後に配布対象とする。SDKとNuGetを固定し、依存脆弱性検査（`dotnet list package --vulnerable --include-transitive` またはSDK対応の同等コマンド）を実施。

```
dotnet publish src/SpriteStudio.Desktop -c Release -r win-x64 --self-contained true
dotnet publish src/SpriteStudio.Cli -c Release -r win-x64 --self-contained true
```
初期はフォルダ配布をZIP化。single-file、trimming、Native AOTはネイティブ依存とAvaloniaの動作を検証するまで必須にしない。署名やインストーラーは将来。リリースにはバージョン、SHA-256、README、変更履歴、第三者ライセンス、既知の制限を添付。

アプリ自体のライセンスはユーザー未決定。勝手にMIT/GPL等を宣言しない。依存と参照コードのライセンスは個別確認。Valve SDKや既存ツールのコードをコピーせず、仕様確認と独自実装を優先。商標やゲーム素材の再配布も別途確認する。

## Phase 2検証版
Windows x64自己完結版は`artifacts/publish/phase02/desktop`と`cli`へ発行する。旧発行物は保持し、README・docs・第三者通知・相対ファイル名のSHA256SUMSを添付する。Desktopは生成XAMLの作業パス混入を避けるためデバッグ情報を発行しない（ADR0007）。T15の商用エンジン実表示は未確認。

## Phase 3検証版
発行先は`artifacts/publish/phase03/desktop`と`cli`。Phase 2を保全した別フォルダーとし、docs・第三者通知・SHA256SUMSを添付する。追加のシート/一括/Quakeコマンドは`scripts/smoke-library.py --published`で検証する。正式リリースとは扱わず、エンジン/DPI/クリーンOS未検証を添付資料に明記する。
