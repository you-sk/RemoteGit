using System.Text.Json;
using RemoteGit.Desktop;
using Xunit;

namespace RemoteGit.Core.Tests;

public sealed class RefreshTests : IDisposable
{
    private readonly DirectoryInfo temp = Directory.CreateTempSubdirectory();
    private string Root => Path.Combine(temp.FullName, "repo");
    private string Settings => Path.Combine(temp.FullName, "settings.json");
    private MainWindowViewModel NewModel() => new(new Registrations(Settings));

    public void Dispose()
    {
        if (OperatingSystem.IsWindows())
            foreach (string file in Directory.EnumerateFiles(temp.FullName, "*", SearchOption.AllDirectories))
                File.SetAttributes(file, FileAttributes.Normal);
        temp.Delete(true);
    }

    private async Task Git(params string[] args)
    {
        var result = await new LocalGit().RunAsync(Root, args, default);
        Assert.True(result.ExitCode == 0, result.Error);
    }

    private async Task<MainWindowViewModel> OpenAsync()
    {
        Directory.CreateDirectory(Root);
        await Git("init", "-b", "main");
        var model = NewModel();
        await model.LoadAsync();
        await model.RegisterAsync(Root);
        Assert.Equal("Working tree clean", model.ChangeMessage);
        return model;
    }

    [Fact]
    public async Task ActivationRefreshesDiffAndDropsRemovedFiles()
    {
        var model = await OpenAsync();
        var file = Path.Combine(Root, "example.txt");
        File.WriteAllText(file, "before\n");
        await model.RefreshIfIdleAsync(periodic: true);
        Assert.Empty(model.Files);
        await model.RefreshIfIdleAsync(periodic: false);
        await model.PreviewAsync(Assert.Single(model.Files, row => row.IsFile));
        Assert.Contains(model.Lines, line => line.Text == "+before");
        File.WriteAllText(file, "after\n");
        await model.SetAutoRefreshAsync(true);
        await model.RefreshIfIdleAsync(periodic: true);
        Assert.Contains(model.Lines, line => line.Text == "+after");
        File.Delete(file);
        await model.RefreshIfIdleAsync(periodic: true);
        Assert.Null(model.SelectedFile);
        Assert.Empty(model.Lines);
        Assert.Equal("Working tree clean", model.ChangeMessage);
    }

    [Fact]
    public async Task FailedRefreshPausesUntilManualRetryAndRemovalDropsCache()
    {
        var model = await OpenAsync();
        await model.SetAutoRefreshAsync(true);
        var moved = Root + "-moved";
        Directory.Move(Root, moved);
        await model.RefreshIfIdleAsync(periodic: true);
        Assert.True(model.HasError);
        Assert.Contains("Stale", model.Status);
        Assert.DoesNotContain("clean", model.ChangeMessage);
        Assert.False(model.CanPreview);
        Directory.Move(moved, Root);
        await model.RefreshIfIdleAsync(periodic: true);
        Assert.True(model.HasError);
        await model.SelectAsync(model.Selected!);
        Assert.False(model.HasError);
        Assert.True(model.CanPreview);
        await model.RemoveAsync();
        Assert.True(Directory.Exists(Root));
        Assert.True(new Registrations(Settings).LoadWorkspace().AutoRefresh);
        Assert.Empty(model.Files);
        Assert.Null(model.Selected!.Repository);
    }

    [Fact]
    public async Task ExternalWorktreeChangesDoNotMixSnapshots()
    {
        var model = await OpenAsync();
        await Git("-c", "user.name=Fixture", "-c", "user.email=test@example.invalid",
            "commit", "--allow-empty", "-m", "base");
        var linked = Path.Combine(temp.FullName, "linked");
        await Git("worktree", "add", "-b", "topic", linked);
        File.WriteAllText(Path.Combine(Root, "main-only"), "content");
        await model.RefreshIfIdleAsync(periodic: false);
        Assert.Contains(model.Files, row => row.Title == "main-only");
        await model.SelectAsync(Assert.Single(model.Locations, l => l.Tree is { Main: false }));
        Assert.Empty(model.Files);
        Assert.Contains("topic", model.Summary);
        await Git("worktree", "remove", linked);
        await model.RefreshIfIdleAsync(periodic: false);
        Assert.True(model.HasError);
        Assert.Empty(model.Files);
        Assert.Null(model.Selected!.Tree);
        Assert.DoesNotContain(model.Locations, l => l.Tree is { Main: false });
        await model.SelectAsync(Assert.Single(model.Locations, l => l.Tree is { Main: true }));
        Assert.Contains(model.Files, row => row.Title == "main-only");
    }

    [Fact]
    public async Task CancelledSelectionRetainsOnlyItsOwnStaleStatus()
    {
        var model = await OpenAsync();
        File.WriteAllText(Path.Combine(Root, "cached"), "one");
        await model.SelectAsync(model.Selected!);
        var tree = model.Selected!;
        await model.SelectAsync(model.Locations.First(l => l.IsHost));
        Assert.Empty(model.Files);

        // Cancel as soon as the cached snapshot is shown, before Git responds.
        bool cancelled = false;
        model.PropertyChanged += (_, _) =>
        {
            if (!cancelled && model.CanCancel)
            {
                cancelled = true;
                model.Cancel();
            }
        };
        await model.SelectAsync(tree);
        Assert.True(cancelled);
        Assert.Contains("Stale", model.Status);
        Assert.Contains("cancelled", model.Status);
        Assert.Contains(model.Files, row => row.Title == "cached");
        Assert.False(model.CanPreview);
        await model.SelectAsync(model.Locations.First(l => l.IsHost));
        Assert.Empty(model.Files);
        Assert.False(model.CanCancel);
    }

    [Fact]
    public async Task CheckoutInvalidatesOldBranchBeforeStatusCompletes()
    {
        var model = await OpenAsync();
        await Git("-c", "user.name=Fixture", "-c", "user.email=test@example.invalid",
            "commit", "--allow-empty", "-m", "base");
        File.WriteAllText(Path.Combine(Root, "cached"), "main");
        await model.SelectAsync(model.Selected!);
        Assert.Contains(model.Files, row => row.Title == "cached");
        await Git("switch", "-c", "other");
        model.PropertyChanged += (_, _) =>
        {
            if (model.CanCancel && model.Status.Contains("Reading changes")) model.Cancel();
        };
        await model.RefreshIfIdleAsync(periodic: false);
        Assert.Equal("other", model.Selected!.Tree!.Branch);
        Assert.Contains("cancelled", model.Status);
        Assert.DoesNotContain("main", model.Summary);
        Assert.Empty(model.Files);
    }

    [Fact]
    public async Task PrunableWorktreeDropsItsCurrentSnapshot()
    {
        var model = await OpenAsync();
        await Git("-c", "user.name=Fixture", "-c", "user.email=test@example.invalid",
            "commit", "--allow-empty", "-m", "base");
        var linked = Path.Combine(temp.FullName, "linked");
        await Git("worktree", "add", "-b", "topic", linked);
        File.WriteAllText(Path.Combine(linked, "cached"), "value");
        await model.RefreshIfIdleAsync(periodic: false);
        await model.SelectAsync(Assert.Single(model.Locations, l => l.Tree is { Main: false }));
        Assert.Contains(model.Files, row => row.Title == "cached");
        Directory.Move(linked, linked + "-moved");
        await model.RefreshIfIdleAsync(periodic: false);
        Assert.True(model.Selected!.Tree!.Prunable);
        Assert.True(model.HasError);
        Assert.Empty(model.Files);
        Assert.DoesNotContain("topic", model.Summary);
    }

    [Fact]
    public async Task CancellingDiffDuringRefreshStopsAutomaticReads()
    {
        var model = await OpenAsync();
        await model.SetAutoRefreshAsync(true);
        var file = Path.Combine(Root, "example.txt");
        File.WriteAllText(file, "before");
        await model.RefreshIfIdleAsync(periodic: true);
        await model.PreviewAsync(Assert.Single(model.Files, row => row.IsFile));
        // Detect the diff reload after a successful status read.
        bool cancelled = false;
        model.PropertyChanged += (_, _) =>
        {
            if (!cancelled && model.CanCancel && model.SelectedFile != null && model.Status.Contains("Refreshed"))
            {
                cancelled = true;
                model.Cancel();
            }
        };
        await model.RefreshIfIdleAsync(periodic: true);
        Assert.True(cancelled);
        Assert.Empty(model.Lines);
        File.Delete(file);
        await model.RefreshIfIdleAsync(periodic: true);
        Assert.Contains("cancelled", model.Status);
        Assert.Contains(model.Files, row => row.IsFile);
        await model.SelectAsync(model.Selected!);
        Assert.Equal("Working tree clean", model.ChangeMessage);
    }

    [Fact]
    public async Task FailedDiffReloadClearsPreviewAndPausesUntilRetry()
    {
        var model = await OpenAsync();
        var file = Path.Combine(Root, "example.txt");
        File.WriteAllText(file, "before");
        await model.RefreshIfIdleAsync(periodic: false);
        await model.PreviewAsync(Assert.Single(model.Files, row => row.IsFile));
        Assert.NotEmpty(model.Lines);
        File.WriteAllBytes(file, [0xff, 0x0a]);
        await model.RefreshIfIdleAsync(periodic: false);
        Assert.True(model.HasError);
        Assert.Contains("Diff unavailable", model.Status);
        Assert.Empty(model.Lines);
        File.Delete(file);
        await model.RefreshIfIdleAsync(periodic: false);
        Assert.True(model.HasError);
        await model.SelectAsync(model.Selected!);
        Assert.False(model.HasError);
        Assert.Equal("Working tree clean", model.ChangeMessage);
    }

    [Fact]
    public async Task OldSettingsDefaultOffAndStartupNeverPollsHosts()
    {
        var host = new SshHost(Guid.NewGuid(), "fixture");
        var repo = new Repository("/sample", "/sample/.git", host.Id);
        File.WriteAllText(Settings, JsonSerializer.Serialize(new { Version = 2, Hosts = new[] { host }, Repositories = new[] { repo } }));
        var model = NewModel();
        await model.LoadAsync();
        Assert.False(model.AutoRefresh);
        await model.SetAutoRefreshAsync(true);
        var restarted = NewModel();
        await restarted.LoadAsync();
        Assert.True(restarted.AutoRefresh);
        Assert.Null(restarted.Selected);
        await restarted.SelectAsync(Assert.Single(restarted.Locations, l => l.Host == host && l.IsHost));
        await restarted.RefreshIfIdleAsync(periodic: true);
        Assert.False(restarted.HasError);
        Assert.Null(restarted.Selected!.Repository);
        await restarted.SetAutoRefreshAsync(false);
        Assert.False(new Registrations(Settings).LoadWorkspace().AutoRefresh);
    }
}
