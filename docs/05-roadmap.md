# 実装ロードマップ

各Phaseは独立したコミット群と受入ゲートを持つ。作業順は推奨であり期間見積もりではない。

## Phase 0：基盤
- [ ] SDK・NuGet・対応OS確認、依存バージョン固定（Directory.Packages.props、global.json、lock file方針）。
- [ ] 一次資料調査、仕様とライセンスのADR。
- [ ] solution、層別project、xUnit、CI、.editorconfig、.gitignore。
- [ ] 合成fixture generator。最小のv2 single/groupデータ。
ゲート：restore/build/test成功、依存方向検証、仕様不明点を記録。

## Phase 1：ビューアー
- [ ] Core model、bounds validation、Formats reader、診断。
- [ ] 4描画モード、CPU参照描画、Skia表示・PNG出力。
- [ ] 再生clock、group timing、origin、ズーム・パン。
- [ ] Avalonia MVVM、ローカライズ、テーマ、ファイル選択/D&D/起動引数。
- [ ] CLI info/export、単体・結合テスト、GUI smoke test。
ゲート：F01–F07を満たし、破損入力でクラッシュしない。既存ファイルを書き換えない。

## Phase 2：エディター
- [ ] Writer、round-trip、保存の安全性、engine compatibility validation。
- [ ] 新規作成、PNG/BMP import、共有パレット、透明予約色、減色。
- [ ] フレーム・グループ編集、原点/ヘッダー変更、履歴、未保存警告。
- [ ] CLI validateとconvert（仕様確定後）。
ゲート：F08–F10、合成fixture再読込同値、実ゲームで代表的sprite確認。未確認ならリリースノートへ明記。

## Phase 3：素材管理
- [ ] サムネイルキャッシュ、仮想化リスト、検索、キャンセル。
- [ ] 一括変換、sprite sheet+JSON metadata、追加画像形式のcodec能力検証。
- [ ] Quake v1、必要に応じて複数タブ。
ゲート：大量フォルダでUIが応答し、バッチ結果と個別結果が一致。非対応機能の誤表示なし。

## Phase 4：拡張
- [ ] WAD/PAK読み取り、抽出パス検証（絶対パス、..、リンク等を拒否）。
- [ ] 拡張SPR仕様調査、3Dプレビュー、Windowsシェル統合（別プロセス/プロジェクト、登録解除）。
ゲート：OS固有依存が共通層に混入しない。シェル拡張を導入しなくてもGUI動作。

進捗管理：各タスクに実装コミット、テスト、制限を記録。未完了をチェック済みにしない。次Phaseの開始はユーザー判断。
