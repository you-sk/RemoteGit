# RemoteGit

A lightweight, mouse-first desktop Git client for local repositories, multiple SSH hosts, and Git worktrees.

**Status: v0.1b / pre-alpha. Read-only inspection of local and SSH worktrees.**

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
