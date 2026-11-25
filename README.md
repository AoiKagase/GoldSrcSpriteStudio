# GoldSrc Sprite Studio — Codex実装計画

Sprite Explorerの代替となるSPRビューアー・エディターを新規開発するための資料。仮称は GoldSrc Sprite Studio。Windows 11を主対象とし、コアとGUIはLinux/macOSへの展開を妨げない設計とする。

## 開始方法
1. ZIPを展開し、新規Gitリポジトリのルートに配置する。
2. Codexでそのディレクトリを開く。
3. `CODEX_START.md` の内容を指示として渡す。
4. Phase 1の完了後、テスト結果と未解決事項を確認して次のPhaseへ進む。

| 資料 | 内容 |
|---|---|
| AGENTS.md | 継続的な開発規約 |
| CODEX_START.md | 初回指示 |
| docs/01-requirements.md | 機能・非機能要件 |
| docs/02-architecture.md | 技術・構造・依存関係 |
| docs/03-spr-format.md | SPR形式・互換性 |
| docs/04-ui.md | GUI仕様 |
| docs/05-roadmap.md | フェーズ別実装タスク |
| docs/06-testing.md | テスト・受入基準 |
| docs/07-release.md | 配布・CI・ライセンス |
| docs/08-references.md | 一次資料・調査事項 |

本資料は実装前の設計案であり、実装済みコードは含まない。依存パッケージの具体的なバージョン、GoldSrcのエンジン差異、配布対象は実装開始時に確認する。仕様の不確かな箇所は推測で確定しない。
