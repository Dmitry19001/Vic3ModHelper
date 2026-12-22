using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform.Storage;

namespace WaylandProbe;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        for (int index = 1; index <= 30; index++)
        {
            TrackList.Children.Add(new TextBlock { Text = $"Track {index:D2} — 3:00" });
        }

        Opened += (_, _) => Report($"Window opened at {RenderScaling:P0} scale.");
    }

    private void Report(string message)
    {
        Status.Text = message;
        Console.WriteLine(message);
    }

    private async void OpenFiles_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select audio, images or a project",
                AllowMultiple = true
            });

            Report(files.Count == 0 ? "Open canceled." : $"Opened {files.Count} file(s): {files[0].Path}");
        }
        catch (Exception exception)
        {
            Report($"Open failed: {exception.Message}");
        }
    }

    private async void ChooseFolder_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select an export directory"
            });

            Report(folders.Count == 0 ? "Folder selection canceled." : $"Folder: {folders[0].Path}");
        }
        catch (Exception exception)
        {
            Report($"Folder selection failed: {exception.Message}");
        }
    }

    private async void SaveFile_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Choose a project path",
                SuggestedFileName = "test-project.json"
            });

            Report(file is null ? "Save canceled." : $"Save destination: {file.Path}");
        }
        catch (Exception exception)
        {
            Report($"Save failed: {exception.Message}");
        }
    }

    private async void ShowDialog_Click(object? sender, RoutedEventArgs e)
    {
        await ShowConfirmationAsync();
        Report("Modal dialog closed.");
    }

    private Task<bool> ShowConfirmationAsync(bool autoClose = false)
    {
        var confirmButton = new Button { Content = "OK", HorizontalAlignment = HorizontalAlignment.Right };
        var dialog = new Window
        {
            Title = "Confirmation",
            Width = 340,
            Height = 150,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = "The owner-modal window is open." },
                    confirmButton
                }
            }
        };

        confirmButton.Click += (_, _) => dialog.Close(true);

        if (autoClose)
        {
            dialog.Opened += async (_, _) =>
            {
                await Task.Delay(300);
                dialog.Close(true);
            };
        }

        return dialog.ShowDialog<bool>(this);
    }

    public async Task<int> RunSmokeTestAsync()
    {
        try
        {
            await Task.Delay(500);

            AlbumTitle.Text = "Native Wayland — Музыка";
            if (AlbumTitle.Text != "Native Wayland — Музыка" || CoverPreview.Source is null)
            {
                throw new InvalidOperationException("Text or image failed to initialize.");
            }

            TrackScroll.Offset = new Vector(0, TrackScroll.Extent.Height);
            if (TrackScroll.Offset.Y <= 0)
            {
                throw new InvalidOperationException("The track list did not scroll.");
            }

            if (!await ShowConfirmationAsync(autoClose: true))
            {
                throw new InvalidOperationException("Modal confirmation failed.");
            }

            Report($"Smoke test passed (scale={RenderScaling:P0}, open={StorageProvider.CanOpen}, save={StorageProvider.CanSave}, folders={StorageProvider.CanPickFolder}).");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return 1;
        }
    }
}
