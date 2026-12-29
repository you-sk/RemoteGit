# 開発ロードマップ

各段階は小さな PR に分割し、実機検証の結果により更新する。

| 段階 | 成果 | 完了条件 |
|---|---|---|
| Bootstrap | solution/Core/Desktop/tests、SDK 固定、CI、空の独自 UI、手元ビルド手順 | Linux で build/test、Windows artifact 起動確認待ち |
| v0.1a | Local 登録・worktree・status・diff | 一時リポジトリのテスト、実機で変更表示 |
| v0.1b | 複数 SSH aliases・remote status/diff、エラー分離 | CI 専用 SSH fixture、ユーザー実機で実 SSH 確認 |
| v0.1 | 更新・キャッシュ、状態表示、設定 | Local/SSH と複数 worktree を読み取り専用で快適に確認 |
| v0.2 | stage/unstage/commit/fetch/ff-only pull/push | 失敗・認証・upstream・競合状態テスト、実機操作 |
| v0.3 | branch 作成/切替/安全削除、簡易履歴、cherry-pick | worktree 別 branch 制約、汚れた作業ツリー、競合の検証 |
| v0.4 | worktree 作成/安全削除、外部端末、UI 改善 | 外部 worktree 更新、誤削除防止、実機操作 |
| v1.0 | Windows 正式版 | 性能・安定性・配布・文書・ライセンス確認 |
| v1.x | macOS/Linux 対応 | OS ごとに実機検証。WSL/追加機能は別提案 |

GitHub 公開への変更、リリース、タグはメンテナーの判断で行い、自動公開しない。
