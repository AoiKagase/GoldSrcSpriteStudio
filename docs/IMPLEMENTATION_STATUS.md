# 実装状況（2026-11-25）

## 取り込みプレビューの自動更新（2026-11-25）

ダイアログを開いた時と設定変更後に自動でプレビューする。250msの待機で連続入力を集約し、最新結果の成功後にだけ「適用」を有効にする。更新中は前の画像を薄く残す。不正設定・閉じる操作で待機をキャンセルし、古い生成結果は拒否する。失敗時だけ「プレビューを再試行」を表示する。文書の変更・再減色の確定は引き続き明示的な「適用」で行う。

追加テストは自動初回表示・連続変更の集約と最新画像の表示、入力不正/閉じる時の待機キャンセル。既存の古い結果拒否・失敗時再試行・BMP設定テストも自動更新に合わせた。locked restore、警告0のRelease build、全138件のテスト（113+25）が成功した。発行GUIも更新し、合成SPRで起動・応答・原本不変を確認した。

## 現在の到達点: Phase 2

F08–F10を実装。SPR writerと保存、PNG/BMPからの新規作成・追加・置換、共有パレット生成、フレーム/group/原点/ヘッダー/パレット編集、Undo/Redo、未保存確認、CLI validateに対応する。機能と画面配置は独立に評価し、現在のダークUIとメニューを拡張した。Phase 3には着手していない。

| 検証 | Phase 2の結果 |
|---|---|
| 自動テスト | 138成功（データ処理・CLI113、Avalonia headless25）、失敗0・skip0。4モード/groupのwriter、透明予約、BMP色キー/輝度alpha、保存失敗・外部変更・履歴・未保存確認・古いプレビューの拒否を含む。 |
| 実素材の保存 | 223ファイル・931フレーム。外部一時保存先への保存後、223件すべてbyte一致・223原本のSHA-256不変、失敗0。素材は収録していない。集計: `artifacts/phase02-validation/real-roundtrip.json`。 |
| GUI | 通常1240×820・最小960×640をheadlessで操作/撮影。新規/取り込み/編集/履歴/保存失敗/未保存確認と日本語・英語を確認。`artifacts/phase02-ui/`。ネイティブの手動操作とは区別する。 |
| ビルド・配布 | 監査有効のlocked restore、Release build（警告0・エラー0）、GUI/CLI win-x64自己完結publish、発行後locked restore、最終138testが成功。依存方向検査成功、8projectで既知の脆弱パッケージ該当なし。 |

設計判断はADR0007。保存は無変更インデックスとfloatビットを保持し、再減色は明示した取り込み/再生成だけで行う。安全上限・キャンセル・同一文書への確定を検証する。ピクセル直接描画、dither、BMP出力、CLI convert、一括素材管理は未実装。

**未解決:** T15（商用GoldSrcで代表4モードとgroupを表示）は未実施。実素材にはNormal/groupがなく合成fixtureで検証した。実機ファイル選択・DPI100–200%・クリーンOS・他OS手動操作も未確認。読み書きの一致をエンジン描画の認証とは扱わない。ハッシュ検査と置換の間は敵対的競合への完全な原子的比較ではない。


## Phase 2最終確認・発行物

- 起動: `artifacts/publish/phase02/desktop/SpriteStudio.Desktop.exe`。CLI: `artifacts/publish/phase02/cli/SpriteStudio.Cli.exe`。旧発行物を置換せず別フォルダーへ発行した。README・設計資料・第三者通知と相対ファイル名のSHA256SUMSを添付する。正式リリース・署名・installerは行っていない。
- CLI実プロセス19回、20フレームPNG出力、入力hash不変。発行CLIでもvalidate/info/export成功。発行GUIは合成SPRでinput idle・Responding・原本不変を確認した。非表示起動のため通常終了の確認とは区別し、ハーネス自身が生成したプロセスだけを停止した。
- 発行GUI/CLIの自作DLL各5件、PDB/CodeView等計70パスを検査し、作業環境のパス混入0件。変更ソース・資料も実環境情報を検査した。将来の検証レポートは実パス・素材名・source hashを出さず匿名連番と集計を使う。検証ハーネスの変更は警告0のbuildと4モード合成データで動作確認した。以前に生成済みのローカル資料・Git履歴は削除/書き換えしていない。
- 独立レビューでgroup最小個数、日本語/英語切替時の文書名、選択移動、float継続時間の無変更保持、再生成ダイアログを確認し、必要な修正を回帰テストで検証した。BMPの色キー/輝度alphaもデータ処理・ダイアログの追加テストで確認した。

実行コマンドは`dotnet restore --locked-mode`、`dotnet build -c Release --no-restore`、`dotnet test -c Release --no-build --no-restore`、各projectの`dotnet publish -c Release -r win-x64 --self-contained true`、発行後のlocked restore、依存方向/CLI/GUIハーネス、脆弱性検査。SDKは固定wrapperで呼び出した。T15と実機DPI等の未検証項目は上記のとおり残る。

## Phase 1の記録（以下は過去の結果）
Phase 0・1の実装とローカル受入検証を完了。Phase 2以降は未着手。
編集機能と導入済みSpriteExplorer 2.12の比較は`SPRITEEXPLORER_COMPARISON.md`を参照。現状は閲覧設定とPNG抽出までであり、SPR作成・変更・保存はできない。
REA/Ghidraの結果取得を復旧し、ウィザード関連7関数の補助解析を実施。比較資料には観測・推定・未検証を区別し、実環境情報は環境変数/伏字で記録した。製品コードとPhase 2の実装状況は変更していない。
開始時は設計資料のみでGitなし。元資料を初期commit `fb8ce84`に保存し、`implementation/phase01`で実装した。
対象はCODEX_START.mdとdocs/01〜08。六つの製品project、二つのtest project、実ファイル用の非配布検証ハーネスを用意した。構成・起動方法はREADME。

| 機能 | 実装・確認 |
|---|---|
| F01–F02 | SPR v2のopen/dialog/D&D/起動引数、entry/group一覧、ヘッダー・原点・寸法・時刻・パレット表示。実ファイル解析とheadless操作成功。ネイティブdialogの手動操作は未確認。 |
| F03–F04 | 単調時計、可変間隔、前後・loop・倍率・single FPS、cursor zoom・pan・fit・原点・最近傍/滑らか。ja/enと3テーマ。 |
| F05 | Normal/Additive/Index Alpha/Alpha TestのCPU参照描画。合成データの独立期待値で検証。 |
| F06 | 単一/全フレームPNG、原色/背景合成、既存PNGの明示的置換、link/junctionを含む原本保護、失敗時一時ファイルcleanup。 |
| F07 | info/export、JSON stdout・診断stderr、終了コード0/1/2、引数・既存出力・source hash検証。 |

## 実行コマンドと最終結果

次の手順を**修正後のソースで通して実行**した（exit 0）。途中でNU1004を再現し、共通RuntimeIdentifiersを修正した後の結果。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-release.ps1 -RealSpriteDirectory $env:SPRITE_TEST_DIRECTORY
```

| ゲート | 結果 |
|---|---|
| restore --locked-mode / Release build | 成功。全8project、警告0・エラー0。 |
| Release test | **61成功 / 0失敗 / 0skip**。Core/Formats/Imaging/Application/CLI=55、Avalonia headless GUI=6。 |
| win-x64 self-contained publish | GUI/CLIとも成功。さらにpublish後の通常locked restoreも成功。 |
| 依存方向・脆弱性 | 六層の方向とCore/FormatsのBCL限定を確認。`dotnet list package --vulnerable --include-transitive`で全8project該当なし。 |
| CLI・実ファイル・GUI起動 | CLI実プロセス13回、20PNG出力。実SPR223/223。発行CLIのinfo/export成功。GUI非表示起動・応答・原本hash不変を確認。 |

複数group混在とPNG中間alphaの追加検証後、scripts/dotnet.ps1 test --no-restore -c Releaseも全61件成功。製品コードは発行後に変更していない。

発行物: `artifacts/publish/desktop/SpriteStudio.Desktop.exe`、`artifacts/publish/cli/SpriteStudio.Cli.exe`。
発行CLIはDOTNET_ROOTを存在しない場所へ向けた状態でも起動・PNG出力できた。ただしクリーンOSの検証ではない。
GUIの実機起動は`smoke-desktop.ps1`で非表示プロセスとして実施。input idle/Responding=true。非表示windowはProcess.MainWindowHandleに出ないため、確認用の自プロセスのみ停止した。**ネイティブwindowの通常終了確認とは区別**する。開く・frame選択・再生・zoom・言語/テーマ・エラー復帰・終了/キャンセルの操作確認はheadlessで実施。

## 実機素材の検証

入力: 実行時の`SPRITE_TEST_DIRECTORY`で指定する検証用フォルダー。再帰走査し、reparse directoryを追跡しない。素材のリポジトリ収録なし。実環境のパスは記録しない。

| 対象 | 結果 |
|---|---|
| SPR / flat frame | **223ファイル / 931フレーム**。全件デコード成功、失敗0。 |
| 描画モード | Additive 115、Alpha Test 100、Index Alpha 8。Normalはこのフォルダーにない。 |
| group | 0件。group構造・累積時刻・複数entryは合成fixtureで検証。 |
| 描画・PNG・原本 | 全931frameをraw/黒/白/checkerでCPU描画。各モードの代表PNG出力。全223原本のSHA-256が前後一致。 |
| 性能 | 合成256×256×32のCLI infoはprocess startup込み**480.94 ms**。Windows 11 build26300 x64、SDK10.0.404/runtime10.0.15。単発ローカル測定であり全環境保証ではない。 |

再現用: `scripts/RealSprites`。レポートは`artifacts/real-sprite-smoke/report.json`、`artifacts/cli-smoke-results.json`、`artifacts/published-cli-smoke-results.json`、`artifacts/desktop-smoke-results.json`。
合成GUIの確認画像は`artifacts/gui-smoke-ja-dark.png`。これらと検証PNGはGit除外。

## 設計判断・レビュー対応

根拠と判断はADR0001（形式・描画・安全上限）、0002（SDK・依存・MTP・RID）、0003（原本保護・非同期確定）に記録。
新規実装はinlineで行い、最後に独立reviewerが全差分を確認。修正を必要とする指摘は再現テストのRED→GREENで処理した。

| 指摘・原因 | 修正と証拠 |
|---|---|
| 別名pathから同一SPRへの置換 | 親junction/leaf linkを解決し、既存出力のPNG signatureも検査。DirectoryAliasCannotBypassSourceOverwriteProtection等が成功。 |
| 初回描画キャンセルの部分公開 | 文書+画像を一括確定。CancelDuringInitialRenderKeepsDocumentUnpublished成功。 |
| 遅い描画のキャンセル飢餓・原点混在 | 実行中1件+最新1件に集約し、画像/Frame/背景を同時公開。SlowRenderFinishesAndPublishesMatchingFrameBeforeLatestRequest成功。 |
| ダイアログ中の再生フレーム変化 | pauseと対象snapshot。ExportSelectionPausesAndKeepsFrameChosenBeforeDialog成功。 |
| 巨大group後のsingle選択消失、描画中のAvalonia状態変更 | frame内時刻の時計へ変更、RenderOptions変更をRender外へ移動。巨大時刻テストとGUI compositor cleanupが成功。 |

## 未検証・既知の制限と次Phase

1. 商用GoldSrc画面とのpixel比較、gamma/entity renderamt/rendercolor、ソフトウェア/OpenGL差、ST_RAND位相、3D方向の再現は未検証。実素材の読み取り成功を描画完全一致とは主張しない。
2. Windows実機のdialog/D&D/中ドラッグ等の手動操作、100–200% DPI、クリーンOS、Linux/macOSの手動起動は未検証。3 OSのCI定義は追加したがリモート実行は未実施。
3. 低優先度の保留: 非seekable入力の上限超過診断位置は読み取りchunkの開始を示す。入力の過大確保・処理継続は防止しているが、最初の超過1byteの位置とは限らない。
4. 全PNG出力は衝突を事前検査するが、途中のストレージ障害やキャンセル時に既に成功したPNGは残る。未完のPNGは残さず、原本を変更しない。Additiveのraw PNGは加算そのものを表現できない。
5. 正式release・署名・installer・アプリのlicenseは未決定。Phase 2開始はユーザー判断。次PhaseではSPR writer/round-trip/保存失敗/Undoと、実ゲームでのモード・group互換性検証が必要。

## UI改善（2026-11-25）
ダーク系の制作ツールとして配色・余白・操作の優先度を再整理。2列のプロパティ、折りたたみ設定、表示/言語/テーマのメニュー、フレームシークを追加した。
通常1240×820、最小960×640、英語ライトを実UIで撮影。画像にsprite本体が描かれたことも画素で確認し、設定メニューの操作も検証した。
restore/Release build成功（警告0）、全62test成功（Core/CLI55、GUI7）、更新GUIのWindows self-contained publish成功。設計判断はADR0004、画像は`artifacts/ui-refinement/`。
SPRの読み取り・パレット・描画変換・PNGの原本保護は変更していない。出力は原色RGBAまたは背景合成PNGで、ゲーム用SPR保存や8bit BMP出力は未実装。

## メニュー整理（2026-11-25）
低頻度の機能をファイル/表示/再生/設定へ集約し、常設の右情報パネルをなくした。詳細と原paletteは表示メニューから確認できる。
出力方式は保存ダイアログのタイトルにも明示。通常/最小幅の画像は同じ`artifacts/ui-refinement/`へ出力し、原本保護と描画変換は変更していない。
locked restore、Release build（警告0・エラー0）、全63test（Core/CLI55、GUI8）、更新GUIのWindows self-contained publishを確認した。メニュー設定変更、詳細window、原palette、radio解除時の選択保持を含む。設計判断はADR0005。
