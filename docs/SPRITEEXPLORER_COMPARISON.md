# SpriteExplorerとの機能比較

調査日: 2026-11-25。対象: 導入済みSpriteExplorerとSprite Studio commit `bb7d0b0`。

## 結論

Sprite StudioはPhase 0・1の閲覧・PNG抽出までを実装している。SPR writer、新規作成、画像取り込み、フレーム編集は未実装であり、SpriteExplorerの作成ワークフローを現時点では置き換えられない。
背景・補間・原点ガイド・再生倍率・single FPSの変更は閲覧設定。SPRヘッダー、保存済み原点、パレット、画素、group間隔は変更しない。

SpriteExplorerは既存SPRを直接編集する機能と、新規SPRを組み立てる機能を区別して評価する必要がある。同梱ヘルプで確認できたのは、BMP列またはQCからの作成wizardと、既存SPRの画像/QC出力による再構築である。既存SPRへの直接上書き編集、Undo、画素ペイントの対応は確認していない。

## 対象と証拠

導入先: `C:\Program Files (x86)\Sprite Explorer`。`SprExplorer.exe`は1,225,216 bytes、PE x86、SHA-256 `5b4303965938ae6fbc0f43fd31c7bfe84b3135b1849c628eeeb24d582b605ac9`。
EXE内のAbout captionはVersion 2.12 (build 04/07/2003)。これはバイナリ内の宣言であり、実行時About画面による確認ではない。

| ID | 出典・確認範囲 |
|---|---|
| SE-H1 | `help/pg_new.htm`: BMP/QCからの作成、追加/削除/移動/ソート、透過方式、sprite type、パレット生成元frame、コンパイル。 |
| SE-H2 | `help/pg_features.htm`: 2.12履歴、24bit BMP入力、PAK閲覧、出力形式。履歴中の列挙と実際のメニューには差異がある。 |
| SE-H3 | `help/pg_overview.htm`、`pg_qa.htm`: 単一/複数画像、アニメGIF、QC出力、clipboard、フォルダー移動、PAK。 |
| SE-B1 | 通常のPythonによるEXE Caption property token走査。作成wizard、Add/Remove/Up/Down/Sort、palette生成元frame、BMP/TGA/GIF/QC、PAL/JASCのUI候補を確認。実装の成功や全機能を証明するものではない。 |
| SS-S1 | `src/SpriteStudio.Formats/SprDecoder.cs`: readerのみ。writerは存在しない。 |
| SS-S2 | `src/SpriteStudio.Desktop/DesktopViewModel.cs`、`MainWindow.axaml`、`src/SpriteStudio.Application`: open、frame選択、再生、描画、PNG export。編集文書・履歴・SPR保存のUI/処理はない。 |
| SS-P1 | `CODEX_START.md`はPhase 0・1のみを指定。`docs/05-roadmap.md`のPhase 2にwriter/import/編集/履歴を記載し未着手。 |

同梱HTMLとEXEは読み取りのみ。外部実装のコード、EXE、ゲーム素材はリポジトリへ収録しない。抽出観測はGit除外の`artifacts/spriteexplorer-comparison/`に保存する。

## 比較

SpriteExplorer列の「記載」は同梱ヘルプおよび静的UI候補による。入出力の実操作成功とは区別する。

| 機能 | Sprite Studio現在 | SpriteExplorer 2.12 | 根拠 |
|---|---|---|---|
| SPR閲覧・再生 | 対応 | 対応の記載 | SS-S2 / SE-H3 |
| 新規SPR作成・出力 | 未実装 | BMP/QC wizardの記載 | SS-S1 / SE-H1 |
| BMP取り込み | 未実装 | 24bitを含むBMP入力の記載 | SE-H1、H2 |
| PNG取り込み | 未実装 | 今回の範囲では確認できず | SE-H1、H2 / SE-B1 |
| frame追加・削除・順序変更 | 未実装 | 作成wizardで対応の記載 | SE-H1 / SE-B1 |
| 保存する描画方式・sprite type変更 | 未実装 | 作成wizardで選択の記載 | SE-H1 / SE-B1 |
| 共有パレット生成元の指定 | 未実装、原palette閲覧のみ | 基準frame指定の記載 | SE-H1、H2 / SE-B1 |
| 既存SPRの直接編集・上書き | 未実装 | 確認できず。画像/QC抽出→再作成経路は記載 | SE-H1、H3 |
| 原点・group間隔の編集 | 閲覧のみ | 今回の範囲では確認できず | SS-S2 / SE-H1、H3 |
| Undo/Redo・画素ペイント | 未実装 | 今回の範囲では確認できず | SS-S2 / SE-H1、H3 |
| 静止画像出力 | 単一/全PNG、RGBA原色または背景合成 | BMP/TGAメニュー候補、単一/複数出力の記載 | SS-S2 / SE-H3、SE-B1 |
| アニメGIF・QC出力 | 未実装 | 記載とメニュー候補あり | SE-H3 / SE-B1 |
| パレットファイル出力 | 未実装 | PAL/JASCメニュー候補あり | SE-B1 |
| フォルダー巡回・PAK | 未実装 | 記載とメニュー候補あり | SE-H2、H3 / SE-B1 |

JPEG等は履歴に記載があっても今回のメニュー候補には見えず、実操作も未確認なので確定対応一覧に含めない。
SpriteExplorerの256px/8の倍数の警告は当該ヘルプの記述であり、現行GoldSrcの絶対制限としてそのまま採用しない。

## 次の実装範囲の判断材料

Phase 2を開始する場合は、安全なSPR writerとround-tripを先に用意し、既存SPRの画素index・palette・group構造・時刻を再減色せず保持する。
続いてPNG/BMP取り込み、新規作成、frame追加/削除/並べ替え、原点/描画方式/時刻の明示的変更、Undo/Redoと未保存警告を実装する。
現在のPNG抽出だけではゲーム用SPRへ戻せないため、画像の取り込みとSPR出力が揃って初めて作成ワークフローが成立する。8bit BMP入出力は既存ツールとの交換に有用だが、現在は未実装。
この比較依頼によってPhase 2へ着手したものとはしない。

## 調査上の制限

CUAで導入済みアプリの起動を試みたが、対象ウィンドウが取得できなかった。作成・保存・ゲーム内表示の実操作比較は未実施。
REAのMCP toolは当該セッションにないため既存6.5.0 CLIを使用。doctorはCodex登録なし、Node 25.8.2が対応範囲外、Ghidra 12.1.4利用可能と報告した。設定変更や関連ソフトのインストールは行っていない。
初回のREA/Ghidra解析はsandbox既定TEMPの`#!`を含むpathをWindows batch引数検証が拒否。実行単位のTEMP/TMPを`C:\Temp\spritestudio-rea`へ変更して再試行した。
再試行ではGhidra logに111秒、`Analysis succeeded`とREA bridge実行を確認した。ただしbridge以降CLIの結果返却が完了せず、当該調査プロセスを中断した。結果返却停止の原因は未確定。警告には一部アドレスでのdecompile失敗もあり、全面的な復元成功ではない。
したがってREAによる関数/呼出し経路の確定や機能実装の証明は得られていない。本比較はSE-H1〜H3と通常の静的UI候補SE-B1を根拠とし、REA Evidence取得済みとは記載しない。ログは`artifacts/spriteexplorer-comparison/ghidra-analysis.log`に保存した。
今回は製品コードを変更せず、比較資料と実装状況の説明だけを更新したため、ビルド/テストの再実行は行っていない。
