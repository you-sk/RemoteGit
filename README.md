# RemoteGit

A lightweight, mouse-first desktop Git client for local repositories, multiple SSH hosts, and Git worktrees.

**Status: Bootstrap / pre-alpha. Only the resizable desktop shell and empty states are available.**

RemoteGit focuses on the present state of development: what changed, where it changed, and what to do next. It is not an IDE, history explorer, or AI agent. Git operations use Git CLI in the environment containing the working tree. SSH hosts are peers of the local machine, not a separate mode.

## Planned capabilities

- Organize registered repositories by host, then repository and worktree.
- Inspect current branch, working changes, staging, diffs and concise commit lists.
- Switch/create/delete local branches, cherry-pick, commit, fetch, pull and push.
- Discover and manage linked worktrees.
- Open an external terminal in the selected working directory.
- Stay responsive when hosts are unreachable or external Git tools change state.

## Platform and prerequisites

C# / Avalonia, Windows first. macOS and Linux are future supported platforms. Future Git operations will require local Git and OpenSSH; remote hosts need Git and a supported shell. No remote agent, filesystem mount, GitHub API dependency, or embedded AI.

## Development

Install the exact .NET 10 LTS SDK in `global.json` (10.0.405).
The desktop uses Avalonia 12.2.2 with Fluent and the bundled Inter font.
Bootstrap has no Git or SSH runtime requirement. The cloud checkout was
verified with Git 2.56.1. Run these commands from the repository root.

```sh
dotnet restore
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet run --project src/RemoteGit.Desktop -c Release --no-build
```

The last command needs a graphical session. To publish a self-contained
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
