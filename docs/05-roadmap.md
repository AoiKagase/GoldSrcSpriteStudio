# 実装ロードマップ

各Phaseは独立したコミット群と受入ゲートを持つ。作業順は推奨であり期間見積もりではない。

## Phase 0：基盤
- [x] SDK・NuGet・対応OS確認、依存バージョン固定（Directory.Packages.props、global.json、lock file方針）。
- [x] 一次資料調査、仕様とライセンスのADR。
- [x] solution、層別project、xUnit、CI、.editorconfig、.gitignore。
- [x] 合成fixture generator。最小のv2 single/groupデータ。
ゲート：restore/build/test成功、依存方向検証、仕様不明点を記録。

## Phase 1：ビューアー
- [x] Core model、bounds validation、Formats reader、診断。
- [x] 4描画モード、CPU参照描画、Skia表示・PNG出力。
- [x] 再生clock、group timing、origin、ズーム・パン。
- [x] Avalonia MVVM、ローカライズ、テーマ、ファイル選択/D&D/起動引数。
- [x] CLI info/export、単体・結合テスト、GUI smoke test。
ゲート：F01–F07を満たし、破損入力でクラッシュしない。既存ファイルを書き換えない。

## Phase 2：エディター
- [x] Writer、round-trip、保存の安全性、構造検証。商用エンジン実表示（T15）は未確認として記録。
- [x] 新規作成、PNG/BMP import、共有パレット、透明予約色、減色。
- [x] フレーム・グループ編集、原点/ヘッダー変更、履歴、未保存警告。
- [x] CLI validate。convertは仕様未確定のためPhase 2対象外（設計spec参照）。
ゲート：F08–F10、合成fixture再読込同値、実ゲームで代表的sprite確認。未確認ならリリースノートへ明記。

## Phase 3：素材管理
- [x] サムネイルキャッシュ、仮想化リスト、検索、キャンセル。
- [x] 一括PNG/シート出力、sprite sheet+JSON metadataの入出力、追加画像codecの能力検証。静止GIF/WebP入力を有効化し、アニメーション/TGA/追加形式出力は非対応と明記。
- [x] Quake v1の外部paletteによる読込・明示的v2変換。複数文書タブは今回不要と判断（ADR0009）。
ゲート：大量フォルダでUIが応答し、バッチ結果と個別結果が一致。非対応機能の誤表示なし。

## Phase 4：拡張
- [ ] WAD/PAK読み取り、抽出パス検証（絶対パス、..、リンク等を拒否）。
- [ ] 拡張SPR仕様調査、3Dプレビュー、Windowsシェル統合（別プロセス/プロジェクト、登録解除）。
ゲート：OS固有依存が共通層に混入しない。シェル拡張を導入しなくてもGUI動作。

## SpriteExplorer互換補完：Phase未割当（2026-11-27）

Phase 0–3完了を、SpriteExplorer全機能の継承完了とは扱わない。比較表の現状更新と継承項目ごとの割当が不足しており、残りをPhase 4だけとした説明には以下の不足があった。実装順とPhaseへの割当はまだ決定していない。根拠と確度はSPRITEEXPLORER_COMPARISON.mdのPhase 3後監査を参照。

- [ ] QC入力による作成・QC出力。既存SPR/PNG/シート保存はQC互換の代替ではない。
- [ ] 作成時の入力フレーム自動ソート、クリップボード連携。規則・対象形式を実操作で確認する。
- [ ] パレット生成元frameの明示指定、PAL/JASC出力。既存palette保持による迂回は可能。出力メニュー候補は実書式を要確認。
- [ ] BMP/TGA出力とTGA入力。SpriteExplorerの実codec条件・BMP bit深度を確認する。
- [ ] アニメGIF出力。静止GIF入力とは区別し、時刻・透過・減色を検証する。

PAKは既存Phase 4に含む。ディザ/JPEG等はSpriteExplorerの対応自体が未確定なので追加調査対象とし、確認済み機能とは数えない。UI動線は機能継承と独立に検討する。

進捗管理：各タスクに実装コミット、テスト、制限を記録。未完了をチェック済みにしない。次Phaseの開始はユーザー判断。

## 2026-11-25 検証記録
Phase 0・1はローカル受入を完了。Release build警告0、61test成功、GUI/CLIのwin-x64 self-contained publishと発行後locked restore成功。
ユーザー所有SPRは223/223、931frameを読み取り・描画し、全入力SHA-256不変。Normalとgroupは合成fixtureによる検証。
実装・検証内容、実機GUI手動操作や商用エンジン描画の未確認事項は`IMPLEMENTATION_STATUS.md`とADR0001〜0003へ記録。この記録はPhase 1時点。Phase 2の最新結果はIMPLEMENTATION_STATUS.mdの冒頭を参照。

## Phase 2の検証（2026-11-25）
F08–F10の自動検証138件、実素材223件の保存byte一致と原本不変を確認。T15は未実施で、エンジン認証済みリリースとは扱わない。Phase 3の開始はユーザー判断。

## Phase 3の検証（2026-11-26）
F11–F13を実装。50,001件の走査上限、5,000件のGUI仮想化、LRU/更新/キャンセル、シート往復、一括/個別PNG一致、v1と外部paletteを検証。最終ゲートはIMPLEMENTATION_STATUS.mdに記録する。
