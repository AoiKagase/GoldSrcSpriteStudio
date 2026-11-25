# GoldSrc Sprite Studio

GoldSrc SPR v2の閲覧・再生・編集・保存ツール。Phase 2まで実装したWindows 11向け検証版です。原本のパレット・インデックス・グループ時刻を保持し、既存ファイルを暗黙に変更しません。

## 起動

この作業環境の発行済みGUI:

```powershell
.\artifacts\publish\phase02\desktop\SpriteStudio.Desktop.exe $env:SPRITE_TEST_FILE
```

GUIではCtrl+O、ドラッグ＆ドロップ、起動引数から1ファイルを開けます。左の一覧または下部のシークバーでフレーム選択、中央でホイール拡縮・中ドラッグ移動・Fで全体表示、Spaceで再生／停止。全フレーム出力とPNG出力方式は「ファイル」、背景・補間・原点と保存値/パレットの詳細は「表示」、ループ・倍率・single用FPSは「再生」、言語/テーマは「設定」へまとめています。groupはファイルの累積時刻の差分を使います。

## 編集・保存（Phase 2）

1. 「ファイル→新規作成」またはSPRを開き、「画像を取り込む」（Ctrl+I）で静的PNG/BMPを選びます。
2. 既存文書ではパレット保持が既定です。初回と設定変更後はプレビューが自動更新されます。再生成する場合は明示的に選択し、更新後のプレビューを確認して適用します。BMPの透明色は「BMP・透明度の設定」でRGBを指定します。Index Alphaでは輝度を透明度へ変換できます。いずれも既定は無効です。
3. フレーム追加・置換・削除・移動、原点・groupの継続時間、group化/解除、ヘッダー・パレットを編集できます。低頻度操作は「編集」へまとめています。直接ピクセルを描く機能はありません。
4. Ctrl+Z/Yで履歴を移動し、Ctrl+S/Shift+SでSPRを保存します。既存ファイルの置換確認・外部変更検出・一時保存後の再読み込み検証を行います。開く・新規作成・終了時は未保存変更を確認します。

PNG/BMPは素材の入力形式です。ゲーム用SPRは共有256色以内のパレットと8bitインデックスで保存します。Alpha Test/Index Alphaは256エントリーを要求します。仕様と制限は[ADR0007](docs/decisions/0007-phase02-editor.md)を参照してください。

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
.\artifacts\publish\phase02\cli\SpriteStudio.Cli.exe validate input.spr --json
.\artifacts\publish\phase02\cli\SpriteStudio.Cli.exe info input.spr --json
.\artifacts\publish\phase02\cli\SpriteStudio.Cli.exe export input.spr --frame 0 --output frame.png
.\artifacts\publish\phase02\cli\SpriteStudio.Cli.exe export input.spr --all --output-dir out
.\artifacts\publish\phase02\cli\SpriteStudio.Cli.exe export input.spr --frame 0 --output composite.png --mode composite --background "#202020"
```

validateは構造・インデックス・時刻の検証であり、商用エンジンとの互換性認証ではありません。CLI convertは未実装です。

フレームは0始まりで、entry順・group子順に並びます。終了コードは0=成功、1=I/O・形式エラー・キャンセル、2=引数不正。JSONはstdout、診断はstderrです。

PNGは既定で原色RGBA。Additiveの原色PNGは加算ブレンドを保持できません。`--mode composite`で背景（black/white/checker/#RRGGBB）を焼き込みます。GUIは「ファイル」のPNG出力方式で選択します。既存PNGの置換はCLIの`--overwrite`またはGUIの専用チェックが必要です。SPR原本・リンク経由の同一ファイル・PNG以外の既存データは、置換許可があっても拒否します。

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
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-dependencies.ps1
```

実機素材は収録しません。ユーザー所有フォルダーの検証は次のハーネスで再現できます。入力は読み取り専用、匿名連番のレポートと代表PNGはGit除外の`artifacts`へ出力します。実パス・素材名はレポートに保存しません。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/dotnet.ps1 build scripts/RealSprites -c Release
.\.tools\dotnet\dotnet.exe scripts/RealSprites/bin/Release/net10.0/RealSprites.dll $env:SPRITE_TEST_DIRECTORY artifacts/real-sprite-smoke
```

## 状況と制限

[実装・検証結果](docs/IMPLEMENTATION_STATUS.md)、[ロードマップ](docs/05-roadmap.md)、[SPRの採用仕様](docs/decisions/0001-spr-v2.md)を参照してください。商用GoldSrcの実描画との比較、実機の100–200% DPI、クリーン環境、Linux/macOSの手動操作は別途必要です。実ファイルを解析できたことを、エンジン画面との完全一致とは扱いません。

Phase 3以降は未着手です。アプリ自体のライセンスは未決定で、正式リリースは行っていません。[第三者依存一覧](docs/THIRD_PARTY_NOTICES.md)とパッケージ由来のnoticeを検証用配布フォルダーに保持します。
