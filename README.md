# RemoteGit

[日本語の説明](#日本語の説明)

A lightweight, mouse-first desktop Git client for local repositories, multiple SSH hosts, and Git worktrees.

**Status: v0.1 / pre-alpha. Read-only inspection of local and SSH worktrees.**

RemoteGit focuses on the present state of development: what changed, where it changed, and what to do next. It is not an IDE, history explorer, or AI agent. Git operations use Git CLI in the environment containing the working tree. SSH hosts are peers of the local machine, not a separate mode.

## Planned capabilities

- Organize registered repositories by host, then repository and worktree.
- Inspect current branch, working changes, staging, diffs and concise commit lists.
- Switch/create/delete local branches, cherry-pick, commit, fetch, pull and push.
- Discover and manage linked worktrees.
- Open an external terminal in the selected working directory.
- Stay responsive when hosts are unreachable or external Git tools change state.

## Platform and prerequisites

C# / Avalonia, Windows first. macOS and Linux are future supported platforms. Install Git on PATH (tested with Git 2.56.1). Git must support worktree list --porcelain -z and rev-parse --path-format=absolute. SSH hosts require the OpenSSH client on PATH locally and Git on the remote non-interactive POSIX shell PATH. No remote agent, filesystem mount, GitHub API dependency, or embedded AI.

## Inspect a local repository

1. Select **Local** and use **+ Local repository** to choose a trusted existing working directory. A linked worktree and its main worktree share one registration. Bare repositories are unsupported.
2. Choose a worktree under **Workspaces → Local**. Ahead/behind counts use local refs. RemoteGit never fetches to update them.
3. Select a file under **Staged**, **Unstaged**, **Conflicted** or **Untracked**. A file can appear in two groups and counts once in the footer. Ordinary unified diffs show old and new line numbers. Combined conflict diffs retain Git's raw format.
4. Use **Refresh** after external changes. If Git reports a warning, the status is marked incomplete even when the list is empty. Check the details and refresh after resolving the warning. **Remove registration** forgets the entire repository and keeps its files. If the registered worktree moves, remove its registration and add a valid worktree again.

Registrations live in `RemoteGit/repositories.json` under the user's application data directory. The versioned JSON stores host IDs, aliases and paths. Existing v1 local registrations are read and upgraded on the next settings change. Startup reads this file without scanning repositories. Git commands time out after 20 seconds each. Output is limited to 2 MiB per command and untracked previews to 1 MiB. Previews require UTF-8, at most 20,000 lines and 16,384 characters per line. External diff and textconv are disabled. Use trusted repositories because Git can still apply configured filters.

## Refresh a worktree

Select a repository or worktree, click **Refresh**, or return to the app to
reload the worktree list and selected status. If the selected file still
appears in the same change group, its diff reloads too. An automatic refresh
skips a busy workspace. It never fetches or scans other hosts.

**Auto-refresh (30s)** is off by default. Enable it in the footer for periodic
updates while the window is active. The preference is saved in the same JSON
file as registrations. Startup still waits for you to select a repository.

RemoteGit keeps up to eight recent worktree statuses in memory. **Stale**
marks a previous result and its last read time while refreshing or after a
failed or cancelled refresh, including a diff reload. A change to the branch,
HEAD or worktree metadata invalidates the old snapshot. Cached rows cannot open a diff until the
read succeeds. Choose **Refresh** to resume after an error or cancellation.
Status and diff contents are never saved to the settings file.

## Inspect a repository over SSH

1. Configure an alias in your OpenSSH config. Verify the host key independently and complete the first connection in a terminal. Check that `ssh -T -o BatchMode=yes -o StrictHostKeyChecking=yes dev git --version` works, replacing `dev` with your alias. Use key authentication with an unlocked agent if needed. Keep non-interactive shell startup output off stdout.
2. Choose **+ SSH host** and enter the alias alone. Set the username, port and any jump host in SSH config. The alias is saved without connecting. Aliases accept ASCII letters, digits, underscores, dots and hyphens and cannot start with a dot or hyphen.
3. Select that host, choose **+ SSH repository**, and enter an absolute remote path such as `/srv/projects/example`. Local and SSH registrations are separate even when the paths match. Select a worktree and a change as above.
4. Select another host or **Local** to leave a failed request. Use **Refresh** to retry a registered repository. **Edit alias** keeps the registered paths for the same host. **Remove host** forgets its registrations after confirmation. Neither operation edits SSH config or remote files.

Each read uses the OS SSH client with an 8-second connection timeout and a 20-second command limit. Cancelling stops the local client. Remote termination cannot be guaranteed. RemoteGit never saves credentials or accepts a new host key. Remote Windows shells and interactive authentication are unsupported.

## Development

Install the exact .NET 10 LTS SDK in `global.json` (10.0.405).
The desktop uses Avalonia 12.2.2 with Fluent and the bundled Inter font.
Tests use temporary local Git repositories. Run these commands from the repository root.

```sh
dotnet restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build --filter 'Category!=SshIntegration'
dotnet run --project src/RemoteGit.Desktop -c Release --no-build
```

The last command needs a graphical session. On Linux, run
`bash tests/ssh-fixture.sh` after building for the additional OpenSSH integration
test (requires Python 3, ssh-keygen, ssh, /usr/sbin/sshd and /run/sshd).
It uses a temporary loopback-only server and disposable keys. See
[testing](docs/testing.md) for details. To publish a self-contained
Windows x64 build, run the following from the same directory.

```sh
dotnet publish src/RemoteGit.Desktop -c Release -r win-x64 --self-contained true -o artifacts/win-x64
```

CI builds and tests on Linux and Windows. The Windows ZIP workflow runs
on pull requests and manual dispatch. Download the `RemoteGit-win-x64-<sha>`
artifact within seven days, extract the entire ZIP, and launch
`RemoteGit.Desktop.exe`. Verify both pane dividers and resizing at different
DPI settings on Windows.

- [Agent instructions](AGENTS.md)
- [Requirements](docs/requirements.md)
- [Architecture](docs/architecture.md)
- [UI design](docs/ui-design.md)
- [Non-goals](docs/non-goals.md)
- [Roadmap](docs/roadmap.md)
- [CI/CD](docs/ci-cd.md)
- [Testing](docs/testing.md)
- [First Codex task](docs/bootstrap-task.md)

## Licenses

RemoteGit is available under the [MIT license](LICENSE). The Windows x64
self-contained build includes [third-party notices](THIRD-PARTY-NOTICES.txt).
Keep `LICENSE`, `THIRD-PARTY-NOTICES.txt` and the entire `licenses/` directory
with the application when redistributing it.

## 日本語の説明

RemoteGit は、作業中のブランチやファイルの変更をマウスで確認できる軽量なデスクトップ Git クライアントです。
同じリポジトリに複数の作業ディレクトリ（worktree）がある場合も、一覧から切り替えて、それぞれの変更を確認できます。

現在は開発初期の**読み取り専用**版です。コミットやブランチの切り替え、同期には引き続き Git CLI などを使ってください。
バージョンごとの開発予定は[ロードマップ](docs/roadmap.md)で確認できます。

### Windows で試す

1. Git をインストールし、ターミナルで `git --version` が実行できることを確認します。動作確認に使用したバージョンは Git 2.56.1 です。
2. [Windows ZIP ワークフロー](https://github.com/you-sk/RemoteGit/actions/workflows/windows.yml)で、信頼できるブランチとコミットの実行結果を開きます。GitHub にログインし、**Artifacts** から `RemoteGit-win-x64-<sha>` をダウンロードします。保存期間は 7 日間です。
3. ZIP をフォルダーごと展開し、`RemoteGit.Desktop.exe` を起動します。Windows x64 用の ZIP には .NET ランタイムが含まれています。

### ローカルの変更を確認する

1. **Workspaces** の **Local** で、既存の作業ディレクトリを登録します。Git が設定済みのフィルターを実行する場合があるため、信頼できるリポジトリを選んでください。ベアリポジトリは対象外です。
2. worktree を選ぶと、そのブランチと変更一覧が表示されます。上流ブランチとの差は手元の参照に基づきます。RemoteGit は自動で fetch しません。
3. ファイルを選ぶと右側に差分が表示されます。同じファイルをステージした後にさらに編集した場合は、**Staged**（ステージ済み）と **Unstaged**（未ステージ）の両方で、それぞれの差分を確認できます。**Conflicted** は競合中、**Untracked** は未追跡のファイルです。
4. 外部ツールで変更したら **Refresh** を押します。警告が出たときは一覧が空でも変更がないとは限りません。詳細を確認し、原因を解消してから再度更新してください。

**Remove registration** は、そのリポジトリと関連する worktree を一覧から外します。ディスク上のファイルは残ります。

### 最新の状態に更新する

worktree を選んだときやアプリに戻ったときに、worktree 一覧と選択中の変更を再取得します。選択中のファイルが同じグループに残っていれば差分も更新します。

画面下部の **Auto-refresh (30s)** をオンにすると、ウィンドウがアクティブな間、選択中の worktree だけを 30 秒ごとに更新します。処理中は次の更新を見送ります。初期値はオフで、変更は次回起動時も有効です。起動時に接続先を巡回することはありません。

**Stale** は前回の取得結果を表示している印です。ブランチや HEAD、worktree の登録状態の変化を検出すると古い表示を破棄します。差分の再取得を含め、更新に失敗したときや更新を取り消したときは、取得時刻を確認し、**Refresh** で再試行してください。直近 8 件の worktree の状態はメモリ内だけに保持し、変更一覧や差分は設定ファイルに保存しません。

### SSH 接続先の確認方法

**+ SSH host** が表示されるビルドでは、SSH 接続先の作業ディレクトリも確認できます。
手元の OpenSSH に接続先の別名を設定し、ホスト鍵を信頼できる経路で照合してから、ターミナルで初回接続を済ませてください。
接続先には POSIX 互換シェルと Git が必要です。

1. 次のコマンドの `dev` を設定した別名に置き換え、パスワード入力なしで Git のバージョンが表示されることを確認します。

   ```sh
   ssh -T -o BatchMode=yes -o StrictHostKeyChecking=yes dev git --version
   ```

2. **+ SSH host** に別名だけを入力します。ホストを登録しただけでは接続しません。
3. 登録したホストを選び、**+ SSH repository** に接続先の絶対パス（例 `/srv/projects/example`）を入力します。以降はローカルと同じ手順で差分を確認できます。

### 開発とセキュリティ

- ソースからのビルドとテストは、上の [Development](#development) のコマンドと[テスト方針](docs/testing.md)を参照してください。
- 脆弱性の可能性がある場合は、公開 Issue への投稿を避け、[セキュリティポリシー](SECURITY.md)に沿って非公開で報告してください。日本語で報告できます。
