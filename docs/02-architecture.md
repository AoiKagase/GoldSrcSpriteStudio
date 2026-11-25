# アーキテクチャ

## 技術
.NET 10 LTS / C# 14、Avalonia 12系 Fluent Theme、CommunityToolkit.Mvvm、SkiaSharp、System.Text.Json、System.CommandLine、xUnit。ログは当初Microsoft.Extensions.Logging等の軽量構成を優先し、必要ならSerilog。NuGet安定版の互換性とライセンスを確認してから採用する。画像入出力はSkiaSharpで実現できる範囲を先に検証し、不足形式だけ別codecを採用する。

## 構成
```
src/SpriteStudio.Core/          # モデル、検証、抽象化
src/SpriteStudio.Formats/       # SPR codec（後にWAD/PAK）
src/SpriteStudio.Imaging/       # 描画、画像codec、減色
src/SpriteStudio.Application/   # ユースケース、編集履歴
src/SpriteStudio.Desktop/       # Avalonia GUI
src/SpriteStudio.Cli/           # CLI
src/SpriteStudio.Shell.Windows/ # Phase 4のみ
 tests/                        # 各層のテスト
 docs/decisions/                # ADRと検証記録
```
依存方向：Formats→Core、Imaging→Core、Application→Core/Formats/Imaging、Desktop/CLI→Application。CoreはBCLのみ。循環参照禁止。

## モデル・API案
- SpriteDocument：Version、Orientation、TextureFormat、BoundingRadius、MaxWidth/Height、BeamLength、SyncType、Palette、FrameEntries。
- FrameEntryはSingleFrameまたはFrameGroup。Groupは生のinterval配列と子フレームを保持。SpriteFrameはOriginX/Y、Width/Height、indexed pixels。
- 元のインデックス・パレット・ヘッダーを保持し、表示用RGBAは派生データとする。
- `ISpriteCodec.Read(Stream, DecodeOptions)` / `Write(Stream, SpriteDocument, EncodeOptions)`（WriteはPhase 2）。stream所有権を明記する。
- `SpriteFormatException` は位置、エラーコード、説明を持つ。未対応版と破損を区別。
- `ISpriteRenderer` は背景、描画モード、フレームに基づくRGBA生成。UI非依存の参照CPU実装を持ち、Skia側の結果を検証する。
- `AnimationClock` は単調時計、可変間隔、再生倍率、ループを扱う。タイマー回数を時間として扱わない。
- 保存は同一ディレクトリ一時ファイル→検証→置換。失敗時は原本を維持。無変更時は元バイトの保持または無変更扱い。編集後も変更対象外のメタデータを保持。
- 履歴はコマンドまたは差分方式。メモリ上限を設ける。サムネイルは遅延生成、キャンセル、LRU、ファイル更新検知。

## CLI契約案
```
spritestudio info input.spr --json
spritestudio export input.spr --frame 0 --output frame.png
spritestudio export input.spr --all --output-dir out
spritestudio validate input.spr
```
validateはPhase 2までに実装。終了コード0=成功、1=処理失敗、2=引数不正。JSONはstdout、診断はstderr。既存出力は既定で上書きせず、明示オプションで許可。フレーム番号は0始まり、グループは平坦化順を文書化。
