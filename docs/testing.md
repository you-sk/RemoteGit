# テスト方針

利用者の本物のリポジトリを使わず、テストごとに一時ディレクトリで git init、commit、worktree add 等を実行する。Git の author identity は fixture 内だけ設定し、global config を変更しない。ネットワークなしで unit/local integration を再現できる。

## 必須ケース
- status porcelain v2 -z: clean, staged+unstaged, untracked, rename, conflict, detached HEAD, unborn branch, upstream なし、space/newline/Unicode path。
- git-common-dir によるグループ化、同一 repo 内の複数 worktree、main/linked、外部 worktree 作成/削除、別 worktree で checkout 済みブランチ、locked/prunable。
- diff: staged/unstaged の区別、削除、rename、untracked、binary、巨大出力、外部 diff/textconv を起動しない。
- LocalExecutor / SSH quoting: Unicode, spaces, quote, leading dash, shell metacharacters, literal pathspec、NUL を含む入力拒否、非ゼロ終了、タイムアウト、stdout/stderr の両方。
- 接続不能・host key エラー・取消、複数 host のエラー局所化、選択変更後に古い read response が到着する場合、同 repository の変更操作の直列化。
- write: stage/unstage、commit、同期・branch 切替拒否、安全 branch 削除、cherry-pick conflict、dirty/locked worktree 削除拒否。通信断で成否不明の場合は自動再試行しない。
- 設定: schema version、欠損/破損ファイル、登録解除で実ファイルを変更しない。
- SSH integration: CI 内の sshed fixture で少なくとも実 Git の status、diff、worktree listを実行して local parity を比較。未知ホスト鍵は拒否する。実際の開発環境から隔離する。

## 実機検証
Windows を先行。UI のマウス操作、DPI/リサイズ、長い差分のスクロール、SSH config/agent、外部 Git 変更反映、接続不能 host、アプリ再起動。macOS/Linux は正式対応開始時に同じチェックを行う。
Codex Cloud 上で headless/単体テストが成功しても GUI 実機成功とはみなさない。PR に未実施項目を明記。
