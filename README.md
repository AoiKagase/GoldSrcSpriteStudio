# GoldSrc Sprite Studio

GoldSrc SPR v2の閲覧・再生・編集・保存・素材管理ツール。Phase 3まで実装したWindows 11向け検証版です。原本のパレット・インデックス・グループ時刻を保持し、既存ファイルを暗黙に変更しません。

## 起動

この作業環境の発行済みGUI:

```powershell
.\artifacts\publish\phase03-details\desktop\SpriteStudio.Desktop.exe $env:SPRITE_TEST_FILE
```

GUIではCtrl+O、ドラッグ＆ドロップ、起動引数から1ファイルを開けます。左の一覧または下部のシークバーでフレーム選択、中央でホイール拡縮・中ドラッグ移動・Fで全体表示、Spaceで再生／停止。全フレーム出力とPNG出力方式は「ファイル」、保存値/パレットの詳細は右側に常設し、「表示」で開閉できます。背景・補間・原点は「表示」、ループ・倍率・single用FPSは「再生」、言語/テーマは「設定」へまとめています。groupはファイルの累積時刻の差分を使います。

## 編集・保存（Phase 2）

1. 「ファイル→新規作成」またはSPRを開き、「画像を取り込む」（Ctrl+I）で静的PNG/BMPを選びます。
2. 既存文書ではパレット保持が既定です。初回と設定変更後はプレビューが自動更新されます。再生成する場合は明示的に選択し、更新後のプレビューを確認して適用します。透過色は「画像から選ぶ」→元画像をクリックして指定できます。同じRGBを全入力画像で透明にし、既に透明な画素は採色しません。複数画像は選択欄で切り替えます。狭い幅では元画像/変換後を切り替えます。Escは採色を解除します。「変換の詳細」ではしきい値やIndex Alphaの輝度変換を指定できます。
3. フレーム追加・置換・削除・移動、原点・groupの継続時間、group化/解除、ヘッダー・パレットを編集できます。低頻度操作は「編集」へまとめています。直接ピクセルを描く機能はありません。
4. Ctrl+Z/Yで履歴を移動し、Ctrl+S/Shift+SでSPRを保存します。既存ファイルの置換確認・外部変更検出・一時保存後の再読み込み検証を行います。開く・新規作成・終了時は未保存変更を確認します。

PNG/BMPは素材の入力形式です。ゲーム用SPRは共有256色以内のパレットと8bitインデックスで保存します。Alpha Test/Index Alphaは256エントリーを要求します。仕様と制限は[ADR0007](docs/decisions/0007-phase02-editor.md)を参照してください。

## 素材管理・変換（Phase 3）

1. 「ファイル→フォルダーを開く」またはフォルダーのドロップで、左の「素材」に一覧を表示します。名前検索、サブフォルダー選択、キャンセルに対応。ダブルクリック/Enterで開き、文書の未保存確認を行います。「素材フォルダーを再スキャン」で更新できます。
2. 「ファイル→検索結果の一括出力」で、表示中の検索結果を原色RGBAのPNGフレーム、またはシートとして新しいフォルダーへ出力します。一度に4,096件まで。結果で項目番号・相対素材名・失敗理由を確認できます。成功済み項目はキャンセル後も残ります。
3. シートは`sheet.png`と`sheet.json`の組です。「スプライトシートを取り込む」で新規文書として読み込めます。パレット、形式、原点、group時刻を保持しますが、同色paletteのindex番号は変わり得ます。canvasは4096px/辺、manifestは1MiBまでです。
4. Quake SPR v1は利用者指定の768byte RGBパレットが必要です。開く時の確認、または「Quake v1をGoldSrc v2へ変換」で未保存の新規v2へ変換します。元ファイルを変更せず、paletteを収録/推測しません。v1のサムネイルは外部paletteを自動適用しません。

静止GIF/WebPの入力に対応。アニメーションGIF/APNG/WebP・TGAは非対応、画像出力はPNGです。「対応形式と制限」と[codec検証結果](docs/decisions/0008-phase03-codecs.md)で可否を確認できます。追加codecや複数文書タブは導入していません。[素材管理の判断](docs/decisions/0009-phase03-asset-workflow.md)を参照してください。

## ビルドとテスト

.NET SDK **10.0.404**が必要です。`global.json`で固定します。今回の環境では`.tools/dotnet`へSDKを限定導入済みです。以下のwrapperはローカルSDKを優先し、CLI設定も作業ディレクトリへ隔離します。通常のSDK導入環境では同じ引数を`dotnet`へ渡せます。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/dotnet.ps1 restore --locked-mode
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/dotnet.ps1 build -c Release --no-restore
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/dotnet.ps1 test -c Release --no-build --no-restore
```

NuGet直接依存は`Directory.Packages.props`、推移依存は各`packages.lock.json`で固定。Avalonia 12.2.0、CommunityToolkit.Mvvm 8.4.2、SkiaSharp 3.119.4を使用します。CLIは厳密な小規模parser、テストはxUnit v3とMicrosoft Testing Platformです。選定根拠は[ADR 0002](docs/decisions/0002-toolchain.md)。

## CLI

```powershell
.\artifacts\publish\phase03\cli\SpriteStudio.Cli.exe validate input.spr --json
.\artifacts\publish\phase03\cli\SpriteStudio.Cli.exe info input.spr --json
.\artifacts\publish\phase03\cli\SpriteStudio.Cli.exe export input.spr --frame 0 --output frame.png
.\artifacts\publish\phase03\cli\SpriteStudio.Cli.exe export input.spr --all --output-dir out
.\artifacts\publish\phase03\cli\SpriteStudio.Cli.exe export input.spr --frame 0 --output composite.png --mode composite --background "#202020"
```

validateは構造・インデックス・時刻の検証であり、商用エンジンとの互換性認証ではありません。Quake変換は`convert-quake`、シート変換は`sheet-export` / `sheet-import`で行います。

フレームは0始まりで、entry順・group子順に並びます。終了コードは0=成功、1=I/O・形式エラー・キャンセル、2=引数不正。JSONはstdout、診断はstderrです。

PNGは既定で原色RGBA。Additiveの原色PNGは加算ブレンドを保持できません。`--mode composite`で背景（black/white/checker/#RRGGBB）を焼き込みます。GUIは「ファイル」のPNG出力方式で選択します。既存PNGの置換はCLIの`--overwrite`またはGUIの専用チェックが必要です。SPR原本・リンク経由の同一ファイル・PNG以外の既存データは、置換許可があっても拒否します。

追加CLI:

```powershell
.\artifacts\publish\phase03\cli\SpriteStudio.Cli.exe sheet-export input.spr --output-dir new-sheet
.\artifacts\publish\phase03\cli\SpriteStudio.Cli.exe sheet-import new-sheet --output new-output.spr
.\artifacts\publish\phase03\cli\SpriteStudio.Cli.exe batch-export input-folder --recursive --output-dir new-batch --json
.\artifacts\publish\phase03\cli\SpriteStudio.Cli.exe batch-export input-folder --sheets --output-dir new-sheets
.\artifacts\publish\phase03\cli\SpriteStudio.Cli.exe convert-quake quake.spr --palette palette.lmp --output goldsrc.spr
.\artifacts\publish\phase03\cli\SpriteStudio.Cli.exe formats
```

追加コマンドは既存出力の上書きを認めません。一括結果のJSONは成功/失敗/キャンセルと項目順を示し、部分失敗は終了コード1。Quakeは個別に変換してから一括出力できます。画像からSPRを作る操作はGUIで行います。

## 構成

| 場所 | 責務 |
|---|---|
| `src/SpriteStudio.Core`, `src/SpriteStudio.Formats` | BCLのみの不変モデル、再生時計、厳密なlittle-endian読み書き |
| `src/SpriteStudio.Imaging` | UI非依存CPU描画、PNG/BMP入力、決定的減色、PNG出力 |
| `src/SpriteStudio.Application` | 非同期入出力、原本保護、編集履歴、一時ファイル経由のSPR/PNG保存 |
| `src/SpriteStudio.Desktop`, `src/SpriteStudio.Cli` | Avalonia MVVM GUI、独立CLI |
| `tests`, `scripts`, `docs` | 合成fixture・headless・統合検証、設計・実装状況 |

## 再検証

Windowsでbuild・test・両publish・発行後locked restore・CLI・実素材検証を通して行う場合:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-release.ps1 -RealSpriteDirectory $env:SPRITE_TEST_DIRECTORY
```

```powershell
python scripts/make-fixtures.py
python scripts/smoke-cli.py
python scripts/smoke-library.py --published
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-dependencies.ps1
```

実機素材は収録しません。ユーザー所有フォルダーの検証は次のハーネスで再現できます。入力は読み取り専用、匿名連番のレポートと代表PNGはGit除外の`artifacts`へ出力します。実パス・素材名はレポートに保存しません。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/dotnet.ps1 build scripts/RealSprites -c Release
.\.tools\dotnet\dotnet.exe scripts/RealSprites/bin/Release/net10.0/RealSprites.dll $env:SPRITE_TEST_DIRECTORY artifacts/real-sprite-smoke
```

## 状況と制限

[実装・検証結果](docs/IMPLEMENTATION_STATUS.md)、[ロードマップ](docs/05-roadmap.md)、[SPRの採用仕様](docs/decisions/0001-spr-v2.md)を参照してください。商用GoldSrcの実描画との比較、実機の100–200% DPI、クリーン環境、Linux/macOSの手動操作は別途必要です。実ファイルを解析できたことを、エンジン画面との完全一致とは扱いません。

Phase 4以降は未着手です。アプリ自体のライセンスは未決定で、正式リリースは行っていません。[第三者依存一覧](docs/THIRD_PARTY_NOTICES.md)とパッケージ由来のnoticeを検証用配布フォルダーに保持します。
