# RemoteGit

A lightweight, mouse-first desktop Git client for local repositories, multiple SSH hosts, and Git worktrees.

**Status: planning / pre-alpha. No runnable application yet.**

RemoteGit focuses on the present state of development: what changed, where it changed, and what to do next. It is not an IDE, history explorer, or AI agent. Git operations use Git CLI in the environment containing the working tree. SSH hosts are peers of the local machine, not a separate mode.

## Planned capabilities

- Organize registered repositories by host, then repository and worktree.
- Inspect current branch, working changes, staging, diffs and concise commit lists.
- Switch/create/delete local branches, cherry-pick, commit, fetch, pull and push.
- Discover and manage linked worktrees.
- Open an external terminal in the selected working directory.
- Stay responsive when hosts are unreachable or external Git tools change state.

## Platform and prerequisites

C# / Avalonia, Windows first. macOS and Linux are future supported platforms. Local Git and OpenSSH must be installed; remote hosts need Git and a supported shell. No remote agent, filesystem mount, GitHub API dependency, or embedded AI.

## Development

Development is intended to take place in Codex Cloud. Submit focused changes through PRs, build and test in CI, and download artifacts for local GUI and real SSH verification. The implementation bootstrap will pin the .NET SDK and Avalonia versions and add exact build commands.

- [Agent instructions](AGENTS.md)
- [Requirements](docs/requirements.md)
- [Architecture](docs/architecture.md)
- [UI design](docs/ui-design.md)
- [Non-goals](docs/non-goals.md)
- [Roadmap](docs/roadmap.md)
- [CI/CD](docs/ci-cd.md)
- [Testing](docs/testing.md)
- [First Codex task](docs/bootstrap-task.md)

License: [MIT](LICENSE). Initially developed in a private repository.
