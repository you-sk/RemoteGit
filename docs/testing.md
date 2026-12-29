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

## v0.1b の SSH 統合テスト

Linux で Release ビルド後、ルートで `bash tests/ssh-fixture.sh` を実行する。通常テストは `dotnet test -c Release --no-build --filter 'Category!=SshIntegration'`。単に dotnet test を実行した場合、専用環境のない SSH 統合テストはスキップされる。

- Python 3、標準の OpenSSH client/server と /run/sshd を用意する。ホーム配下の一時ディレクトリに使い捨てのホスト鍵・クライアント鍵・known_hosts・専用 config を作成する。sshd は実行ユーザー権限で 127.0.0.1 の空きポートに限定し、テスト終了時に停止して鍵を破棄する。
- 同じ一時リポジトリを Local と SSH から読み、worktree 一覧、変更、ステージ済み・未ステージ・未追跡の差分を比較する。空白・引用符・改行・非 ASCII を含むパス、サイズ上限、リンク、未知のホスト鍵、認証失敗、通信失敗、タイムアウトも確認する。
- 実機では検証済みの SSH alias を複数設定し、アプリ再起動時に自動接続しないこと、障害のある接続先から Local や別の接続先に切り替えられることを確認する。実機の config・鍵をテストに流用しない。
- SSH の読み込み中に **+ SSH host** から重複する alias を登録し、保存に失敗しても読み込み中の表示が残らないことを確認する。続けて Local を選択し、古い応答で表示が上書きされないことを確認する。
- 非対話シェルの起動メッセージが標準出力に混ざる場合、登録時にエラーを表示し、誤ったパスを保存しないことを確認する。

## v0.1 の更新と設定

- 通常テストの `RefreshTests` で一時リポジトリを使い、外部変更、選択中の差分の再取得、linked worktree の追加・削除、更新失敗・取消、手動再試行、設定互換性と復元を検証する。ViewModel のソースだけをテストに含め、Avalonia の起動は不要。
- 実機では Local と SSH の両方でファイルを選び、外部で編集してアプリに戻る。変更一覧と差分を確認する。ステージ状態が変わった場合は古い差分が消えることを確認する。
- **Auto-refresh (30s)** の初期値がオフであることを確認する。オンにして外部から変更し、ウィンドウがアクティブな間だけ選択先が更新されること、オフにすると周期更新が止まることを確認する。再起動後も設定が残り、選択前は SSH 接続しないことを確認する。
- 更新中に取消または接続エラーが発生したとき、前回の状態に **Stale** と取得時刻が付き、古い一覧から差分を開けないことを確認する。**Refresh** で復旧できること、別ホストに古い結果が混ざらないことも確認する。
- 外部で同じコミットの別ブランチに切り替え、一覧更新後の状態取得を取り消す。旧ブランチ名や変更一覧を表示しないことを確認する。linked worktree を外部で移動して Prunable になった場合も、移動前の一覧や差分を表示しない。
- 選択中の差分を再取得する段階で更新を取り消すか、読み込みエラーを発生させる。古い差分が消え、周期更新やアプリ復帰で勝手に再試行せず、手動更新で復旧することを確認する。
