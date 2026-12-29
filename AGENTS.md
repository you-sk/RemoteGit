# RemoteGit — Codex / contributor instructions

## Purpose and scope
RemoteGit は現在の開発状態をマウスで確認・整理する軽量 Git GUI。Local / SSH / Worktree を統一的に扱う。過去の履歴分析や AI 機能を追加しない。
最初に README.md と docs/requirements.md, architecture.md, ui-design.md, non-goals.md, roadmap.md, testing.md, ci-cd.md を読む。タスクのマイルストーンに限定し、仕様が不足する場合は推測で機能を増やさず PR に判断事項を記載する。

## Implementation
- C#、Avalonia の OSS 標準コントロール、MVVM。UI は英語、設計文書は日本語を基本とする。UI と Core を分離し、必要になるまで新規レイヤーや依存を増やさない。
- .NET のサポート中 LTS と互換性がある安定版 Avalonia を選び、SDK と NuGet バージョンを固定する。初回 PR で選定理由を書く。商用 UI 依存、WebView、Electron、DB、独自 Git/SSH 実装は禁止。
- Git は実際の worktree のある環境で CLI 実行。OS 標準 OpenSSH と既存 ssh config / known_hosts を尊重する。リモートエージェント不要。シェル連結や入力値によるコマンド注入を防ぐ。
- パスや ref、終了コード、NUL 区切り、UTF-8、SHA を正しく扱う。文字列連結で local shell を使わない。SSH 側の引数は検証・引用処理し、テストする。
- Git の安全なデフォルト操作を優先。強制操作、暗黙の stash、勝手な設定変更は禁止。データ損失につながる操作の対象を明示し確認する。
- UI スレッド外で I/O。キャンセル・タイムアウト・古い応答の破棄、リポジトリ単位の変更操作直列化、接続先障害の局所化。書込み結果が不明な場合は自動再試行せず最新状態を再取得。
- 既存コードとテストを尊重。広範なリファクタやフォーマット変更を目的外で行わない。個人の接続設定・鍵・実リポジトリのデータをコミットしない。

## Workflow
- Issue / タスクごとに小さな PR。main へ直接実装・マージしない。実装と関連テスト・文書を同一 PR に含める。
- 読み取り、解析、例外系、特に worktree と SSH をテスト。初期実装後は dotnet restore / build / test を実行し、結果と未検証項目を PR に明記する。GUI の実機確認済みと偽らない。
- 人間が Windows / Mac で成果物を実機検証する。Codex Cloud や CI がユーザーの自宅・社内 SSH に接続する必要はない。
- 新規機能・OS 正式対応・公開範囲変更・リリースはメンテナー判断。高度な Git 操作は外部 CLI に任せる。
