using System.ComponentModel;
using RemoteGit.Core;

namespace RemoteGit.Desktop;

public sealed record Location(SshHost? Host, Repository? Repository = null, Worktree? Tree = null)
{
    public string HostName => Host == null ? "Local" : $"SSH · {Host.Alias}";
    public string Path => Tree?.Path ?? Repository?.Anchor ?? HostName;
    public bool IsHost => Repository == null;
    public string Title => IsHost ? HostName : Tree == null ?
        (Host == null ? System.IO.Path.GetFileName(Path) : Path.Split('/')[^1]) :
        Tree.Bare ? "Bare repository" : Tree.Detached ? $"Detached {Tree.Head?[..Math.Min(8, Tree.Head.Length)]}" :
        Tree.Branch ?? "Unknown branch";
    public string Detail => Tree == null ? Path : (Tree.Main ? "Main" : "Linked") +
        (Tree.Locked ? " · Locked" : "") + (Tree.Prunable ? " · Prunable" : "") + " · " + Path;
    public int Indent => IsHost ? 0 : Tree == null ? 14 : 28;
}

public sealed record FileRow(string Title, Change? Change)
{
    public bool IsFile => Change != null;
    public string Code => Change?.Code ?? "";
}

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private SshHost[] hosts = [];
    private static GitService Service(SshHost? host) =>
        new(host == null ? new LocalGit() : new SshGit(host));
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
    public string HostName => Selected?.HostName ?? "Local";
    public string Selection => Selected?.Repository == null ? HostName :
        $"{HostName}  /  {workspace.SelectedWorktree ?? Selected.Path}";
    public bool IsSshHost => Selected is { IsHost: true, Host: not null };
    public string AddLabel => Selected?.Host == null ? "+ Local repository" : "+ SSH repository";
    public string Summary { get; private set; } = "Select or add a repository";
    public string Status { get; private set; } = "Status not loaded";
    public string? Error { get; private set; }
    public string ChangeMessage { get; private set; } = "No worktree selected";
    public string DiffMessage { get; private set; } = "Select a change to view its diff";
    public string DiffTitle { get; private set; } = "Diff";
    public bool CanEdit => loaded && !saving;
    public bool CanRefresh => Selected?.Repository != null && !saving;
    public bool CanCancel { get; private set; }
    public bool HasError => Error != null;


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
        // Mark the old read cancelled immediately, but run process-tree
        // termination callbacks off the UI thread.
        _ = CancelAndDisposeAsync(current);
        current = new();
        CanCancel = false;
    }

    private static async Task CancelAndDisposeAsync(CancellationTokenSource source)
    {
        try { await source.CancelAsync().ConfigureAwait(false); }
        finally { source.Dispose(); }
    }

    public void Cancel()
    {
        if (!CanCancel) return;
        CancelRead();
        if (Files.Count == 0) ChangeMessage = CanRefresh ? "Refresh to load changes" : "Select or add a repository";
        DiffMessage = "Read cancelled";
        Status = "Read cancelled";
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
            (repositories, hosts) = await Task.Run(store.LoadWorkspace);
            loaded = true;
            Rebuild();
        }
        catch (Exception e) { ShowError(e); }
    }

    private void Rebuild()
    {
        Locations = [];
        foreach (var host in hosts.Prepend<SshHost?>(null))
        {
            Locations.Add(new(host));
            foreach (var repo in repositories.Where(r => r.HostId == host?.Id))
            {
                Locations.Add(new(host, repo));
                if (trees.TryGetValue(repo, out var list))
                    Locations.AddRange(list.Select(t => new Location(host, repo, t)));
            }
        }
        Notify();
    }

    public async Task SaveHostAsync(SshHost? previous, string? alias)
    {
        if (!CanEdit || (previous == null && alias == null)) return;
        Cancel();
        saving = true;
        Notify();
        try
        {
            if (alias != null && !SshHost.IsValid(alias))
                throw new ArgumentException("Use an SSH alias with letters, digits, dots, underscores or hyphens. Do not enter user@host or SSH options.");
            var nextHosts = hosts.Where(h => h != previous).ToList();
            SshHost? updated = null;
            if (alias != null)
            {
                updated = new(previous?.Id ?? Guid.NewGuid(), alias);
                nextHosts.Add(updated);
            }
            var next = alias == null ? repositories.Where(r => r.HostId != previous!.Id).ToArray() : repositories;
            await Task.Run(() => store.Save(next, nextHosts.ToArray()));
            if (previous != null)
                foreach (var repo in repositories.Where(r => r.HostId == previous.Id))
                    trees.Remove(repo);
            hosts = nextHosts.ToArray();
            repositories = next;
            Clear(new(updated));
            ChangeMessage = "Select or add a repository";
            Status = updated == null ? "Host registration removed · Files unchanged" : "SSH alias saved · Not connected";
        }
        catch (Exception e) { ShowError(e); }
        finally { saving = false; Rebuild(); }
    }

    public async Task RegisterAsync(string path)
    {
        if (!CanEdit) return;
        var host = Selected?.Host;
        CancelRead();
        var token = current.Token;
        Clear(new(host));
        Status = ChangeMessage = $"Checking repository on {HostName}…";
        CanCancel = true;
        Notify();
        try
        {
            var repo = await Service(host).RegisterAsync(path, token);
            token.ThrowIfCancellationRequested();
            if (Registrations.Contains(repositories, repo))
                throw new InvalidOperationException("This repository is already registered.");
            Repository[] next = [.. repositories, repo];
            CanCancel = false;
            saving = true;
            Notify();
            await Task.Run(() => store.Save(next, hosts));
            repositories = next;
            saving = false;
            Rebuild();
            await SelectAsync(new(host, repo));
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        catch (Exception e)
        {
            saving = CanCancel = false;
            Status = ChangeMessage = $"Registration failed on {HostName}";
            ShowError(e);
        }
    }

    public async Task RemoveAsync()
    {
        if (!CanEdit || Selected?.Repository == null) return;
        saving = true;
        var repo = Selected.Repository;
        Cancel();
        Notify();
        try
        {
            var next = repositories.Where(r => r != repo).ToArray();
            await Task.Run(() => store.Save(next, hosts));
            repositories = next;
            trees.Remove(repo);
            Clear(new(Selected.Host));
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
        Summary = location?.Repository == null ? "Select or add a repository" : "Status not loaded";
        Files = [];
        Lines = [];
        DiffTitle = "Diff";
        DiffMessage = "Select a change to view its diff";
    }

    public async Task SelectAsync(Location location)
    {
        if (!CanEdit || !Locations.Contains(location)) return;
        CancelRead();
        var token = current.Token;
        Clear(location);
        if (location.Repository == null)
        {
            Status = ChangeMessage = "Select or add a repository";
            Notify();
            return;
        }
        var git = Service(location.Host);
        CanCancel = true;
        Status = ChangeMessage = "Loading worktrees…";
        Notify();
        try
        {
            var repo = location.Repository;
            var list = await git.WorktreesAsync(repo, token);
            token.ThrowIfCancellationRequested();
            trees[repo] = list;
            var tree = list.Find(t => git.PathComparer.Equals(t.Path, location.Path));
            Selected = new(location.Host, repo, tree);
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
            Status = $"{HostName}   ·   {count}   ·   Refreshed {DateTime.Now:T}";
        }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            Status = ChangeMessage = $"Status unavailable on {HostName}";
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
        if (saving || Selected?.Tree == null || Selected.Repository == null || row.Change == null || !Files.Contains(row)) return;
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
            var patch = await Service(target.Host).DiffAsync(target.Repository, target.Path, row.Change, token);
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
