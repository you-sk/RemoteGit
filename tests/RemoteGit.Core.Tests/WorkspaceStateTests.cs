using Xunit;

namespace RemoteGit.Core.Tests;

public class WorkspaceStateTests
{
    [Fact]
    public void EmptyWorkspaceHasNoSelectionOrStatus()
    {
        Assert.Null(WorkspaceState.Empty.SelectedWorktree);
        Assert.Null(WorkspaceState.Empty.ChangeCount);
    }

    [Fact]
    public void UnreadStatusIsDistinctFromClean()
    {
        const string path = "/src/開発 branch ";
        var unread = new WorkspaceState(path);
        Assert.Equal(path, unread.SelectedWorktree);
        Assert.Null(unread.ChangeCount);
        Assert.Equal(0, new WorkspaceState(path, 0).ChangeCount);
    }

    [Fact]
    public void RejectsInvalidSelectionAndCount()
    {
        Assert.Throws<ArgumentException>(() => new WorkspaceState(" "));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkspaceState("/src", -1));
    }
}
