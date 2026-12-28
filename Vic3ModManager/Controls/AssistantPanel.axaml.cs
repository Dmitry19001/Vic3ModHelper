using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Vic3ModManager.Assistant;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class AssistantPanel : UserControl
{
    private MainWindow owner = null!;
    private AppConfig config = null!;
    private Conversation conversation = new();
    private string? conversationPath;
    private readonly List<ApprovedFile> files = [];
    private CancellationTokenSource? active;
    private string? executable;
    private string CliSetting => Path.Combine(Path.GetDirectoryName(owner.Projects.DirectoryPath)!, "codex-path.txt");
    private bool loginRequired;
    private bool connected;
    private AssistantMode Mode => (AssistantMode)ModePicker.SelectedIndex;

    public AssistantPanel() => InitializeComponent();

    internal void Attach(MainWindow window, AppConfig preferences)
    {
        owner = window;
        config = preferences;
        RefreshLanguage();
    }

    internal void RefreshLanguage()
    {
        ModeChanged(null, null);
        ConnectButton.Content = Tr(loginRequired ? "AiLogin" : connected ? "AiReconnect" : "AiConnect");
        SetupButton.Content = Tr(Setup.IsVisible ? "AiBack" : "Settings");
        McpButton.Content = Tr(bridge == null ? "AiMcpStart" : "AiMcpStop");
        if (IsVisible) { RefreshFiles(); RefreshProject(); }
    }

    internal void RefreshProject()
    {
        if (ModManager.CurrentMod is not { } project) return;
        ProjectTitle.Text = project.Name;
        ProjectCounts.Text = Tr("MusicCounts", project.MusicAlbums.Count, project.MusicAlbums.Sum(a => a.Songs.Count));
    }

    internal void Open()
    {
        if (ModManager.CurrentMod is not { } project) return;
        try
        {
            RefreshProject();
            conversationPath = Conversation.Location(owner.Projects, project.Name);
            conversation = Conversation.Load(conversationPath);
            Instructions.Text = conversation.Instructions;
            ShowSetup(false);
            RenderHistory();
            Detect(null, null);
            IsVisible = true;
            RefreshLanguage();
            Message.Focus();
        }
        catch (Exception e) { owner.Report(Tr("AiChatError") + " " + e.Message); }
    }

    internal void ResetProject()
    {
        Shutdown();
        conversationPath = null;
        conversation = new();
        Message.Text = Instructions.Text = "";
        Bubbles.Children.Clear();
        ModePicker.SelectedIndex = 1;
        UpdateUndo(false);
        IsVisible = false;
    }

    internal void Shutdown()
    {
        active?.Cancel();
        StopBridge();
        files.Clear();
    }

    internal void HidePanel()
    {
        Shutdown();
        IsVisible = false;
    }

    internal void UpdateUndo(bool enabled) => UndoButton.IsEnabled = enabled;

    private void ClosePanel(object? sender, RoutedEventArgs e) => owner.CloseAssistant();

    private void ModeChanged(object? sender, SelectionChangedEventArgs? e)
    {
        if (ModeHint == null || ModePicker == null) return;
        ModeHint.Text = Tr(Mode switch { AssistantMode.Ask => "AiAskHint", AssistantMode.Automatic => "AiAutoHint", _ => "AiAssistHint" });
    }

    private void ShowSetup(bool show)
    {
        Setup.IsVisible = show;
        Transcript.IsVisible = Composer.IsVisible = !show;
        SetupButton.Content = Tr(show ? "AiBack" : "Settings");
    }

    private void ToggleSetup(object? sender, RoutedEventArgs e)
    {
        if (Setup.IsVisible) Instructions.Text = conversation.Instructions;
        ShowSetup(!Setup.IsVisible);
    }

    private void SaveSetup(object? sender, RoutedEventArgs e)
    {
        conversation.Instructions = Instructions.Text ?? "";
        if (Persist()) ShowSetup(false);
    }

    private bool Persist()
    {
        try
        {
            if (conversationPath == null) return false;
            conversation.Save(conversationPath);
            return true;
        }
        catch (Exception e) { SetStatus(Tr("AiChatError") + " " + e.Message); return false; }
    }

    private async void ClearConversation(object? sender, RoutedEventArgs e)
    {
        if (await CustomMessageBox.ShowAsync(owner, Tr("AiClear"), Tr("AiClearConfirm"),
            new DialogOption(Tr("AiClear"), DialogChoice.Confirm), new DialogOption(Tr("Cancel"), DialogChoice.Cancel, true))
            != DialogChoice.Confirm) return;
        conversation.Messages.Clear();
        Persist();
        RenderHistory();
    }

    private void SetStatus(string text)
    {
        Status.Text = text;
        ToolTip.SetTip(Status, text);
    }

    private void Detect(object? sender, RoutedEventArgs? e)
    {
        try
        {
            if (sender != null)
            {
                executable = null;
                if (File.Exists(CliSetting)) File.Delete(CliSetting);
            }
            else if (executable == null && File.Exists(CliSetting)) executable = File.ReadAllText(CliSetting);
            executable = CodexClient.Find(executable);
        }
        catch (Exception ex) { executable = null; SetStatus(ex.Message); return; }
        connected = loginRequired = false;
        CliPath.Text = executable ?? Tr("AiUnavailable");
        SetStatus(Tr(executable == null ? "AiUnavailable" : "AiDetected"));
        RefreshLanguage();
    }

    private async void PickCli(object? sender, RoutedEventArgs e)
    {
        try
        {
            var selected = await owner.StorageProvider.OpenFilePickerAsync(new() { Title = "Codex CLI" });
            if (selected.Count == 0) return;
            using var file = selected[0];
            string local = file.TryGetLocalPath() ?? throw new IOException(Tr("AiUnavailable"));
            executable = CodexClient.Find(local) ?? throw new IOException(Tr("AiUnavailable"));
            File.WriteAllText(CliSetting, executable);
            Detect(null, null);
        }
        catch (Exception ex) { SetStatus(ex.Message); }
    }

    private async void PickFiles(object? sender, RoutedEventArgs e)
    {
        try
        {
            bool cover = sender is MenuItem { Tag: "cover" };
            var selected = await owner.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = Tr(cover ? "CoverFiles" : "MediaFiles"), AllowMultiple = true,
                FileTypeFilter = cover ? [MusicManager.CoverFiles] : [MusicManager.AudioFiles, FilePickerFileTypes.All]
            });
            try { AddFiles(selected.Select(f => f.TryGetLocalPath() ?? throw new IOException(Tr("AiFileChanged")))); }
            finally { foreach (var file in selected) file.Dispose(); }
        }
        catch (Exception ex) { SetStatus(ex.Message); }
        finally { RefreshFiles(); }
    }

    private void AddFiles(IEnumerable<string> paths)
    {
        var existing = files.Select(f => f.Path).ToHashSet(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var additions = paths.Where(existing.Add).Take(101).Select(ApprovedFile.Select).ToArray();
        if (files.Count + additions.Length > 100) throw new InvalidOperationException(Tr("AiBatchLimit"));
        files.AddRange(additions);
    }

    private async void PickFolder(object? sender, RoutedEventArgs e)
    {
        try
        {
            var selected = await owner.StorageProvider.OpenFolderPickerAsync(new() { Title = Tr("AiFolder") });
            if (selected.Count == 0) return;
            using var folder = selected[0];
            string path = folder.TryGetLocalPath() ?? throw new IOException(Tr("AiFileChanged"));
            var extensions = MusicManager.AudioFiles.Patterns!.Concat(MusicManager.CoverFiles.Patterns!)
                .Select(p => p[1..]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var current = conversation;
            var media = await Task.Run(() => Directory.EnumerateFiles(path, "*", new EnumerationOptions
            {
                RecurseSubdirectories = false, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint
            }).Where(f => extensions.Contains(Path.GetExtension(f))).Take(101).Order(StringComparer.Ordinal).ToArray());
            if (!IsVisible || conversation != current || active != null) return;
            if (media.Length == 0) { SetStatus(Tr("AiNoFiles")); return; }
            AddFiles(media);
            RefreshFiles();
        }
        catch (Exception ex) { SetStatus(ex.Message); }
    }

    private void ClearFiles(object? sender, RoutedEventArgs e)
    {
        files.Clear();
        RefreshFiles();
    }

    private void RefreshFiles()
    {
        Attachments.IsVisible = files.Count > 0;
        string names = string.Join(", ", files.Select(f => Path.GetFileName(f.Path)));
        FileSummary.Text = $"{files.Count} · {names}";
        ToolTip.SetTip(FileSummary, names);
    }

    private SelectableTextBlock Bubble(string role, string text)
    {
        Welcome.IsVisible = false;
        var body = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 14 };
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock
        {
            Text = role == "user" ? Tr("AiYou") : role == "assistant" ? "Codex" : "Vic3ModHelper",
            FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Brush.Parse(role == "user" ? "#E9CCA0" : "#B1D7CA")
        });
        stack.Children.Add(body);
        Bubbles.Children.Add(new Border
        {
            Child = stack, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9),
            Background = Brush.Parse(role == "user" ? "#3C3934" : "#2D3032")
        });
        ScrollToEnd();
        return body;
    }

    private void ScrollToEnd() => Dispatcher.UIThread.Post(Transcript.ScrollToEnd, DispatcherPriority.Background);

    private void RenderHistory()
    {
        Bubbles.Children.Clear();
        Welcome.IsVisible = conversation.Messages.Count == 0;
        foreach (var line in conversation.Messages) Bubble(line.Role, line.Text);
    }

    private void UseExample(object? sender, RoutedEventArgs e)
    {
        Message.Text = Tr("AiExample");
        Message.Focus();
    }

    private void MessageKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.Control) return;
        e.Handled = true;
        Send(sender, e);
    }

    private void SetRunning(bool running)
    {
        if (running) ShowSetup(false);
        ModePicker.IsEnabled = bridge == null;
        Options.IsEnabled = CloseButton.IsEnabled = ClearFilesButton.IsEnabled = !running;
        Message.IsEnabled = SetupButton.IsEnabled = ConnectButton.IsEnabled = !running;
        Progress.IsVisible = running;
        SendButton.Content = Tr(running ? "Stop" : "AiSend");
        RefreshLanguage();
    }

    private async Task RunAsync(Func<ProjectSelection, CancellationToken, Task> action, CancellationToken external = default)
    {
        if (active != null) return;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(external);
        request.CancelAfter(TimeSpan.FromMinutes(20));
        active = request;
        SetRunning(true);
        try
        {
            await owner.WithAssistantAsync(selection => action(selection, request.Token));
        }
        catch (OperationCanceledException) { SetStatus(Tr("AiCanceled")); }
        catch (Exception ex) { SetStatus(ex.Message); }
        finally
        {
            active = null;
            SetRunning(false);
        }
    }

    private async void Connect(object? sender, RoutedEventArgs e)
    {
        if (active != null) return;
        if (executable == null) { ShowSetup(true); return; }
        bool signIn = loginRequired;
        var mode = Mode;
        await RunAsync(async (_, token) =>
        {
            SetStatus(Tr(signIn ? "AiSigningIn" : "AiConnecting"));
            connected = await Task.Run(() => CodexClient.RunAsync(executable, async client =>
            {
                await client.StartIsolatedAsync(mode, token);
                if (await client.SignedInAsync(token)) return true;
                if (!signIn) return false;
                await client.LoginAsync(uri => Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }), token);
                return await client.SignedInAsync(token);
            }, token), token);
            loginRequired = !connected;
            SetStatus(Tr(connected ? "AiConnected" : "AiLoginNeeded"));
        });
    }

    private ProjectCommands BeginBatch(ProjectSelection selection, AssistantMode mode)
    {
        var request = active;
        var batch = new ProjectCommands(ModManager.CurrentMod!, mode, config, files, selection);
        batch.Progress += message => Dispatcher.UIThread.Post(() =>
        {
            if (active == request) SetStatus(message);
        });
        return batch;
    }

    private async Task<bool> FinishAsync(ProjectCommands batch, CancellationToken token)
    {
        bool ok = await owner.PublishAsync(batch, token);
        if (batch.Request == null && batch.Changes.Count == 0)
        {
            SetStatus(batch.ErrorDetail ?? Tr("Ready"));
            return ok;
        }
        string outcome = Tr(!ok ? "AiDeclined" : batch.Request == "project_export" ? "ExportComplete" :
            batch.Request == "project_undo" ? "AiUndone" : "AiApplied");
        if (ok && batch.Changes.Count > 0) outcome += "\n" + string.Join("\n", batch.Changes);
        conversation.Add("app", outcome);
        Bubble("app", outcome);
        SetStatus(outcome.Split('\n')[0]);
        Persist();
        return ok;
    }

    private async void Undo(object? sender, RoutedEventArgs e)
    {
        if (active != null) return;
        await RunAsync(async (selection, token) =>
        {
            var batch = BeginBatch(selection, AssistantMode.Assist);
            await batch.ExecuteAsync("project_undo", new(), token);
            await FinishAsync(batch, token);
        });
    }

    private async void Send(object? sender, RoutedEventArgs e)
    {
        if (active != null) { active.Cancel(); return; }
        if (executable == null) { ShowSetup(true); return; }
        string message = Message.Text?.Trim() ?? "";
        if (message.Length == 0) { Message.Focus(); return; }
        bool completed = false;
        await RunAsync(async (selection, token) =>
        {
            var batch = BeginBatch(selection, Mode);
            string prompt = await Task.Run(() => conversation.Prompt(batch, message), token);
            SetStatus(Tr("AiConnecting"));
            SelectableTextBlock? response = null;
            string? reply = await Task.Run(() => CodexClient.RunAsync(executable, async client =>
            {
                if (!await client.SignedInAsync(token)) return null;
                Dispatcher.UIThread.Post(() =>
                {
                    if (token.IsCancellationRequested) return;
                    Message.Text = "";
                    Bubble("user", message);
                    SetStatus(Tr("AiWorking"));
                });
                return await client.ChatAsync(batch, prompt, part => Dispatcher.UIThread.Post(() =>
                {
                    if (token.IsCancellationRequested) return;
                    response ??= Bubble("assistant", "");
                    response.Text += part;
                    ScrollToEnd();
                }), status => Dispatcher.UIThread.Post(() => { if (!token.IsCancellationRequested) SetStatus(status); }), token);
            }, token), token);
            token.ThrowIfCancellationRequested();
            loginRequired = reply == null;
            connected = !loginRequired;
            if (reply == null) { SetStatus(Tr("AiLoginNeeded")); return; }
            conversation.Add("user", message);
            if (reply.Length > 0) conversation.Add("assistant", reply);
            await FinishAsync(batch, token);
            completed = true;
            Persist();
        });
        if (!completed && string.IsNullOrEmpty(Message.Text))
        {
            Message.Text = message;
            RenderHistory();
        }
    }
}
