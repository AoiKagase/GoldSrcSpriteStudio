# 参照先・調査チェックリスト

以下は実装開始時の参照候補。リンク先の現行版・内容はこの資料作成時には再検証していない。採用した根拠はファイル名、コミット、該当箇所、確認日をADRへ残す。

- Valve Half-Life SDK: https://github.com/ValveSoftware/halflife
- Xash3D FWGS（派生エンジン、互換性比較用）: https://github.com/FWGS/xash3d-fwgs
- SPRView.Net（既存ビューアーの比較）: https://github.com/DrAbcOfficial/SPRView.Net
- HL Texture Tools（機能比較）: https://github.com/yuraj11/HL-Texture-Tools
- Avalonia docs: https://docs.avaloniaui.net/
- .NET support: https://dotnet.microsoft.com/platform/support/policy/dotnet-core
- SkiaSharp: https://github.com/mono/SkiaSharp
- MVVM Toolkit: https://learn.microsoft.com/dotnet/communitytoolkit/mvvm/

確認対象：v2ヘッダー、palette数、frame type、intervalの意味、sync type、origin座標、最大寸法・frame数のエンジン制限、4モードの式、PNGのalpha表現、派生形式、NuGetの対応版・ライセンス。仕様が一致しない場合はGoldSrcを優先し、派生エンジンの挙動を同一仕様とみなさない。
