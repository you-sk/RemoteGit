using System.Text;
using Xunit;

namespace RemoteGit.Core.Tests;

public class ReadResultTests
{
    private static readonly string Root = Path.GetFullPath(Path.GetTempPath());
    private static readonly Repository Repo = new(Root, Path.Combine(Root, ".git"));
    private static readonly byte[] EmptyStatus = Encoding.UTF8.GetBytes("# branch.oid (initial)\0# branch.head main\0");

    // A completed command can race cancellation even when its caller already changed selection.
    private sealed class DelayedStatus : IGitExecutor
    {
        public TaskCompletionSource<GitResult> Response { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<GitResult> RunAsync(string directory, string[] arguments, CancellationToken token)
        {
            if (arguments[0] == "status") return Response.Task;
            Assert.Equal("rev-parse", arguments[0]);
            var path = arguments[^1] == "--show-toplevel" ? Repo.Anchor : Repo.CommonDirectory;
            return Task.FromResult(new GitResult(0, Encoding.UTF8.GetBytes(path + "\n"), ""));
        }
    }

    private sealed class NoisyStartup : IGitExecutor
    {
        public Task<GitResult> RunAsync(string directory, string[] arguments, CancellationToken token)
        {
            Assert.Equal("--is-bare-repository", arguments[^1]);
            return Task.FromResult(new GitResult(0, "Welcome!\nfalse\n"u8.ToArray(), ""));
        }
    }

    [Fact]
    public async Task RegistrationRejectsStartupTextBeforeReadingPaths()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => new GitService(new NoisyStartup()).RegisterAsync(Root));
    }

    [Fact]
    public async Task SuccessfulExitWithWarningCannotProveClean()
    {
        var executor = new DelayedStatus();
        executor.Response.SetResult(new(0, EmptyStatus, "warning: unreadable directory"));
        var state = await new GitService(executor).StatusAsync(Repo, Root);
        Assert.False(state.IsClean);
        Assert.Contains("unreadable", state.Warning);
        Assert.True(Porcelain.Status(EmptyStatus).IsClean);
    }

    [Fact]
    public async Task LateStatusIsDiscardedAfterCancellation()
    {
        using var source = new CancellationTokenSource();
        var executor = new DelayedStatus();
        var pending = new GitService(executor).StatusAsync(Repo, Root, source.Token);
        source.Cancel();
        executor.Response.SetResult(new(0, EmptyStatus, ""));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(64)]
    public void AcceptsBothGitObjectIdLengths(int length)
    {
        string id = new('a', length);
        string record = $"worktree {Root}\0HEAD {id}\0detached\0\0";
        var tree = Assert.Single(Porcelain.Worktrees(Encoding.UTF8.GetBytes(record)));
        Assert.True(tree.Detached);
        Assert.Equal(id, tree.Head);
    }

    [Fact]
    public void RejectsRelativeWorktreeAndMalformedHeads()
    {
        var relative = "worktree relative\0bare\0\0";
        var invalid = $"worktree {Root}\0HEAD invalid\0detached\0\0";
        var missing = $"worktree {Root}\0HEAD {new string('0', 40)}\0\0";
        foreach (var record in new[] { relative, invalid, missing })
            Assert.Throws<InvalidDataException>(() => Porcelain.Worktrees(Encoding.UTF8.GetBytes(record)));
        Assert.Throws<InvalidDataException>(() => Porcelain.Status("# branch.oid abc\0# branch.head main\0"u8.ToArray()));
    }
}
