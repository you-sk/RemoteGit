namespace RemoteGit.Core;

public sealed record Repository(string Anchor, string CommonDirectory, Guid? HostId = null);

public sealed class GitService(IGitExecutor executor)
{
    public static StringComparer Paths { get; } = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private Guid? HostId => (executor as SshGit)?.Host.Id;
    private bool Remote => HostId.HasValue;
    public StringComparer PathComparer => Remote ? StringComparer.Ordinal : Paths;

    internal static bool Absolute(string path, bool remote) =>
        !string.IsNullOrEmpty(path) && !path.Contains('\0') &&
        (remote ? path.StartsWith('/') : Path.IsPathFullyQualified(path));

    private async Task<byte[]> Read(string path, CancellationToken token, params string[] args)
    {
        var result = await Execute(path, args, token).ConfigureAwait(false);
        return result.Output;
    }

    private async Task<GitResult> Execute(string path, string[] args, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var result = await executor.RunAsync(path, args, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        bool difference = result.ExitCode == 1 && result.Output.Length > 0 &&
            args.TakeWhile(a => a != "--").Contains("--no-index");
        if (result.ExitCode != 0 && !difference)
            throw new IOException(string.IsNullOrEmpty(result.Error) ? $"Git exited with code {result.ExitCode}." : result.Error);
        return result;
    }

    private async Task<string> Location(string path, string option, CancellationToken token)
    {
        var data = await Read(path, token, "rev-parse", "--path-format=absolute", option).ConfigureAwait(false);
        string value = Porcelain.Decode(data);
        if (!value.EndsWith('\n') || !Absolute(value[..^1], Remote))
            throw new InvalidDataException("Git returned an invalid location.");
        return Remote ? value[..^1] : Path.GetFullPath(value[..^1]);
    }

    public async Task<Repository> RegisterAsync(string path, CancellationToken token = default)
    {
        if (!Absolute(path, Remote)) throw new ArgumentException("Choose an absolute directory.");
        var bare = await Read(path, token, "rev-parse", "--is-bare-repository").ConfigureAwait(false);
        // A login script writing to stdout would also corrupt subsequent paths and diffs.
        switch (Porcelain.Decode(bare))
        {
            case "true\n": throw new NotSupportedException("Bare repositories are not supported.");
            case "false\n": break;
            default: throw new InvalidDataException(Remote
                ? "Unexpected Git output. Check that non-interactive SSH startup writes nothing to stdout."
                : "Invalid Git repository response.");
        }
        var root = await Location(path, "--show-toplevel", token).ConfigureAwait(false);
        return new(root, await Location(root, "--git-common-dir", token).ConfigureAwait(false), HostId);
    }

    private async Task Verify(Repository repository, string path, CancellationToken token)
    {
        if (repository.HostId != HostId) throw new InvalidOperationException("Wrong host for this repository.");
        var root = await Location(path, "--show-toplevel", token).ConfigureAwait(false);
        if (!PathComparer.Equals(root, path) ||
            !PathComparer.Equals(await Location(path, "--git-common-dir", token).ConfigureAwait(false), repository.CommonDirectory))
            throw new IOException("Repository location changed. Check the registration.");
    }

    public async Task<List<Worktree>> WorktreesAsync(Repository repository, CancellationToken token = default)
    {
        await Verify(repository, repository.Anchor, token).ConfigureAwait(false);
        return Porcelain.Worktrees(await Read(repository.Anchor, token, "worktree", "list", "--porcelain", "-z").ConfigureAwait(false), Remote);
    }

    public async Task<GitStatus> StatusAsync(Repository repository, string root, CancellationToken token = default)
    {
        await Verify(repository, root, token).ConfigureAwait(false);
        var result = await Execute(root, ["status", "--porcelain=v2", "-z", "--branch",
            "--ahead-behind", "--untracked-files=all", "--renames"], token).ConfigureAwait(false);
        // Git can exit successfully after skipping directories it cannot read.
        return Porcelain.Status(result.Output) with { Warning = result.Error };
    }

    public async Task<string> DiffAsync(Repository repository, string root, Change change, CancellationToken token = default)
    {
        await Verify(repository, root, token).ConfigureAwait(false);
        var args = new List<string> { "diff", "--no-color", "--no-ext-diff", "--no-textconv", "--no-relative",
            "--ignore-submodules=none", "--submodule=short", "--unified=3", "--src-prefix=a/", "--dst-prefix=b/" };
        if (change.Kind == ChangeKind.Staged) args.Add("--cached");
        if (change.Kind == ChangeKind.Untracked)
        {
            // --no-index accepts ordinary filesystem paths, not Git pathspecs.
            if (!Remote)
            {
                if (Path.IsPathRooted(change.Path) || change.Path.Split('/', Path.DirectorySeparatorChar).Contains(".."))
                    throw new InvalidDataException("Invalid untracked path.");
                var file = new FileInfo(Path.Combine(root, change.Path));
                for (var parent = file.Directory; parent != null && !Paths.Equals(parent.FullName, root); parent = parent.Parent)
                    if (parent.LinkTarget != null)
                        throw new InvalidDataException("Directory changed to a link. Refresh to retry.");
                if (!file.Exists || file.LinkTarget != null || file.Length > 1024 * 1024)
                    return "Untracked file unavailable, too large or unsupported.";
            }
            args.AddRange(["--no-index", "--", "/dev/null", change.Path == "-" ? "./-" : change.Path]);
        }
        else if (change.Original is { } source)
        {
            // A rename can itself cross a file/directory boundary (a -> a/b).
            if (change.Code == "C") args.AddRange(["--find-copies-harder", "--diff-filter=C"]);
            else args.AddRange(["--find-renames", "--diff-filter=R"]);
            args.AddRange(["--", ":(literal)" + source, ":(literal)" + change.Path]);
        }
        else
        {
            // Literal pathspecs still recurse when a file is replaced by a directory.
            args.AddRange(["--", ":(literal)" + change.Path, ":(exclude,literal)" + change.Path + "/"]);
        }
        var bytes = await Read(root, token, args.ToArray()).ConfigureAwait(false);
        if (bytes.Length == 0) return "No diff available. Refresh to check for external changes.";
        if (bytes.Contains((byte)0)) return "Binary file. Preview unavailable.";
        return Porcelain.Decode(bytes);
    }
}
