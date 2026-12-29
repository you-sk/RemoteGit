using RemoteGit.Core;

namespace RemoteGit.Desktop;

public sealed class MainWindowViewModel
{
    private readonly WorkspaceState workspace = WorkspaceState.Empty;

    public string Selection => workspace.SelectedWorktree ?? "No worktree selected";
    public string Status => workspace.ChangeCount is int count ? $"Changes: {count}" : "Status not loaded";
}
