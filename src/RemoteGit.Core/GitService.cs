namespace RemoteGit.Core;

public sealed record Repository(string Anchor, string CommonDirectory);

public sealed class GitService(IGitExecutor executor)
{
    public static StringComparer Paths { get; } = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private async Task<byte[]> Read(string path, CancellationToken token, params string[] args)
    {
        var result = await executor.RunAsync(path, args, token).ConfigureAwait(false);
        if (result.ExitCode != 0 && !(result.ExitCode == 1 && args.TakeWhile(a => a != "--").Contains("--no-index") && result.Output.Length > 0))
            throw new IOException(string.IsNullOrEmpty(result.Error) ? $"Git exited with code {result.ExitCode}." : result.Error);
        return result.Output;
    }

    private async Task<string> Location(string path, string option, CancellationToken token)
    {
        var data = await Read(path, token, "rev-parse", "--path-format=absolute", option).ConfigureAwait(false);
        string value = Porcelain.Decode(data);
        if (!value.EndsWith('\n') || !Path.IsPathFullyQualified(value[..^1]))
            throw new InvalidDataException("Git returned an invalid location.");
        return Path.GetFullPath(value[..^1]);
    }

    public async Task<Repository> RegisterAsync(string path, CancellationToken token = default)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Choose an absolute directory.");
        var bare = await Read(path, token, "rev-parse", "--is-bare-repository").ConfigureAwait(false);
        if (Porcelain.Decode(bare).Trim() == "true")
            throw new NotSupportedException("Bare repositories are not supported.");
        var root = await Location(path, "--show-toplevel", token).ConfigureAwait(false);
        return new(root, await Location(root, "--git-common-dir", token).ConfigureAwait(false));
    }

    private async Task Verify(Repository repository, string path, CancellationToken token)
    {
        var root = await Location(path, "--show-toplevel", token).ConfigureAwait(false);
        if (!Paths.Equals(root, path) ||
            !Paths.Equals(await Location(path, "--git-common-dir", token).ConfigureAwait(false), repository.CommonDirectory))
            throw new IOException("Repository location changed. Check the registration.");
    }

    public async Task<List<Worktree>> WorktreesAsync(Repository repository, CancellationToken token = default)
    {
        await Verify(repository, repository.Anchor, token).ConfigureAwait(false);
        return Porcelain.Worktrees(await Read(repository.Anchor, token, "worktree", "list", "--porcelain", "-z").ConfigureAwait(false));
    }

    public async Task<GitStatus> StatusAsync(Repository repository, string root, CancellationToken token = default)
    {
        await Verify(repository, root, token).ConfigureAwait(false);
        return Porcelain.Status(await Read(root, token, "status", "--porcelain=v2", "-z", "--branch",
            "--ahead-behind", "--untracked-files=all", "--renames").ConfigureAwait(false));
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
            if (Path.IsPathRooted(change.Path) || change.Path.Split('/', Path.DirectorySeparatorChar).Contains(".."))
                throw new InvalidDataException("Invalid untracked path.");
            var file = new FileInfo(Path.Combine(root, change.Path));
            for (var parent = file.Directory; parent != null && !Paths.Equals(parent.FullName, root); parent = parent.Parent)
                if (parent.LinkTarget != null)
                    throw new InvalidDataException("Directory changed to a link. Refresh to retry.");
            if (!file.Exists || file.LinkTarget != null || file.Length > 1024 * 1024)
                return "Untracked file unavailable, too large or unsupported.";
            args.AddRange(["--no-index", "--", "/dev/null"]);
        }
        else
        {
            args.Add("--");
            if (change.Original != null) args.Add(change.Original);
        }
        args.Add(change.Path == "-" && change.Kind == ChangeKind.Untracked ? "./-" : change.Path);
        var bytes = await Read(root, token, args.ToArray()).ConfigureAwait(false);
        if (bytes.Length == 0) return "No diff available. Refresh to check for external changes.";
        if (bytes.Contains((byte)0)) return "Binary file. Preview unavailable.";
        return Porcelain.Decode(bytes);
    }
}
