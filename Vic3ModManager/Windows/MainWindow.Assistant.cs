using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Vic3ModManager.Assistant;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class MainWindow
{
    private sealed record AssistantUndo(Mod Before, string After, string Summary);
    private AssistantUndo? assistantUndo;

    private void ToggleAssistant(object? sender, RoutedEventArgs e)
    {
        if (Assistant.IsVisible) CloseAssistant();
        else
        {
            Assistant.Open();
            LayoutAssistant();
        }
    }

    private void HideAssistant(object? sender, PointerPressedEventArgs e)
    {
        if (!busy) CloseAssistant();
        e.Handled = true;
    }

    internal void CloseAssistant()
    {
        if (busy) return;
        Assistant.HidePanel();
        LayoutAssistant();
    }

    private void LayoutAssistant()
    {
        bool dock = Assistant.IsVisible && Bounds.Width >= MinWidth + Assistant.Width;
        MainChrome.Margin = new Thickness(0, 0, dock ? Assistant.Width : 0, 0);
        ChatShade.IsVisible = Assistant.IsVisible && !dock;
    }

    internal async Task WithAssistantAsync(Func<ProjectSelection, Task> action)
    {
        if (busy || Settings.IsVisible || ModManager.CurrentMod == null || home.IsCreating ||
            home.HasPendingChanges || musicManager.HasPendingTitle)
            throw new InvalidOperationException(Tr("AiPending"));
        busy = true;
        MainChrome.IsEnabled = false;
        try
        {
            await action(new(currentPage, musicManager.SelectedAlbum?.Id, musicManager.SelectedTrack?.Id));
        }
        finally
        {
            busy = false;
            MainChrome.IsEnabled = true;
            UpdateSaveButton();
        }
    }

    private async Task<bool> ReviewAsync(string title, string summary, string confirm) =>
        await CustomMessageBox.ShowAsync(this, title, summary, new DialogOption(confirm, DialogChoice.Confirm),
            new DialogOption(Tr("Cancel"), DialogChoice.Cancel, true)) == DialogChoice.Confirm;

    internal async Task<bool> PublishAsync(ProjectCommands batch, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Mod project = ModManager.CurrentMod ?? throw new InvalidOperationException(Tr("NoActiveProject"));
        batch.CheckCurrent(project);
        if (batch.Request == "project_export")
        {
            Navigate("Export");
            if (!await ReviewAsync(Tr("Export"), Tr("AiExport", exportPage.Destination), Tr("Export"))) return false;
            token.ThrowIfCancellationRequested();
            await exportPage.StartExportAsync(token);
            return exportPage.LastResult != null;
        }
        if (batch.Request == "project_undo")
        {
            if (assistantUndo is not { } undo || ProjectCommands.Fingerprint(project) != undo.After)
                throw new InvalidOperationException(Tr("AiStale"));
            if (!await ReviewAsync(Tr("AiUndo"), undo.Summary, Tr("AiUndo"))) return false;
            token.ThrowIfCancellationRequested();
            batch.CheckCurrent(project);
            ShowAssistantChanges(project, undo.Before, null);
            modelDirty = savedSnapshot == null || ProjectCommands.Fingerprint(savedSnapshot) != ProjectCommands.Fingerprint(project);
            UpdateSaveButton();
            Report(Tr("AiUndone"));
            return true;
        }
        if (batch.Changes.Count == 0) return true;
        string summary = string.Join("\n\n", batch.Changes);
        if ((batch.Mode != AssistantMode.Automatic || batch.RequiresReview) &&
            !await ReviewAsync(Tr("AiReview", batch.Changes.Count), summary, Tr("AiApply"))) return false;
        token.ThrowIfCancellationRequested();
        await Task.Run(() => batch.CheckMeasurementsAsync(token), token);
        token.ThrowIfCancellationRequested();
        batch.CheckCurrent(project);
        Mod before = ProjectStore.Copy(project);
        ShowAssistantChanges(project, batch.Draft, batch.FocusAlbum);
        assistantUndo = new(before, ProjectCommands.Fingerprint(project), summary);
        Assistant.UpdateUndo(true);
        return true;
    }

    private void ShowAssistantChanges(Mod project, Mod source, string? focus)
    {
        // Keep the open project identity and its saved snapshot for Save / Discard.
        string? selected = focus ?? musicManager.SelectedAlbum?.Id;
        project.MusicAlbums = source.MusicAlbums;
        project.LocalizationLanguages = source.LocalizationLanguages;
        project.AdditionalLocalizationEntries = source.AdditionalLocalizationEntries;
        musicManager.LoadProject(project);
        if (project.MusicAlbums.FirstOrDefault(a => a.Id == selected) is { } album) musicManager.ShowAlbum(album);
        localizationManager.LoadProject(null);
        Navigate(focus != null ? "Music Manager" : currentPage);
        MarkProjectChanged(Tr("AiChanged"));
    }
}
