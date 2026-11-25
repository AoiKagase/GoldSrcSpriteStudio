# SPR仕様・検証指針

Phase 1の採用仕様は[ADR 0001](decisions/0001-spr-v2.md)に記録した。ヘッダー・group構造はValve SDKの生成処理で確認済み。商用エンジンの画面との描画比較は未実施であり、派生エンジンの処理と同一視しない。実装・検証結果は[IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md)。

## バイナリ構造（little-endian）
| offset | 型 | フィールド |
|---:|---|---|
| 0 | 4 bytes | IDSP |
| 4 | int32 | version=2 |
| 8 | int32 | orientation/type |
| 12 | int32 | texture format |
| 16 | float32 | bounding radius |
| 20 | int32 | max width |
| 24 | int32 | max height |
| 28 | int32 | top-level frame count |
| 32 | float32 | beam length |
| 36 | int32 | sync type |
| 40 | uint16 | palette color count |
| 42 | RGB triplets | palette (count×3 bytes) |
| variable | frame entries | count件 |

各entryはint32のtype（single=0/group=1）。singleはint32×4（origin X, origin Y, width, height）とwidth×heightバイトのインデックス。groupはint32の子フレーム数、float32×子フレーム数のinterval、各子のsingle payload（typeタグなし）を持つ。intervalは**累積終了時刻**であり、隣接差が各子の表示秒数。有限・正・厳密単調増加を検証する。未知typeは明示的に未対応とする。

orientation候補：0 VP_PARALLEL_UPRIGHT、1 FACING_UPRIGHT、2 VP_PARALLEL、3 ORIENTED、4 VP_PARALLEL_ORIENTED。sync type 0/1の意味と適用範囲も検証。

## 描画
- Normal (0)：RGBを不透明表示。
- Additive (1)：RGBの加算合成。黒は背景を変えない。クランプやブレンド係数はエンジンに照らして検証。PNG出力で単一RGBAが任意背景への加算を完全に表せるとは限らないため、原色出力と背景合成出力を区別する。
- Index Alpha (2)：インデックスをalphaとして扱い、色はパレット末尾（通常255番）を用いる想定。厳密な値は検証。減色では通常のRGB量子化と分離する。
- Alpha Test (3)：通常255番を透明として扱う想定。透明予約色と不透明色を混同しない。
- エンジン差（ソフトウェア/OpenGL、派生エンジン）を記録する。2Dプレビューで3D方向を完全再現したと主張しない。

## 編集・検証
共有パレットを全フレームで利用。通常色と透明予約インデックスを分離し、減色は決定的アルゴリズム（median cut等）から開始。ディザはオプション。元のindexed pixelsを再減色しない。フレームの原点・グループ境界・タイミングを保持。単一フレームに格納されないFPSはビューアー設定として扱う。

負数、非有限float、不正palette数・index、切断、未知type、乗算overflow、上限超過をチェックする。余剰バイトは診断し、編集保存での扱いを明文化。読み取り専用の寛容モードは後日必要性を検討。Quake v1はヘッダー差、外部パレットを独立codecで処理し、v2として誤読しない。
