using System.Text;
using Xunit;

namespace RemoteGit.Core.Tests;

public sealed class LocalGitTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("RemoteGit test ").FullName;
    private readonly LocalGit git = new();
    private readonly GitService service = new(new LocalGit());
    private string FileName(string name) => Path.Combine(root, name);

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(root, true);
    }

    private async Task Run(params string[] args)
    {
        var result = await git.RunAsync(root, args, default);
        Assert.True(result.ExitCode == 0, result.Error);
    }

    private async Task<Repository> Init(bool commit = true)
    {
        await Run("init", "-b", "main");
        await Run("config", "user.email", "test@example.invalid");
        await Run("config", "user.name", "Test");
        await Run("config", "commit.gpgSign", "false");
        await Run("config", "core.autocrlf", "false");
        if (commit)
        {
            File.WriteAllText(FileName("tracked"), "old\n");
            await Run("add", "tracked");
            await Run("commit", "-m", "initial");
        }
        return await service.RegisterAsync(root);
    }

    [Fact]
    public async Task DetectsUnbornAndPreservesLiteralPaths()
    {
        var repo = await Init(false);
        var name = OperatingSystem.IsWindows() ? "-空 白 '$;[1]" : "-空 白 '$;[1]\n";
        File.WriteAllText(FileName(name), "first\n");
        var status = await service.StatusAsync(repo, repo.Anchor);
        Assert.Null(status.Head);
        Assert.Null(status.Upstream);
        var item = Assert.Single(status.Changes);
        Assert.Equal(name, item.Path);
        Assert.Contains("+first", await service.DiffAsync(repo, repo.Anchor, item));
        await Run("add", "--", name);
        item = Assert.Single((await service.StatusAsync(repo, repo.Anchor)).Changes);
        Assert.Equal(ChangeKind.Staged, item.Kind);
        Assert.Contains("+first", await service.DiffAsync(repo, repo.Anchor, item));
    }

    [Fact]
    public async Task SeparatesIndexAndWorkingTreeAndNumbersLines()
    {
        var repo = await Init();
        Assert.Empty((await service.StatusAsync(repo, repo.Anchor)).Changes);
        File.WriteAllText(FileName("tracked"), "index\n");
        await Run("add", "tracked");
        File.WriteAllText(FileName("tracked"), "working\n");
        var status = await service.StatusAsync(repo, repo.Anchor);
        Assert.Equal(1, status.Count);
        var staged = await service.DiffAsync(repo, repo.Anchor, status.Changes.Single(c => c.Kind == ChangeKind.Staged));
        var working = await service.DiffAsync(repo, repo.Anchor, status.Changes.Single(c => c.Kind == ChangeKind.Unstaged));
        Assert.Contains("-old", staged);
        Assert.Contains("+index", staged);
        Assert.DoesNotContain("working", staged);
        var lines = DiffLine.Parse(working);
        Assert.Contains(new DiffLine(1, null, "-index"), lines);
        Assert.Contains(new DiffLine(null, 1, "+working"), lines);
    }

    [Fact]
    public async Task RenameAndDeleteDoNotInvokeExternalDiffOrTextconv()
    {
        var repo = await Init();
        await Run("config", "diff.external", "does-not-exist");
        await Run("config", "diff.check.textconv", "does-not-exist");
        File.WriteAllText(FileName(".git/info/attributes"), "* diff=check\n");
        await Run("config", "diff.renames", "false");
        await Run("mv", "tracked", "new name");
        var item = Assert.Single((await service.StatusAsync(repo, repo.Anchor)).Changes);
        Assert.Equal("tracked", item.Original);
        Assert.Contains("rename from tracked", await service.DiffAsync(repo, repo.Anchor, item));
        File.Delete(FileName("new name"));
        var deleted = (await service.StatusAsync(repo, repo.Anchor)).Changes.Single(c => c.Code == "D");
        Assert.Contains("-old", await service.DiffAsync(repo, repo.Anchor, deleted));
    }

    [Fact]
    public async Task StagedDeletionExcludesFilesInsideReplacementDirectory()
    {
        var repo = await Init();
        await Run("rm", "tracked");
        Directory.CreateDirectory(FileName("tracked"));
        File.WriteAllText(FileName("tracked/child"), "unrelated\n");
        await Run("add", "tracked/child");
        var changes = (await service.StatusAsync(repo, repo.Anchor)).Changes;
        var deletion = changes.Single(c => c.Path == "tracked");
        var diff = await service.DiffAsync(repo, repo.Anchor, deletion);
        Assert.Contains("-old", diff);
        Assert.DoesNotContain("child", diff);
        Assert.DoesNotContain("unrelated", diff);
    }

    [Fact]
    public async Task RenameIntoDirectoryWithSameNameStillIncludesBothSides()
    {
        var repo = await Init();
        File.Move(FileName("tracked"), FileName("temp"));
        Directory.CreateDirectory(FileName("tracked"));
        File.Move(FileName("temp"), FileName("tracked/child"));
        await Run("add", "-A");
        var change = Assert.Single((await service.StatusAsync(repo, repo.Anchor)).Changes);
        var diff = await service.DiffAsync(repo, repo.Anchor, change);
        Assert.Contains("rename from tracked", diff);
        Assert.Contains("rename to tracked/child", diff);
    }

    [Fact]
    public async Task StagedDiffTreatsWildcardCharactersLiterally()
    {
        var repo = await Init();
        File.WriteAllText(FileName("[ab]"), "chosen\n");
        File.WriteAllText(FileName("a"), "other\n");
        await Run("add", "-A");
        var changes = (await service.StatusAsync(repo, repo.Anchor)).Changes;
        var diff = await service.DiffAsync(repo, repo.Anchor, changes.Single(c => c.Path == "[ab]"));
        Assert.Contains("+chosen", diff);
        Assert.DoesNotContain("+other", diff);
    }

    [Fact]
    public async Task BinaryAndOversizedPreviewsAreExplicit()
    {
        var repo = await Init();
        File.WriteAllBytes(FileName("bin"), [1, 0, 2]);
        File.WriteAllBytes(FileName("large"), new byte[1048577]);
        var changes = (await service.StatusAsync(repo, repo.Anchor)).Changes;
        Assert.Contains("Binary", await service.DiffAsync(repo, repo.Anchor, changes.Single(c => c.Path == "bin")));
        Assert.Contains("too large", await service.DiffAsync(repo, repo.Anchor, changes.Single(c => c.Path == "large")));
        Assert.Contains("too large", Assert.Single(DiffLine.Parse(new string('a', 16385))).Text);
    }

    [Fact]
    public async Task DiscoversLinkedDetachedLockedAndPrunableWorktrees()
    {
        var repo = await Init();
        var linked = FileName("linked tree");
        await Run("worktree", "add", "-b", "topic", linked);
        var second = await service.RegisterAsync(linked);
        Assert.True(Registrations.Contains([repo], second));
        await Run("worktree", "lock", "--reason", "in use", linked);
        var trees = await service.WorktreesAsync(second);
        Assert.True(trees[0].Main);
        Assert.False(trees[1].Main);
        Assert.Equal("topic", trees[1].Branch);
        Assert.True(trees[1].Locked);
        await Run("worktree", "unlock", linked);
        await Run("-C", linked, "switch", "--detach");
        Assert.True((await service.WorktreesAsync(repo))[1].Detached);
        Assert.Equal("(detached)", (await service.StatusAsync(second, second.Anchor)).Branch);
        Directory.Delete(linked, true);
        Assert.True((await service.WorktreesAsync(repo))[1].Prunable);
        await Assert.ThrowsAsync<IOException>(() => service.WorktreesAsync(second));
        await Run("worktree", "prune", "--expire", "now");
        Assert.Single(await service.WorktreesAsync(repo));
    }

    [Fact]
    public async Task ShowsLocalUpstreamCountsAndConflicts()
    {
        var repo = await Init();
        await Run("switch", "-c", "topic");
        File.WriteAllText(FileName("tracked"), "topic\n");
        await Run("commit", "-am", "topic");
        await Run("switch", "main");
        await Run("branch", "--set-upstream-to=topic");
        File.WriteAllText(FileName("tracked"), "main\n");
        await Run("commit", "-am", "main");
        var status = await service.StatusAsync(repo, repo.Anchor);
        Assert.Equal("topic", status.Upstream);
        Assert.Equal(1, status.Ahead);
        Assert.Equal(1, status.Behind);
        var result = await git.RunAsync(root, ["merge", "topic"], default);
        Assert.Equal(1, result.ExitCode);
        var conflict = Assert.Single((await service.StatusAsync(repo, repo.Anchor)).Changes);
        Assert.Equal(ChangeKind.Conflicted, conflict.Kind);
        Assert.Equal("UU", conflict.Code);
    }

    [Fact]
    public async Task RejectsInvalidBareAndReplacedLocations()
    {
        await Assert.ThrowsAsync<IOException>(() => service.RegisterAsync(root));
        var repo = await Init();
        await Run("init", "--bare", "bare");
        await Assert.ThrowsAsync<NotSupportedException>(() => service.RegisterAsync(FileName("bare")));
        await Run("init", "other");
        await Assert.ThrowsAsync<IOException>(() => service.StatusAsync(repo, FileName("other")));
    }

    [Fact]
    public async Task HandlesProcessErrorsTimeoutAndCancellation()
    {
        var result = await git.RunAsync(root, ["status"], default);
        Assert.NotEqual(0, result.ExitCode);
        Assert.NotEmpty(result.Error);
        await Assert.ThrowsAsync<ArgumentException>(() => git.RunAsync(root, ["bad\0arg"], default));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => git.RunAsync(root, ["version"], new(true)));
        await Assert.ThrowsAsync<TimeoutException>(() => new LocalGit(TimeSpan.Zero).RunAsync(root, ["version"], default));
        Assert.Throws<InvalidDataException>(() => Porcelain.Status(Encoding.UTF8.GetBytes("? incomplete")));
        Assert.Throws<InvalidDataException>(() => Porcelain.Status([0xff, 0]));
    }

    [Fact]
    public async Task UntrackedDashIsAFileAndTraversalIsRejected()
    {
        var repo = await Init();
        File.WriteAllText(FileName("-"), "not stdin\n");
        var item = Assert.Single((await service.StatusAsync(repo, repo.Anchor)).Changes);
        Assert.Contains("+not stdin", await service.DiffAsync(repo, repo.Anchor, item));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            service.DiffAsync(repo, repo.Anchor, item with { Path = "../outside" }));
    }

    [Fact]
    public async Task RejectsPartialOutputAndPreservesTheIndex()
    {
        var repo = await Init();
        var index = FileName(".git/index");
        var original = File.ReadAllBytes(index);
        File.WriteAllText(FileName("tracked"), new string('a', 2200000));
        var item = Assert.Single((await service.StatusAsync(repo, repo.Anchor)).Changes);
        await Assert.ThrowsAsync<InvalidDataException>(() => service.DiffAsync(repo, repo.Anchor, item));
        Assert.Equal(original, File.ReadAllBytes(index));
    }

    [Fact]
    public void RejectsTruncatedRenameAndInvalidUtf8()
    {
        var incomplete = "# branch.oid (initial)\0# branch.head main\02 R. N... 100644 100644 100644 a b R100 new\0";
        Assert.Throws<InvalidDataException>(() => Porcelain.Status(Encoding.UTF8.GetBytes(incomplete)));
        Assert.Throws<InvalidDataException>(() => Porcelain.Decode([0xc3, 0x28]));
    }

    [Fact]
    public async Task UnregisterOnlyChangesVersionedSettings()
    {
        var repo = await Init();
        var file = FileName("settings.json");
        var store = new Registrations(file);
        Assert.Empty(store.Load());
        store.Save([repo]);
        Assert.Equal(repo, Assert.Single(store.Load()));
        store.Save([]);
        Assert.Empty(store.Load());
        Assert.True(File.Exists(FileName("tracked")));
        File.WriteAllText(file, """{"Version":2,"Repositories":[]}""");
        Assert.Throws<InvalidDataException>(() => store.Load());
        File.WriteAllText(file, "{");
        Assert.Throws<System.Text.Json.JsonException>(() => store.Load());
    }
}
