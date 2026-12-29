# RemoteGit security policy

## Report a vulnerability

[Report a vulnerability privately on GitHub](https://github.com/you-sk/RemoteGit/security/advisories/new).
Sign in to GitHub to use the form. You can write in English or Japanese.

Please keep potential vulnerabilities out of public issues, pull requests and
comments. If you are unsure whether a bug affects security, use the private form.
Examples include unexpected command execution, access to files outside the
selected worktree, or disclosure of credentials.

Include the following details when available:

- The RemoteGit version or commit SHA, operating system and Git version.
- The action you took, what you expected and what happened instead.
- Who could trigger the problem, what access they would need and the potential impact.
- Minimal steps to reproduce the problem in a disposable repository you control.

Use fictional names and paths. Remove secrets, private repository content,
hostnames and personal details from logs, diffs and screenshots. Never send
passwords, tokens, SSH private keys or complete configuration files. If a
credential has been exposed, revoke or rotate it immediately.

## Supported versions

RemoteGit is in pre-alpha. Security fixes target the latest code on `main`.
Reports about older builds are welcome. Please include the commit SHA if you
used a GitHub Actions build. Backports to older builds are not guaranteed.

## Coordinated disclosure

Please keep follow-up discussions in the private GitHub report. Before sharing
details publicly, coordinate the timing with the maintainer so users have a
chance to apply a fix.
