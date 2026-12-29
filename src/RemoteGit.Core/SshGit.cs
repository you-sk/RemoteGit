using System.Text.RegularExpressions;

namespace RemoteGit.Core;

public sealed record SshHost(Guid Id, string Alias)
{
    public static bool IsValid(string? alias) => alias != null &&
        Regex.IsMatch(alias, @"\A[A-Za-z0-9_][A-Za-z0-9_.-]{0,254}\z");
}

public sealed class SshGit : IGitExecutor
{
    public SshHost Host { get; }
    private readonly string? configFile;
    private readonly TimeSpan? timeout;

    public SshGit(SshHost host, string? configFile = null, TimeSpan? timeout = null)
    {
        if (host.Id == Guid.Empty || !SshHost.IsValid(host.Alias))
            throw new ArgumentException("Use an SSH config alias containing letters, digits, dots, underscores or hyphens.");
        Host = host;
        this.configFile = configFile;
        this.timeout = timeout;
    }

    public static string Quote(string value)
    {
        if (value.Contains('\0')) throw new ArgumentException("SSH arguments cannot contain NUL.");
        return "'" + value.Replace("'", "'\\''") + "'";
    }

    // Only the fixed script is shell syntax. Paths and Git arguments are quoted separately.
    private static string Command(string directory, string[] args)
    {
        string prefix = "";
        if (args is ["diff", .., "--no-index", "--", "/dev/null", var path])
        {
            if (path.StartsWith('/') || path.Split('/').Contains(".."))
                throw new InvalidDataException("Invalid untracked path.");
            // A Windows checkout may compile CRLF into raw strings. Normalize only
            // the script, never the user-supplied paths (which may contain CR/LF).
            const string guard = """
                parent=$file
                while [ "$parent" != "${parent%/*}" ]; do
                    parent=${parent%/*}
                    if [ -L "$parent" ]; then echo 'Directory changed to a link.' >&2; exit 1; fi
                done
                if [ ! -f "$file" ] || [ -L "$file" ] || ! size=$(wc -c < "$file") || [ "$size" -gt 1048576 ]; then
                    echo 'Untracked file unavailable, too large or unsupported.'
                    exit 0
                fi
                """;
            prefix = $"cd {Quote(directory)} && file={Quote(path)} || exit 1; " +
                guard.ReplaceLineEndings("\n") + "\n";
        }
        return prefix + "unset GIT_DIR GIT_WORK_TREE GIT_COMMON_DIR GIT_INDEX_FILE GIT_OBJECT_DIRECTORY " +
            "GIT_LITERAL_PATHSPECS GIT_GLOB_PATHSPECS GIT_NOGLOB_PATHSPECS GIT_ICASE_PATHSPECS; " +
            "LC_ALL=C GIT_OPTIONAL_LOCKS=0 GIT_TERMINAL_PROMPT=0 GIT_NO_LAZY_FETCH=1 git " +
            string.Join(' ', GitProcess.Arguments(directory, args).Select(Quote));
    }

    public Task<GitResult> RunAsync(string directory, string[] arguments, CancellationToken token) =>
        Task.Run(async () =>
        {
            if (!GitService.Absolute(directory, true))
                throw new ArgumentException("Enter an absolute POSIX path.");
            var start = GitProcess.StartInfo("ssh");
            if (configFile != null)
            {
                start.ArgumentList.Add("-F");
                start.ArgumentList.Add(configFile);
            }
            foreach (var arg in new[] { "-T", "-o", "BatchMode=yes", "-o", "StrictHostKeyChecking=yes",
                "-o", "ConnectTimeout=8", "-o", "ClearAllForwardings=yes", "-o", "ForwardAgent=no",
                "-o", "UpdateHostKeys=no", "--", Host.Alias, Command(directory, arguments) })
                start.ArgumentList.Add(arg);
            var result = await GitProcess.RunAsync(start, timeout, token);
            if (result.ExitCode == 255)
                throw new IOException($"SSH {Host.Alias} failed. {result.Error}");
            return result;
        }, token);
}
