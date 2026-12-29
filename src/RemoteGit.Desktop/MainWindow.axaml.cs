using Avalonia.Controls;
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
        Closed += (_, _) => Model.Cancel();
    }

    private async void Add(object? sender, RoutedEventArgs args)
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Add local repository" });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path)
                await Model.RegisterAsync(path);
        }
        catch (Exception e) { Model.ShowError(e); }
    }

    private async void Remove(object? sender, RoutedEventArgs args) => await Model.RemoveAsync();
    private void Cancel(object? sender, RoutedEventArgs args) => Model.Cancel();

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
