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

public sealed class MainWindowViewModel(Registrations? settings = null) : INotifyPropertyChanged
{
    private SshHost[] hosts = [];
    private static GitService Service(SshHost? host) =>
        new(host == null ? new LocalGit() : new SshGit(host));
    private readonly Registrations store = settings ?? new Registrations(System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RemoteGit", "repositories.json"));
    private Repository[] repositories = [];
    private readonly Dictionary<Repository, List<Worktree>> trees = [];
    private CancellationTokenSource current = new();
    private bool saving;
    private bool loaded;
    private bool refreshing;
    private bool paused;
    private sealed record Snapshot(Repository Repository, Worktree Tree, GitStatus State, DateTimeOffset ReadAt);
    private const int CacheLimit = 8;
    private readonly List<Snapshot> recent = [];
    private Snapshot? snapshot;

    public FileRow? SelectedFile { get; private set; }
    public bool AutoRefresh { get; private set; }
    public bool CanPreview => CanEdit && !refreshing && !paused;
    public string PreviewHeading => SelectedFile != null && CanCancel ? $"{DiffTitle} · Refreshing…" : DiffTitle;
    public bool CanChangeRefresh => CanEdit && !CanCancel;

    public async Task SetAutoRefreshAsync(bool enabled)
    {
        if (!CanChangeRefresh || enabled == AutoRefresh) return;
        saving = true;
        Notify();
        try
        {
            await Task.Run(() => store.Save(repositories, hosts, enabled));
            AutoRefresh = enabled;
        }
        catch (Exception e) { ShowError(e); }
        finally { saving = false; Notify(); }
    }

    public Task RefreshIfIdleAsync(bool periodic)
    {
        if (!CanRefresh || CanCancel || Selected?.Tree == null || paused || (periodic && !AutoRefresh))
            return Task.CompletedTask;
        return SelectAsync(Selected);
    }

    private void Forget(Repository repo)
    {
        trees.Remove(repo);
        recent.RemoveAll(entry => entry.Repository == repo);
    }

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
    private string DiffTitle { get; set; } = "Diff";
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
        if (refreshing) StopRefresh("Read cancelled");
        else if (SelectedFile != null)
        {
            ResetPreview();
            DiffMessage = "Read cancelled";
        }
        else Status = ChangeMessage = "Read cancelled";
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
            (repositories, hosts, AutoRefresh) = await Task.Run(store.LoadWorkspace);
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
            await Task.Run(() => store.Save(next, nextHosts.ToArray(), AutoRefresh));
            if (previous != null)
                foreach (var repo in repositories.Where(r => r.HostId == previous.Id))
                    Forget(repo);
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
            await Task.Run(() => store.Save(next, hosts, AutoRefresh));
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
            await Task.Run(() => store.Save(next, hosts, AutoRefresh));
            repositories = next;
            Forget(repo);
            Clear(new(Selected.Host));
            ChangeMessage = "No worktree selected";
            Status = "Registration removed · Files unchanged";
        }
        catch (Exception e) { ShowError(e); }
        finally { saving = false; Rebuild(); }
    }

    private void Clear(Location? location)
    {
        refreshing = paused = false;
        snapshot = null;
        Selected = location;
        workspace = location?.Tree == null ? WorkspaceState.Empty : new(location.Path);
        Error = null;
        Summary = location?.Repository == null ? "Select or add a repository" : "Status not loaded";
        Files = [];
        ResetPreview();
    }

    private void ResetPreview()
    {
        SelectedFile = null;
        Lines = [];
        DiffTitle = "Diff";
        DiffMessage = "Select a change to view its diff";
    }

    private void Progress(string message)
    {
        Status = snapshot == null ? message : $"Stale · Last read {snapshot.ReadAt:G} · {message}";
        ChangeMessage = Files.Count == 0 ? Status : "";
    }

    private void StopRefresh(string message)
    {
        refreshing = false;
        paused = true;
        Progress(message);
        ResetPreview();
        DiffMessage = "Refresh to retry";
    }

    private void Display(Snapshot entry)
    {
        var state = entry.State;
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
        if (!Files.SequenceEqual(rows)) Files = rows;
        ChangeMessage = state.IsClean ? "Working tree clean" : rows.Count == 0 ? "Status incomplete" : "";
        Error = state.Warning.Length > 0 ? state.Warning : null;
        workspace = new(entry.Tree.Path, state.Count);
        string count = state.Warning.Length > 0 ? "Status incomplete" : $"{workspace.ChangeCount} changed files";
        Status = $"{HostName}   ·   {count}   ·   Refreshed {entry.ReadAt:G}";
    }

    public async Task SelectAsync(Location location)
    {
        if (!CanEdit || !Locations.Contains(location)) return;
        CancelRead();
        var token = current.Token;
        // Keep the list and its scroll position when refreshing the same worktree.
        var sameTree = snapshot != null && location.Repository == snapshot.Repository &&
            location.Path == snapshot.Tree.Path;
        var previous = sameTree ? SelectedFile?.Change : null;
        if (!sameTree) Clear(location);
        else
        {
            paused = false;
            Error = null;
        }
        if (location.Repository == null)
        {
            Status = ChangeMessage = "Select or add a repository";
            Notify();
            return;
        }
        var git = Service(location.Host);
        refreshing = CanCancel = true;
        snapshot = recent.Find(entry => entry.Repository == location.Repository &&
            git.PathComparer.Equals(entry.Tree.Path, location.Path));
        if (!sameTree && snapshot != null) Display(snapshot);
        bool reloadingDiff = false;
        Progress("Loading worktrees…");
        Notify();
        try
        {
            var repo = location.Repository;
            var list = await git.WorktreesAsync(repo, token);
            token.ThrowIfCancellationRequested();
            bool changed = !trees.TryGetValue(repo, out var old) || !old.SequenceEqual(list);
            trees[repo] = list;
            var tree = list.Find(t => git.PathComparer.Equals(t.Path, location.Path));
            // A path can outlive its checkout. Invalidate both visible and background
            // snapshots before publishing new branch / HEAD / availability metadata.
            recent.RemoveAll(entry => entry.Repository == repo && !list.Contains(entry.Tree));
            if (tree == null)
            {
                // A removed linked worktree must not show its files under the anchor.
                Clear(new(location.Host, repo));
                Rebuild();
                throw new IOException("Worktree no longer listed. Select another worktree.");
            }
            Selected = new(location.Host, repo, tree);
            workspace = new(tree.Path);
            if (snapshot != null && snapshot.Tree != tree)
            {
                snapshot = null;
                Summary = "Status not loaded";
                Files = [];
                ResetPreview();
                Progress("Loading worktrees…");
            }
            if (changed) Rebuild();
            token.ThrowIfCancellationRequested();
            if (tree.Prunable || tree.Bare)
                throw new IOException(tree.Bare ? "Bare repositories are unsupported." : "Worktree is unavailable.");
            Progress("Reading changes…");
            Notify();
            var state = await git.StatusAsync(repo, tree.Path, token);
            token.ThrowIfCancellationRequested();
            snapshot = new(repo, tree, state, DateTimeOffset.Now);
            recent.RemoveAll(entry => entry.Repository == repo && git.PathComparer.Equals(entry.Tree.Path, tree.Path));
            recent.Insert(0, snapshot);
            if (recent.Count > CacheLimit) recent.RemoveAt(recent.Count - 1);
            Display(snapshot);
            if (previous != null && Files.Find(row => row.Change?.Kind == previous.Kind &&
                row.Change.Path == previous.Path) is { } match)
            {
                reloadingDiff = true;
                await ReadPreviewAsync(match, token);
            }
            else ResetPreview();
        }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            StopRefresh(reloadingDiff
                ? $"Diff unavailable on {HostName}" : $"Status unavailable on {HostName}");
            Error = e.Message;
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        finally
        {
            if (!token.IsCancellationRequested) { refreshing = CanCancel = false; Notify(); }
        }
    }

    public async Task PreviewAsync(FileRow row)
    {
        if (!CanPreview || Selected?.Tree == null || Selected.Repository == null || row.Change == null || !Files.Contains(row)) return;
        CancelRead();
        var token = current.Token;
        CanCancel = true;
        try { await ReadPreviewAsync(row, token); }
        catch (Exception e) when (!token.IsCancellationRequested)
        {
            ResetPreview();
            DiffMessage = "Diff unavailable";
            Error = e.Message;
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        finally
        {
            if (!token.IsCancellationRequested) { CanCancel = false; Notify(); }
        }
    }

    // A diff reloaded as part of a refresh shares its cancellation and retry policy.
    private async Task ReadPreviewAsync(FileRow row, CancellationToken token)
    {
        var target = Selected!;
        var change = row.Change!;
        bool sameFile = SelectedFile == row;
        SelectedFile = row;
        Error = snapshot?.State.Warning is { Length: > 0 } warning ? warning : null;
        if (!sameFile) Lines = [];
        DiffTitle = $"{change.Kind} · {change.Path}";
        DiffMessage = Lines.Count == 0 ? "Reading diff…" : "";
        Notify();
        var patch = await Service(target.Host).DiffAsync(target.Repository!, target.Path, change, token);
        var lines = await Task.Run(() => DiffLine.Parse(patch), token);
        token.ThrowIfCancellationRequested();
        if (!Lines.SequenceEqual(lines)) Lines = lines;
        DiffMessage = "";
    }
}
