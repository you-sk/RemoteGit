using System.Text;
using System.Text.Json;
using Xunit;

namespace RemoteGit.Core.Tests;

public class SshTests
{
    [Theory]
    [InlineData("")]
    [InlineData("-oProxyCommand=bad")]
    [InlineData("user@host")]
    [InlineData("example.org\n")]
    [InlineData("host name")]
    [InlineData("alias;command")]
    [InlineData("a\0b")]
    public void RejectsInvalidAliases(string name) =>
        Assert.Throws<ArgumentException>(() => new SshGit(new(Guid.NewGuid(), name)));

    [Fact]
    public void QuotesEachArgument()
    {
        Assert.Equal("''", SshGit.Quote(""));
        Assert.Equal("'-日本 a'\\''b\n$() ; *'", SshGit.Quote("-日本 a'b\n$() ; *"));
        Assert.Throws<ArgumentException>(() => SshGit.Quote("bad\0path"));
    }

    [Fact]
    public void PreservesPosixWorktreePathsOnAnyClient()
    {
        const string path = "/tmp/Case\\folder\n空 白";
        var data = Encoding.UTF8.GetBytes($"worktree {path}\0HEAD {new string('a', 40)}\0branch refs/heads/main\0\0");
        Assert.Equal(path, Assert.Single(Porcelain.Worktrees(data, remote: true)).Path);
    }

    [Fact]
    public void MigratesLocalRegistrationsAndGroupsByStableHostId()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "settings.json");
            var store = new Registrations(file);
            var local = new Repository(dir.FullName, Path.Combine(dir.FullName, ".git"));
            File.WriteAllText(file, JsonSerializer.Serialize(new { Version = 1, Repositories = new[] { local } }));
            Assert.Equal(local, Assert.Single(store.LoadWorkspace().Repositories));
            var a = new SshHost(Guid.NewGuid(), "dev-1");
            var b = new SshHost(Guid.NewGuid(), "dev_2");
            var remote = new Repository("/src/a", "/src/a/.git", a.Id);
            var other = remote with { HostId = b.Id };
            Assert.False(Registrations.Contains([remote], other));
            Assert.False(Registrations.Contains([remote], remote with { CommonDirectory = "/src/A/.git" }));
            Assert.True(Registrations.Contains([remote], remote with { Anchor = "/linked" }));
            store.Save([local, remote, other], [a, b]);
            var saved = store.LoadWorkspace();
            Assert.Equal(3, saved.Repositories.Length);
            Assert.Equal(2, saved.Hosts.Length);
            Assert.Throws<InvalidDataException>(() => store.Save([remote], [b]));
            Assert.Throws<InvalidDataException>(() => store.Save([], [a, b with { Alias = "DEV-1" }]));
            store.Save([local, remote], [a with { Alias = "renamed" }]);
            Assert.Equal(a.Id, store.LoadWorkspace().Repositories[1].HostId);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task NeverFallsBackToLocalOrAnotherHost()
    {
        var repo = new Repository("/src", "/src/.git", Guid.NewGuid());
        await Assert.ThrowsAsync<InvalidOperationException>(() => new GitService(new LocalGit()).WorktreesAsync(repo));
        var ssh = new SshGit(new(Guid.NewGuid(), "build"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new GitService(ssh).WorktreesAsync(repo));
        await Assert.ThrowsAsync<ArgumentException>(() => new GitService(ssh).RegisterAsync(@"C:\src"));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ssh.RunAsync("/src", ["status"], new(true)));
    }

    private sealed class FixtureFactAttribute : FactAttribute
    {
        public FixtureFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("REMOTEGIT_TEST_CONFIG") == null)
                Skip = "Run bash tests/ssh-fixture.sh on Linux.";
        }
    }

    [FixtureFact, Trait("Category", "SshIntegration")]
    public async Task OpenSshParityAndIsolation()
    {
        var config = Environment.GetEnvironmentVariable("REMOTEGIT_TEST_CONFIG")!;
        SshGit Executor(string alias, TimeSpan? timeout = null) => new(new(Guid.NewGuid(), alias), config, timeout);
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var path = temp.CreateSubdirectory("git '空 白; $()").FullName;
            var cli = new LocalGit();
            async Task Git(params string[] args)
            {
                var result = await cli.RunAsync(path, args, default);
                Assert.True(result.ExitCode == 0, result.Error);
            }
            await Git("init", "-b", "main");
            var name = "-a'b $HOME; 表\n[1]";
            File.WriteAllText(Path.Combine(path, name), "base\n");
            await Git("add", "--", name);
            await Git("-c", "user.name=Fixture", "-c", "user.email=test@example.invalid", "commit", "-m", "base");
            await Git("worktree", "add", "-b", "topic", Path.Combine(temp.FullName, "linked"));
            File.WriteAllText(Path.Combine(path, name), "index\n");
            await Git("add", "--", name);
            File.WriteAllText(Path.Combine(path, name), "working\n");
            File.WriteAllText(Path.Combine(path, "untracked ' $()\r\n"), "untracked\n");

            var local = new GitService(cli);
            var remote = new GitService(Executor("good"));
            var a = await local.RegisterAsync(path);
            var b = await remote.RegisterAsync(path);
            Assert.Equal(a, b with { HostId = null });
            var trees = await remote.WorktreesAsync(b);
            Assert.Equal(2, trees.Count);
            Assert.Equal(await local.WorktreesAsync(a), trees);
            var linked = Assert.Single(trees, t => !t.Main);
            var linkedState = await remote.StatusAsync(b, linked.Path);
            Assert.True(linkedState.IsClean, linkedState.Warning);
            Assert.Equal("topic", linkedState.Branch);
            var state = await remote.StatusAsync(b, path);
            Assert.Equal("main", state.Branch);
            Assert.Equal(3, state.Changes.Count);
            Assert.Equal((await local.StatusAsync(a, path)).Changes, state.Changes);
            foreach (var change in state.Changes)
                Assert.Equal(await local.DiffAsync(a, path, change), await remote.DiffAsync(b, path, change));

            File.WriteAllBytes(Path.Combine(path, "large"), new byte[1048577]);
            File.CreateSymbolicLink(Path.Combine(path, "link"), Path.Combine(path, name));
            foreach (var file in new[] { "large", "link" })
            {
                var preview = await remote.DiffAsync(b, path, new Change(file, ChangeKind.Untracked, "?"));
                Assert.Contains("unsupported", preview);
            }
            var directoryLink = Directory.CreateSymbolicLink(Path.Combine(path, "external"), linked.Path);
            await Assert.ThrowsAsync<IOException>(() =>
                remote.DiffAsync(b, path, new Change("external/" + name, ChangeKind.Untracked, "?")));
            directoryLink.Delete();
            File.Delete(Path.Combine(path, "link"));
            File.Delete(Path.Combine(path, "large"));
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                remote.DiffAsync(b, path, new Change("../outside", ChangeKind.Untracked, "?")));
            await Assert.ThrowsAsync<IOException>(() => new GitService(Executor("offline")).RegisterAsync(path));
            var unknown = await Assert.ThrowsAsync<IOException>(() => new GitService(Executor("unknown")).RegisterAsync(path));
            Assert.Contains("host key verification failed", unknown.Message, StringComparison.OrdinalIgnoreCase);
            await Assert.ThrowsAsync<IOException>(() => new GitService(Executor("denied")).RegisterAsync(path));
            await Assert.ThrowsAsync<TimeoutException>(() => Executor("good", TimeSpan.FromMilliseconds(1)).RunAsync(path, ["status"], default));
            var second = await new GitService(Executor("second")).RegisterAsync(path);
            Assert.False(Registrations.Contains([b], second));
            Assert.Equal(state.Changes, (await local.StatusAsync(a, path)).Changes);
        }
        finally { temp.Delete(true); }
    }
}
