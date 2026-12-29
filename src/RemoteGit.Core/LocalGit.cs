using System.Diagnostics;
using System.Text;

namespace RemoteGit.Core;

public sealed record GitResult(int ExitCode, byte[] Output, string Error);

public interface IGitExecutor
{
    Task<GitResult> RunAsync(string directory, string[] arguments, CancellationToken token);
}

public sealed class LocalGit(TimeSpan? timeout = null) : IGitExecutor
{
    public Task<GitResult> RunAsync(string directory, string[] arguments, CancellationToken token) =>
        Task.Run(() => ExecuteAsync(directory, arguments, token), token);

    private async Task<GitResult> ExecuteAsync(string directory, string[] arguments, CancellationToken token)
    {
        var start = new ProcessStartInfo("git")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        // Tracked diffs supply explicit literal include/exclude pathspecs.
        if (arguments.FirstOrDefault() != "diff")
            start.ArgumentList.Add("--literal-pathspecs");
        foreach (var arg in new[] { "--no-pager", "-c", "core.fsmonitor=false",
            "-c", "diff.suppressBlankEmpty=false",
            "-c", "diff.autoRefreshIndex=false", "-C", directory }.Concat(arguments))
        {
            if (arg.Contains('\0'))
                throw new ArgumentException("Git arguments cannot contain NUL.");
            start.ArgumentList.Add(arg);
        }
        foreach (var name in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_COMMON_DIR", "GIT_INDEX_FILE", "GIT_OBJECT_DIRECTORY",
            "GIT_LITERAL_PATHSPECS", "GIT_GLOB_PATHSPECS", "GIT_NOGLOB_PATHSPECS", "GIT_ICASE_PATHSPECS" })
            start.Environment.Remove(name);
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_NO_LAZY_FETCH"] = "1";
        start.Environment["LC_ALL"] = "C";

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (timeout == TimeSpan.Zero) throw new TimeoutException("Git timed out.");
        deadline.CancelAfter(timeout ?? TimeSpan.FromSeconds(20));
        using var process = Process.Start(start) ?? throw new IOException("Cannot start Git.");
        process.StandardInput.Close();
        using var registration = deadline.Token.Register(() =>
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { } // Already exited.
            catch (System.ComponentModel.Win32Exception) when (process.HasExited) { }
        });

        // Drain both pipes concurrently. Never parse a truncated status or path.
        async Task<byte[]> ReadAsync(Stream stream, int limit)
        {
            using var output = new MemoryStream();
            var buffer = new byte[16384];
            int size;
            while ((size = await stream.ReadAsync(buffer, deadline.Token)) > 0)
            {
                if (output.Length + size > limit)
                {
                    deadline.Cancel();
                    throw new InvalidDataException("Git output too large to display.");
                }
                output.Write(buffer, 0, size);
            }
            return output.ToArray();
        }

        try
        {
            var stdout = ReadAsync(process.StandardOutput.BaseStream, 2 * 1024 * 1024);
            var stderr = ReadAsync(process.StandardError.BaseStream, 64 * 1024);
            await Task.WhenAll(stdout, stderr, process.WaitForExitAsync());
            deadline.Token.ThrowIfCancellationRequested();
            return new(process.ExitCode, await stdout, Encoding.UTF8.GetString(await stderr).Trim());
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("Git timed out.");
        }
    }
}
