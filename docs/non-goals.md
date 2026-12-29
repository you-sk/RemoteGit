# 対象外

本プロジェクトは Git の全機能を GUI 化しない。操作頻度と自然言語指示コストを基準に機能を取捨選択する。

- AI チャット、LLM API キー、Codex/Claude 固有統合、AI 生成コミットメッセージ。外部ターミナルを開くだけでよい。
- 高度なコミットグラフ、全履歴の分析、blame、reflog、過去のファイルツリー閲覧、bisect GUI。
- インタラクティブ rebase、履歴書換え、force push、強制 branch/worktree 削除、複雑な conflict editor。高度な操作は外部 CLI/AI で。
- GitHub/GitLab API、Issue/PR 管理、Web サービス、IDE、内蔵ターミナル。
- SSHFS、遠隔 agent、独自 SSH/Git 実装、資格情報管理や独自鍵管理、任意シェルコマンド実行。
- 自動全ホスト巡回、テレメトリ、クラウド同期、DB。
- v0.1 では clone/init、submodule 管理、stash、行単位ステージング、WSL、macOS/Linux の正式保証も実装しない。必要性が確認されてから個別判断。
- 任意パッケージ・プラグイン拡張機構を初期導入しない。

非対象機能への要望は自動的に backlog に追加せず、目的に合致するかメンテナーが判断する。
