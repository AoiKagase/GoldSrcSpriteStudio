# テスト・受入基準

| ID | テスト | 期待結果 |
|---|---|---|
| T01 | 最小v2 single、複数フレーム | 全メタデータ・画素が期待値と一致 |
| T02 | group、複数group混在 | 子フレーム順、原点、interval保持 |
| T03 | magic/version/type不正 | 明確な診断、未対応と破損の区別 |
| T04 | 各境界で切断、巨大個数・寸法、NaN | 安全に拒否、過大確保なし |
| T05 | 不正palette数・index | 範囲外アクセスなし |
| T06 | 4モード×複数背景 | 独立した期待画素値と一致（丸め許容を定義） |
| T07 | 可変間隔、loop、pause、seek | fake clockで境界時刻と結果一致 |
| T08 | PNG出力 | 色/alpha、寸法、命名、既存ファイル保護 |
| T09 | CLI引数、JSON、終了コード | 契約通り、stdout/stderr分離 |
| T10 | GUI open、切替、再生、ズーム、テーマ | 正常操作、エラー後も操作可能 |
| T11 | Phase 1 原本ハッシュ | 開く・出力後も入力ファイル不変 |
| T12 | Phase 2 round-trip | 全メタデータ・index・palette同値。無変更保持 |
| T13 | Phase 2 保存失敗・履歴 | 原本保持、Undo/Redo同値 |
| T14 | Phase 2 減色・透明予約 | 256色以内、透明画素維持、決定的結果 |
| T15 | Phase 2 実ゲーム | Half-Lifeで代表的な4モードとgroup確認 |
| T16 | Phase 3 大量ファイル | キャンセル可能、キャッシュ上限、応答性 |

fixtureは自作・合成を基本とし、実ゲーム素材はユーザー所有のローカルデータを使用。再配布しない。golden imageはエンジン出力または独立計算から作り、実装自身の出力だけを正解にしない。fuzz/property testでランダムな入力を検証し、時間・メモリ制限を設ける。

## Phase 1完了条件
- `dotnet restore` / `dotnet build -c Release` / `dotnet test -c Release` 成功。
- T01〜T11の適用項目が成功。GUI smokeは実機またはheadlessで実施し、実機未確認を区別する。
- Windows x64向けpublishが成功し、可能ならクリーン環境起動を確認。
- 既知の制限、未検証エンジン差、測定環境を記録。テスト未実行を成功扱いしない。

## Phase 1実行結果（2026-11-25）
T01〜T11の適用範囲で61件成功。切断全位置・安全上限・不正値・独立期待RGBA・可変間隔・PNG保護・CLI契約・headless GUI・原本hashを確認。
別名junctionによる原本上書き、非同期初回画像キャンセル、遅い描画、保存ダイアログ用snapshotの回帰ケースを追加。
実機素材は223ファイル・931frameを全件解析し、4背景で描画。商用エンジンの画面比較とOS実機の手動操作は別の未検証項目。
再現手順・結果の区別は`IMPLEMENTATION_STATUS.md`を参照。

## Phase 2実行結果（2026-11-25）
T12〜T14とGUI/CLIの追加回帰を含め136件成功（113+23）、失敗/skip 0。無変更SPRは4モード・groupの合成fixtureと実素材223件でbyte一致。保存先読み取り専用・外部変更・別名ディレクトリー・キャンセル時の保全、共有パレット保持/再生成、Alpha Testの255予約、Index Alpha、BMP色キー/輝度、履歴・未保存確認・プレビュー失効を検証した。

実素材の原本は223件すべてSHA-256不変。実素材にないNormal/groupは合成検証。T15は未実施。画像取り込みの同期native decode内部は即時中断不可。最終復元/発行結果と配布物情報検査はIMPLEMENTATION_STATUS.mdへ記録する。
