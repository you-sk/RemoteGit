using System.ComponentModel;
using RemoteGit.Core;

namespace RemoteGit.Desktop;

public sealed record Location(Repository Repository, Worktree? Tree = null)
{
    public string Path => Tree?.Path ?? Repository.Anchor;
    public string Title => Tree == null ? System.IO.Path.GetFileName(Path) :
        Tree.Bare ? "Bare repository" : Tree.Detached ? $"Detached {Tree.Head?[..Math.Min(8, Tree.Head.Length)]}" :
        Tree.Branch ?? "Unknown branch";
    public string Detail => Tree == null ? Path : (Tree.Main ? "Main" : "Linked") +
        (Tree.Locked ? " · Locked" : "") + (Tree.Prunable ? " · Prunable" : "") + " · " + Path;
    public int Indent => Tree == null ? 0 : 18;
}

public sealed record FileRow(string Title, Change? Change)
{
    public bool IsFile => Change != null;
    public string Code => Change?.Code ?? "";
}

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private readonly GitService git = new(new LocalGit());
    private readonly Registrations store = new(System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RemoteGit", "repositories.json"));
    private Repository[] repositories = [];
    private readonly Dictionary<Repository, List<Worktree>> trees = [];
    private CancellationTokenSource current = new();
    private bool saving;
    private bool loaded;

    public event PropertyChangedEventHandler? PropertyChanged;
    public List<Location> Locations { get; private set; } = [];
    public Location? Selected { get; private set; }
    public List<FileRow> Files { get; private set; } = [];
    public List<DiffLine> Lines { get; private set; } = [];
    private WorkspaceState workspace = WorkspaceState.Empty;
    public string Selection => workspace.SelectedWorktree ?? Selected?.Path ?? "No worktree selected";
    public string Summary { get; private set; } = "Select a local repository";
    public string Status { get; private set; } = "Status not loaded";
    public string? Error { get; private set; }
    public string ChangeMessage { get; private set; } = "No worktree selected";
    public string DiffMessage { get; private set; } = "Select a change to view its diff";
    public string DiffTitle { get; private set; } = "Diff";
    public bool CanEdit => loaded && !saving;
    public bool CanRefresh => Selected != null && !saving;
    public bool CanCancel { get; private set; }
    public bool HasError => Error != null;
    public bool Empty => Locations.Count == 0;

    // Replacing ItemsSource can synchronously re-select the previous row.
    public bool UpdatingView { get; private set; }

    private void Notify()
    {
        UpdatingView = true;
        try { PropertyChanged?.Invoke(this, new(null)); }
        finally { UpdatingView = false; }
    }

    private void CancelRead()
    {
        current.Cancel();
        current.Dispose();
        current = new();
        CanCancel = false;
    }

    public void Cancel()
    {
        if (!CanCancel) return;
        CancelRead();
        if (Files.Count == 0) ChangeMessage = "Refresh to load changes";
        DiffMessage = "Read cancelled";
        Status = "Cancelled · Refresh to retry";
        Notify();
    }

    public void ShowError(Exception error)
    {
        Error = error.Message;
        Notify();
    }

    public async Task LoadAsync()
    {
        try
        {
            repositories = await Task.Run(store.Load);
            loaded = true;
            Rebuild();
        }
        catch (Exception e) { ShowError(e); }
    }

    private void Rebuild()
    {
        Locations = [];
        foreach (var repo in repositories)
        {
            Locations.Add(new(repo));
            if (trees.TryGetValue(repo, out var list))
                Locations.AddRange(list.Select(t => new Location(repo, t)));
        }
        Notify();
    }

    public async Task RegisterAsync(string path)
    {
        if (!CanEdit) return;
        saving = true;
        Error = null;
        Notify();
        Repository? added = null;
        try
        {
            var repo = await git.RegisterAsync(path);
            if (Registrations.Contains(repositories, repo))
                throw new InvalidOperationException("This repository is already registered.");
            Repository[] next = [.. repositories, repo];
            await Task.Run(() => store.Save(next));
            repositories = next;
            added = repo;
        }
        catch (Exception e) { ShowError(e); }
        finally { saving = false; Rebuild(); }
        if (added != null) await SelectAsync(new(added));
    }

    public async Task RemoveAsync()
    {
        if (!CanEdit || Selected == null) return;
        saving = true;
        var repo = Selected.Repository;
        CancelRead();
        Notify();
        try
        {
            var next = repositories.Where(r => r != repo).ToArray();
            await Task.Run(() => store.Save(next));
            repositories = next;
            trees.Remove(repo);
            Clear(null);
            ChangeMessage = "No worktree selected";
            Status = "Registration removed · Files unchanged";
        }
        catch (Exception e) { ShowError(e); }
        finally { saving = false; Rebuild(); }
    }

    private void Clear(Location? location)
    {
        Selected = location;
        workspace = location?.Tree == null ? WorkspaceState.Empty : new(location.Path);
        Error = null;
        Summary = location == null ? "Select a local repository" : "Status not loaded";
        Files = [];
        Lines = [];
        DiffTitle = "Diff";
        DiffMessage = "Select a change to view its diff";
    }

    public async Task SelectAsync(Location location)
    {
        if (saving || !repositories.Contains(location.Repository)) return;
        CancelRead();
        var token = current.Token;
        Clear(location);
        CanCancel = true;
        Status = ChangeMessage = "Loading worktrees…";
        Notify();
        try
        {
            var repo = location.Repository;
            var list = await git.WorktreesAsync(repo, token);
            token.ThrowIfCancellationRequested();
            trees[repo] = list;
            var tree = list.Find(t => GitService.Paths.Equals(t.Path, location.Path));
            Selected = new(repo, tree);
            workspace = tree == null ? WorkspaceState.Empty : new(tree.Path);
            Rebuild();
            if (tree == null || tree.Prunable || tree.Bare)
                throw new IOException(tree?.Bare == true ? "Bare repositories are unsupported." : "Worktree is unavailable.");
            Status = ChangeMessage = "Reading changes…";
            Notify();
            var state = await git.StatusAsync(repo, tree.Path, token);
            token.ThrowIfCancellationRequested();
            var branch = state.Head == null ? $"{state.Branch} (unborn)" :
                state.Branch == "(detached)" ? $"Detached {state.Head[..Math.Min(8, state.Head.Length)]}" : state.Branch;
            var tracking = state.Upstream == null ? "No upstream" : state.Upstream +
                (state.Ahead == null ? " · Counts unavailable" : $" · ↑{state.Ahead} ↓{state.Behind} (local refs)");
            Summary = $"{branch}   ·   {tracking}";
            var rows = new List<FileRow>();
            foreach (var group in state.Changes.GroupBy(c => c.Kind).OrderBy(g => g.Key))
            {
                rows.Add(new($"{group.Key} ({group.Count()})", null));
                foreach (var change in group)
                    rows.Add(new(change.Original == null ? change.Path : $"{change.Original} → {change.Path}", change));
            }
            Files = rows;
            ChangeMessage = state.IsClean ? "Working tree clean" : rows.Count == 0 ? "Status incomplete" : "";
            if (state.Warning.Length > 0) Error = state.Warning;
            workspace = new(tree.Path, state.Count);
            string count = state.Warning.Length > 0 ? "Status incomplete" : $"{workspace.ChangeCount} changed files";
            Status = $"Local   ·   {count}   ·   Refreshed {DateTime.Now:T}";
        }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            Status = ChangeMessage = "Status unavailable";
            Error = e.Message;
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        finally
        {
            if (!token.IsCancellationRequested) { CanCancel = false; Notify(); }
        }
    }

    public async Task PreviewAsync(FileRow row)
    {
        if (saving || Selected?.Tree == null || row.Change == null || !Files.Contains(row)) return;
        var target = Selected;
        CancelRead();
        var token = current.Token;
        CanCancel = true;
        Error = null;
        Lines = [];
        DiffTitle = $"{row.Change.Kind} · {row.Change.Path}";
        DiffMessage = "Reading diff…";
        Notify();
        try
        {
            var patch = await git.DiffAsync(target.Repository, target.Path, row.Change, token);
            var lines = await Task.Run(() => DiffLine.Parse(patch), token);
            token.ThrowIfCancellationRequested();
            Lines = lines;
            DiffMessage = "";
        }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            DiffMessage = "Diff unavailable";
            Error = e.Message;
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        finally
        {
            if (!token.IsCancellationRequested) { CanCancel = false; Notify(); }
        }
    }
}
