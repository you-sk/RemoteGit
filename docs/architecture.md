# アーキテクチャ

## 構成
最初は三つのプロジェクトに限定する。
- src/RemoteGit.Core : モデル、GitService、CLI パーサ、設定、実行抽象化。Avalonia 非依存。
- src/RemoteGit.Desktop : Avalonia/MVVM、ビュー、UI 状態、OS 固有の端末起動。必要になるまで別プロジェクトに分離しない。
- tests/RemoteGit.Core.Tests : unit / local integration tests。
ルートに solution、global.json、必要な共通設定。UI テストプロジェクトは必要になった段階で追加。

## モデル
Host (stable ID, Local or SSH alias) → Repository (Host ID + canonical absolute git-common-dir) → Worktree (absolute path, HEAD, branch, flags)
登録は検証済み anchor path から行い、worktree 一覧は Git で検出する。同一 host を複数 alias で登録した場合の完全な同一性統合は初期版では行わない。main が移動・削除されても暗黙に別 repository を採用しない。
Worktree ごとに index, HEAD, working files が異なり、refs / object store は共有。同一 repo 内の branch 状態は更新時に反映。パスの比較規則は実行先 OS に合わせ、リモート POSIX パスを Windows の Path API で正規化しない。

## 実行
GitService は ICommandExecutor.ExecuteAsync(executable, args, cwd, cancellationToken) 相当の型付き契約に依存。結果は exit code / stdout bytes / stderr / duration / cancellation or transport error。LocalExecutor は ProcessStartInfo.ArgumentList、SSH Executor は OS の ssh executable を呼ぶ。
Local / SSH とも git -C <path> を使う。SSH 初期対応は POSIX shell を持つ Linux/macOS ホスト、対話不要な鍵認証、既知の host key。Windows SSH ホスト、password/passphrase 対話 UI は対象外。初回 known_hosts 登録や鍵解除は外部 terminal で実行する。OS 別 SSH agent 連携の差は実機検証する。
~/.ssh/config aliases を入力可能（Include 等を独自解析しない）。ssh は -T, BatchMode=yes, StrictHostKeyChecking=yes, 接続 timeout を使用。ProxyJump 等は既存設定尊重。alias はオプションとして解釈されない形式に制限する。任意文字列の shell 実行は提供しない。remote command は POSIX single-quote による引数ごとの quoting を一か所に集約し、quote/space/newline/non-ASCII/leading dash を試験する。Git の pathspec は literal として扱い、必要な -- 区切りを使用。ref や SHA は検証済みの値のみ。
SSH ごとのコマンド実行を初期実装とし、永続接続は計測で必要になれば導入 (Windows OpenSSH での multiplexing を仮定しない)。タイムアウトや取消時はネットワーク上の処理終了を断定しない。

## Git データ取得
- git rev-parse --show-toplevel / --path-format=absolute --git-common-dir
- git worktree list --porcelain -z
- git status --porcelain=v2 -z --branch (renames, unmerged, unborn, detached, whitespace)
- git diff / git diff --cached --no-ext-diff --no-textconv を対象 path に限定（untracked は別処理）
- git for-each-ref --format=...、git log の機械可読フォーマット、git show
- git rev-parse --git-path を使い進行中状態を検出、.git をディレクトリと仮定しない。
最初の PR で必要 Git バージョンを動作検証し明記。NUL 区切りはバイト単位に解析。ロケール依存の人間向け出力を主要解析に使わない。非対応文字エンコーディング/バイナリは安全に拒否または明示。
書込みは Git の通常の制約に委譲し、成功/失敗とも再取得。リポジトリ単位で write を直列化し、UI の選択世代番号で古い read を破棄。外部プロセスとの完全な排他は保証しない。read-only status は可能なら GIT_OPTIONAL_LOCKS=0 を使用。Git フックや認証の結果は隠さない。対話が必要なら明示的な外部 terminal を案内。pull は --ff-only、push に force 禁止。

## 設定とログ
OS のユーザー別 application data に schema version 付き JSON を保存、atomic replace。初期版は DB なし。SSH 秘密鍵/パスワード/トークンは保存しない。ログはローカル、長さ制限、コマンド引数・git 出力・パス・remote URL の漏えいに配慮。自動テレメトリなし。接続設定を git へ送信しない。

## 拡張
OS 固有処理は端末起動・実行ファイル探索など小さな境界に留める。Windows で検証してから macOS/Linux を実機検証。WSL executor は将来の選択肢であり初期実装は行わない。
