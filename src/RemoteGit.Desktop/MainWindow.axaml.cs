using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.Media;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace RemoteGit.Desktop;

public partial class MainWindow : Window
{
    private MainWindowViewModel Model => (MainWindowViewModel)DataContext!;

    public MainWindow()
    {
        InitializeComponent();
        Opened += async (_, _) => await Model.LoadAsync();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        timer.Tick += async (_, _) =>
        {
            if (IsActive) await Model.RefreshIfIdleAsync(periodic: true);
        };
        Activated += async (_, _) =>
        {
            timer.Start();
            await Model.RefreshIfIdleAsync(periodic: false);
        };
        Deactivated += (_, _) => timer.Stop();
        Closed += (_, _) =>
        {
            timer.Stop();
            Model.Cancel();
        };
    }

    private async Task<string?> Prompt(string title, string description, string action, string? initial = "")
    {
        var input = new TextBox { Text = initial, IsVisible = initial != null };
        var accept = new Button { Content = action, IsDefault = true };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        var dialog = new Window
        {
            Title = title, Width = 460, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(20), Spacing = 16,
                Children =
                {
                    new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap },
                    input,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
                        HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, accept } }
                }
            }
        };
        accept.Click += (_, _) => dialog.Close(input.Text ?? "");
        cancel.Click += (_, _) => dialog.Close();
        dialog.Opened += (_, _) => { if (initial == null) cancel.Focus(); else input.Focus(); };
        return await dialog.ShowDialog<string?>(this);
    }

    private async void AddHost(object? sender, RoutedEventArgs args)
    {
        var alias = await Prompt("Add SSH host", "Enter an existing OpenSSH config alias. Set up key authentication and verify the host key in your terminal first.", "Add");
        if (alias != null) await Model.SaveHostAsync(null, alias);
    }

    private async void EditHost(object? sender, RoutedEventArgs args)
    {
        if (Model.Selected?.Host is not { } host) return;
        var alias = await Prompt("Edit SSH alias", "Use another alias for the same host. Registered repository paths will be kept.", "Save", host.Alias);
        if (alias != null) await Model.SaveHostAsync(host, alias);
    }

    private async void RemoveHost(object? sender, RoutedEventArgs args)
    {
        if (Model.Selected?.Host is not { } host) return;
        var answer = await Prompt("Remove SSH host", $"Forget {host.Alias} and all its repository registrations? Remote files and SSH configuration will be kept.", "Remove", null);
        if (answer != null) await Model.SaveHostAsync(host, null);
    }

    private async void Add(object? sender, RoutedEventArgs args)
    {
        try
        {
            if (Model.Selected?.Host is { } host)
            {
                var remote = await Prompt($"Add repository · {host.Alias}", "Enter the absolute POSIX path of a trusted working directory on this host.", "Connect");
                if (remote != null) await Model.RegisterAsync(remote);
                return;
            }
            var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Add local repository" });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path)
                await Model.RegisterAsync(path);
        }
        catch (Exception e) { Model.ShowError(e); }
    }

    private async void Remove(object? sender, RoutedEventArgs args) => await Model.RemoveAsync();
    private void Cancel(object? sender, RoutedEventArgs args) => Model.Cancel();

    private async void ChangeAutoRefresh(object? sender, RoutedEventArgs args)
    {
        if (sender is CheckBox toggle) await Model.SetAutoRefreshAsync(toggle.IsChecked == true);
    }

    private async void Refresh(object? sender, RoutedEventArgs args)
    {
        if (Model.Selected is { } location) await Model.SelectAsync(location);
    }

    private async void SelectLocation(object? sender, SelectionChangedEventArgs args)
    {
        if (!Model.UpdatingView && sender is ListBox { SelectedItem: Location location } && location != Model.Selected)
            await Model.SelectAsync(location);
    }

    private async void SelectFile(object? sender, SelectionChangedEventArgs args)
    {
        if (!Model.UpdatingView && sender is ListBox { SelectedItem: FileRow row }) await Model.PreviewAsync(row);
    }
}
