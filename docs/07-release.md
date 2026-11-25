# CI・配布・ライセンス

GitHub ActionsでWindows/Linux/macOSのrestore/build/testを段階的に実行。Windows x64を必須配布対象にし、Linux/macOSはネイティブ依存の実機検証後に配布対象とする。SDKとNuGetを固定し、依存脆弱性検査（`dotnet list package --vulnerable --include-transitive` またはSDK対応の同等コマンド）を実施。

```
dotnet publish src/SpriteStudio.Desktop -c Release -r win-x64 --self-contained true
dotnet publish src/SpriteStudio.Cli -c Release -r win-x64 --self-contained true
```
初期はフォルダ配布をZIP化。single-file、trimming、Native AOTはネイティブ依存とAvaloniaの動作を検証するまで必須にしない。署名やインストーラーは将来。リリースにはバージョン、SHA-256、README、変更履歴、第三者ライセンス、既知の制限を添付。

アプリ自体のライセンスはユーザー未決定。勝手にMIT/GPL等を宣言しない。依存と参照コードのライセンスは個別確認。Valve SDKや既存ツールのコードをコピーせず、仕様確認と独自実装を優先。商標やゲーム素材の再配布も別途確認する。
