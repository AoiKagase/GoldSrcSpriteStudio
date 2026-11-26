# ADR 0008: Phase 3 の Quake SPR と画像コーデック

日付: 2026-11-26。状態: 採用。対象: F12・F13。

## Quake SPR v1

v1 を専用のデコーダーで読む。ヘッダーは little-endian の36バイトで、マジック、バージョン、方向、半径、最大寸法、entry 数、beam 長、同期タイプの順。単体 frame と group の構造は、Quake の形式定義で照合した。group interval は正・有限・狭義単調増加の累積秒として扱う。[Quake SPR 形式定義](https://github.com/id-Software/Quake/blob/master/WinQuake/spritegn.h)

RGB パレットは利用者が指定した768バイトから256色を取得する。SPR のインデックスはそのまま保持し、255番は Alpha Test の透明として扱う。v1 を開いた文書は Version=1。GoldSrc v2 への明示変換では Version=2 にして保存形式の検証を行い、パレット・インデックス・原点・group・ヘッダー値を保持する。Quake の fullbright と照明は変換対象外。エンジン内での表示一致は未検証。

透明インデックス255を描画しないことは、公式のソフトウェアsprite描画側でも照合した。[Quake sprite描画](https://github.com/id-Software/Quake/blob/master/WinQuake/d_sprite.c)

## 画像入出力

SkiaSharp 3.119.4 の実行時能力を2×1の合成画像で確認した。GIF の透過と WebP の半透明は直線 RGBA で取り込む。PNG のチャンク検証を維持し、GIF の複数画像と WebP のアニメーションフラグ・チャンクはデコード前に拒否する。静止画像と判定した後も Skia の複数フレーム結果や不完全な画素デコードは拒否する。

| 形式 | SkiaSharp で確認した結果 | アプリでの取扱い |
| --- | --- | --- |
| GIF | 静止画読み込み可。2フレーム素材を検出。単一画像の Encode は結果なし。 | 静止画入力。アニメーションは拒否。 |
| APNG | PNG として認識。2フレーム素材の FrameCount は 0。静止 PNG の Encode は成功。 | 静止 PNG の入力・出力。APNG の入力はチャンクで拒否。 |
| WebP | 静止画読み込み・出力可。2フレーム素材を検出。 | 静止画入力。アニメーションは拒否。 |
| TGA | 合成32bit TGA のデコーダーなし。Encode の形式列挙に TGA なし。 | 入出力とも対象外。 |

アプリの画像書き出しは PNG。今回の検証には合成素材を使用し、外部ゲーム素材や追加のコーデック依存は導入しない。
