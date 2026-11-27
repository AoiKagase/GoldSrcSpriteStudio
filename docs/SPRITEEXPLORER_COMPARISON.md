# SpriteExplorerとの機能比較

初回調査日: 2026-11-25。当時の対象: 導入済みSpriteExplorerとSprite Studio commit `bb7d0b0`。

## Phase 3後の継承監査（2026-11-27）

現在の実装（`28e333c`）と既存のヘルプ/静的UI候補/REA補助記録を再照合した。新たなSpriteExplorer実操作やGhidra解析は実行していない。Phase 0–3完了は既存ロードマップの完了を意味し、SpriteExplorer全機能の継承完了ではない。以下の不足はPhase 4の既存項目だけでは回収されず、未割当としてロードマップへ記録する。

| 分類 | 現在のSprite Studio | SpriteExplorer側の根拠・確度 |
|---|---|---|
| QCによる作成/出力 | QC入力・QC出力とも未実装。SPR/シート保存は別形式のため代替にはならない。 | SE-H1/H3とQCのUI候補。実入出力は未検証。 |
| 作成時の入力フレームソート | 手動の順序変更は対応。入力名等による自動ソートは未実装。 | SE-H1とSortのUI候補。ソート規則は未確認。 |
| パレット生成元frame指定 | 部分対応。全体再生成と既存palette保持は可能だが、生成元frameの指定操作はない。基準画像を先に取り込み、既存palette保持で他画像を追加する迂回は可能。 | SE-H1/H2と生成元frameのUI候補。アルゴリズムや出力の一致は未検証。 |
| PAL/JASCパレット出力 | 未実装。パレット閲覧・色編集とは別機能。 | SE-B1の出力メニュー候補。書式と実出力は未検証。パレット入力の対応は今回の記録では確定しない。 |
| BMP/TGA画像出力 | PNG出力のみ。BMP/TGA出力は未実装。BMPの出力bit深度もSpriteExplorer実出力で要確認。 | SE-H3、SE-B1の単一/複数BMP・TGA出力候補。 |
| TGA画像入力 | 未実装。現在のSkiaでは非対応と確認したが、機能継承を完了したという意味ではない。 | SE-B1等の画像形式候補。SpriteExplorer実入力の条件は未検証。 |
| アニメGIF出力 | 未実装。静止GIF入力は対応済みだが別機能。 | SE-H3、SE-B1のアニメGIF出力候補。時刻・透過・量子化の実出力は未検証。 |
| クリップボード連携 | 未実装。PNGファイル経由の外部編集とは別機能。 | SE-H3の記載。コピー対象・形式・貼り付け対応範囲は未確認。 |
| フォルダー巡回・PAK | フォルダー検索/サムネイル/素材切替は対応。PAKはPhase 4予定。 | SE-H2/H3、SE-B1。 |

対応済みの基礎はSPR作成/保存、PNG/BMP等の静止画像入力、追加/削除/手動移動、形式/方向/原点/パレット/group時刻の編集、Undo/Redo、素材一覧、一括PNG/シートである。SpriteExplorer側で既存SPRの直接編集、Undo、group時刻編集が可能かは引き続き未確認であり、本製品の対応から逆算しない。

ディザは本製品で未実装だが、今回再確認した記録からSpriteExplorerの対応を確定できないため「確認済みの継承漏れ」には数えない。JPEG等も同様に要追加調査とする。複数項目の同時追加/移動、ソート規則、出力bit深度、GIFの時刻・透過、QC/PAL/JASC書式は実操作の受入確認が必要である。UI配置の再現は要件にしない。

過去の比較表は以下に調査当時の記録として保持する。現在の対応状況はこの監査とIMPLEMENTATION_STATUS.mdを参照する。

## 結論（初回調査時点）

**Phase 2実装後の追記:** SPR writer・新規作成・PNG/BMP入力・共有パレット・フレーム/group/原点/ヘッダー/パレット編集・履歴・保存を実装した。以下のPhase 1比較は調査当時の証拠として保持する。作成機能の基礎は実現したが、QC入出力・palette生成元フレームの選択・dither・BMP出力等は未実装であり、SpriteExplorerの全機能互換とは扱わない。機能の現在値はIMPLEMENTATION_STATUS.mdを参照。

機能の継承とUIの動線は別扱いとする。以下の調査は実現する処理・入出力・互換性を判断する根拠であり、SpriteExplorerの配置やウィザードを再現する指示ではない。必要な機能を実現し、本製品の現在のUIを起点に最適な操作位置を検討する。ADR0006参照。

Sprite StudioはPhase 0・1の閲覧・PNG抽出までを実装している。SPR writer、新規作成、画像取り込み、フレーム編集は未実装であり、SpriteExplorerの作成ワークフローを現時点では置き換えられない。
背景・補間・原点ガイド・再生倍率・single FPSの変更は閲覧設定。SPRヘッダー、保存済み原点、パレット、画素、group間隔は変更しない。

SpriteExplorerは既存SPRを直接編集する機能と、新規SPRを組み立てる機能を区別して評価する必要がある。同梱ヘルプで確認できたのは、BMP列またはQCからの作成wizardと、既存SPRの画像/QC出力による再構築である。既存SPRへの直接上書き編集、Undo、画素ペイントの対応は確認していない。

## 対象と証拠

対象EXEは実行時の`SPRITE_EXPLORER_EXE`で指定する。1,225,216 bytes、PE x86、SHA-256 `5b4303965938ae6fbc0f43fd31c7bfe84b3135b1849c628eeeb24d582b605ac9`。実環境の導入先は記録しない。
EXE内のAbout captionはVersion 2.12 (build 04/07/2003)。これはバイナリ内の宣言であり、実行時About画面による確認ではない。

| ID | 出典・確認範囲 |
|---|---|
| SE-H1 | `help/pg_new.htm`: BMP/QCからの作成、追加/削除/移動/ソート、透過方式、sprite type、パレット生成元frame、コンパイル。 |
| SE-H2 | `help/pg_features.htm`: 2.12履歴、24bit BMP入力、PAK閲覧、出力形式。履歴中の列挙と実際のメニューには差異がある。 |
| SE-H3 | `help/pg_overview.htm`、`pg_qa.htm`: 単一/複数画像、アニメGIF、QC出力、clipboard、フォルダー移動、PAK。 |
| SE-B1 | 通常のPythonによるEXE Caption property token走査。作成wizard、Add/Remove/Up/Down/Sort、palette生成元frame、BMP/TGA/GIF/QC、PAL/JASCのUI候補を確認。実装の成功や全機能を証明するものではない。 |
| SE-R1 | REA `inspect_pe_resources`成功。Evidence `ev_0b755890ced49804c7bacb41f8fde982f396e2abcff5bdbfef2fdec0280894d6`。174 directory entriesを検査し82 resources、coverage complete。TCOMPILEFORM/TPALETTEFORM/TSPRITEEXPLORERのRT_RCDATA名・範囲・hashを取得。payloadの内容解釈や実行成功は証明しない。 |
| SS-S1 | `src/SpriteStudio.Formats/SprDecoder.cs`: readerのみ。writerは存在しない。 |
| SS-S2 | `src/SpriteStudio.Desktop/DesktopViewModel.cs`、`MainWindow.axaml`、`src/SpriteStudio.Application`: open、frame選択、再生、描画、PNG export。編集文書・履歴・SPR保存のUI/処理はない。 |
| SS-P1 | 調査時の対象はPhase 0・1。`docs/05-roadmap.md`のPhase 2にwriter/import/編集/履歴を記載し未着手。 |

同梱HTMLとEXEは読み取りのみ。外部実装のコード、EXE、ゲーム素材はリポジトリへ収録しない。抽出観測はGit除外の`artifacts/spriteexplorer-comparison/`に保存する。

## Phase 1時点の比較（履歴）

SpriteExplorer列の「記載」は同梱ヘルプおよび静的UI候補による。入出力の実操作成功とは区別する。

| 機能 | Sprite Studio当時 | SpriteExplorer 2.12 | 根拠 |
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
初回のREA/Ghidra解析はsandbox既定TEMPの`#!`を含むpathをWindows batch引数検証が拒否。実行単位のTEMP/TMPを解析用の一時領域へ変更して再試行した。
再試行ではGhidra logに111秒、`Analysis succeeded`とREA bridge実行を確認した。ただしbridge以降CLIの結果返却が完了せず、当該調査プロセスを中断した。結果返却停止の原因は未確定。警告には一部アドレスでのdecompile失敗もあり、全面的な復元成功ではない。
したがってREAによる関数/呼出し経路の確定や機能実装の証明は得られていない。機能の比較はSE-H1〜H3と通常の静的UI候補SE-B1を根拠とし、このGhidra試行で関数解析のREA Evidenceを取得できたとは記載しない。ログは`artifacts/spriteexplorer-comparison/ghidra-analysis.log`に保存した。
今回は製品コードを変更せず、比較資料と実装状況の説明だけを更新したため、ビルド/テストの再実行は行っていない。

## REAの追加確認

同日、Ghidraを必要としないCLI `inspect-pe-resources`で対象EXEを解析しexit 0、上記SE-R1 Evidenceを取得した。環境情報を伏字化した派生記録は`artifacts/spriteexplorer-comparison/rea-pe-resources.json`。伏字化前のcanonical JSONとして検証できるファイルとは区別する。
TCOMPILEFORMはfile offset 828380、174148 bytes、SHA-256 `b61c32bfbefa99d5521fa46cf9b6363ec03e173c61f39e3801a4833dfd013e4e`。
TPALETTEFORMはoffset 1013600、1192 bytes、TSPRITEEXPLORERはoffset 1199300、24130 bytes。いずれもresource type 10、language 0。
これはスキルとREA CLIのPEリソース解析が利用できることを確認した結果であり、先のGhidra関数解析の未完了を解消するものではない。resource coverage completeはリソース表の範囲に限り、機能網羅・handler到達・SPR出力の実行検証を意味しない。既存の機能比較の根拠は同梱ヘルプとUI候補のままで、SE-R1はその格納先の識別を補強する。

## Ghidra結果取得の復旧

上記の停止後、REAのローカル通信への接続を確認するとsandbox内で`WinError 10013`となった。通信可能な実行環境へ切り替えてREA `inspect`を再実行し、exit 0で`binary_overview`を取得した。
Evidence参照IDは`ev_55f1c11bdd2d093fb3e168ff980f97b45ec61ecb4a82a0418da900c44bccff77`。同一EXEのx86、image base `0x400000`、9 segments、Ghidraが定義した4,043 procedures・2,128 stringsを報告。全関数の意味や全文字列の存在を網羅する証拠ではない。
環境情報を伏字化した派生記録は`artifacts/spriteexplorer-comparison/rea-native-inspect.json`。Evidence IDは元の実行を参照するために保持し、伏字化で変更したJSON自身を元のcanonical Evidenceと称さない。

Delphi published method entryの候補とPE section mappingから、`btn_nextClick`候補`0x49b6a0`はfile offset `0x9aaa0`へ対応する。REAのdecompileは既定解析で当該関数を認識せず、未解決アドレスをfile offsetへfallbackしてエラーになった。誤って表示されたoffset診断を、元の候補が無効だという証拠には使わない。
LLVMの通常の逆アセンブルで当該位置のx86命令と状態分岐、`0x49a7cc`・`0x49c110`等へのdirect callを確認。これはREA Evidenceとは別の補助観測であり、そのcallだけでSPR生成の意味まで確定しない。

以後の解析は実行時に`SPRITE_EXPLORER_EXE`、`GHIDRA_INSTALL_DIR`、`JAVA_HOME`を参照する。実環境パス・アカウント等を資料に保存せず、生成物は伏字化した派生記録のみとする。対象の一時コピーはSHA-256一致を検査し、関数定義の変更は解析用DB内だけで行う。

## ウィザード内部の追加確認

Ghidraの一時DBに対象の関数を明示し、7か所の逆コンパイル本文を取得した。これはREAの既定解析を補う独立したGhidra観測（SE-G1）であり、REA Evidenceと混同しない。再構成した型・仮想呼び出し・関数境界には推定が含まれる。復元コードを製品へ流用しない。

| 対象 | 確認できた処理 | 残る制限 |
|---|---|---|
| `0x49b6a0` / Next候補 | 状態0〜5の分岐。状態1で入力リストと保存先を検査。状態2で作成設定を準備し、状態3で出力先文字列を取得して`0x498b58`を呼ぶ。 | UI型の一部と間接呼び出しの意味はヘルプ/フォーム情報との照合による推定。 |
| `0x49bbc0` / Add候補 | ダイアログの結果を確認し、選択されたファイル群をリストの操作へ渡す。 | 実際の画像codec受入範囲は未実行。 |
| `0x49bbf0` / Remove候補 | フレームリストの仮想操作を呼ぶ。 | 呼び出し先の実体は未追跡。削除の対応判断は同梱ヘルプを併用。 |
| `0x49c340` / Up、`0x49c3a8` / Down候補 | 選択された項目について隣接indexの操作を行う。上移動は先頭から、下移動は末尾から走査し、移動先を選択する。 | リスト操作の型名は復元結果だけでは確定しない。 |
| `0x49a7cc`、`0x49c110` | 前者はコントロールから文字列を取り変換する補助処理。後者はDestination file / Sprite type / Texture format / Frames count / Possible warningsの確認表示を組み立てる。 | この2関数をSPR writerとは扱わない。 |

`0x498b58`は次の追跡対象として特定したコンパイル呼び出し先候補。LLVMで内部のdirect/virtual callと反復処理は確認したが、ヘッダー全フィールドの書き込み、量子化、保存失敗時の原本保護、実ゲーム互換性までは未検証。今回の調査だけでSpriteExplorerの保存が安全、または任意SPRの無損失round-tripに対応するとは判断しない。

出力は`artifacts/spriteexplorer-comparison/ghidra-explicit-functions-redacted.txt`とsummary JSON。7 begin/7 end、本文7件、未解決表示0件を確認。原本EXEの前後SHA-256は一致した。共有用資料は根拠と結論だけとし、逆コンパイル本文はGitへ収録しない。

この結果は、SpriteExplorerが入力画像リストを組み立てて新しいSPRへコンパイルするという同梱ヘルプの説明を補強する。既存SPRの直接編集・Undo・group時刻編集の対応有無を新たに確定するものではない。
Sprite Studio側の次の実装単位は既存ロードマップのPhase 2にあるSPR writerとround-trip。画素index・palette・group構造・保存値を維持するテストと保存失敗時の原本保持を先に成立させる。今回、Phase 2の製品実装は開始していない。

## 記録の取り扱い

今回の比較資料と調査生成物から実環境パス・アカウント・ホスト等を伏字化した。既に作られたREA記録も派生記録と明記しており、元のcanonical Evidenceをそのまま保持したものではない。
既存のGit履歴に含まれる過去版の環境依存パスは未改変。履歴の削除・書き換えは行わず、別途確認を必要とする。今回の資料整理は製品コードを変更せず、ビルド/製品テストは再実行していない。伏字化処理の3項目のsmoke検査と差分検査を実施した。
