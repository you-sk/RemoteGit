namespace RemoteGit.Core;

public sealed record WorkspaceState
{
    public static WorkspaceState Empty { get; } = new();

    public string? SelectedWorktree { get; }
    public int? ChangeCount { get; }

    private WorkspaceState() { }

    public WorkspaceState(string selectedWorktree, int? changeCount = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selectedWorktree);
        if (changeCount < 0)
            throw new ArgumentOutOfRangeException(nameof(changeCount));

        SelectedWorktree = selectedWorktree;
        ChangeCount = changeCount;
    }
}
