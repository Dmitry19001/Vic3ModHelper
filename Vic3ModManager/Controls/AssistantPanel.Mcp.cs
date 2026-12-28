using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vic3ModManager.Assistant;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class AssistantPanel
{
    private CancellationTokenSource? bridge;

    private void StopBridge()
    {
        bridge?.Cancel();
        bridge = null;
        McpCommand.IsVisible = false;
        McpCommand.Text = "";
        McpButton.Content = Tr("AiMcpStart");
        ModePicker.IsEnabled = true;
    }

    private async void ToggleBridge(object? sender, RoutedEventArgs e)
    {
        if (bridge != null) { StopBridge(); SetStatus(Tr("Ready")); return; }
        if (await CustomMessageBox.ShowAsync(owner, "MCP", Tr("AiMcpConfirm", ProjectTitle.Text),
            new DialogOption(Tr("AiMcpStart"), DialogChoice.Confirm), new DialogOption(Tr("Cancel"), DialogChoice.Cancel, true))
            != DialogChoice.Confirm) return;
        using var session = new CancellationTokenSource();
        bridge = session;
        var mode = Mode == AssistantMode.Ask ? AssistantMode.Ask : AssistantMode.Assist;
        var server = new McpBridge(mode, (name, args, token) =>
            Dispatcher.UIThread.InvokeAsync(() => ExternalCallAsync(mode, name, args, token)));
        string app = Environment.GetEnvironmentVariable("APPIMAGE") ?? Environment.ProcessPath!;
        string path = OperatingSystem.IsWindows() ? "'" + app.Replace("'", "''") + "'" : "'" + app.Replace("'", "'\\''") + "'";
        McpCommand.Text = $"codex mcp add vic3 -- {path} --mcp {server.Session}";
        McpCommand.IsVisible = true;
        ModePicker.IsEnabled = false;
        McpButton.Content = Tr("AiMcpStop");
        SetStatus(Tr("AiMcpRunning"));
        try { await Task.Run(() => server.ListenAsync(session.Token)); }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { }
        catch (Exception ex) { if (bridge == session) SetStatus(ex.Message); }
        finally { if (bridge == session) StopBridge(); }
    }

    private async Task<ToolResult> ExternalCallAsync(AssistantMode mode, string name, JsonObject input, CancellationToken token)
    {
        var failure = new ToolResult(false, Tr("AiToolError"));
        if (token.IsCancellationRequested || active != null || !IsVisible || bridge == null) return failure;
        ToolResult result = failure;
        await RunAsync(async (selection, cancel) =>
        {
            cancel.ThrowIfCancellationRequested();
            string? revision = input["revision"]?.ToString();
            input.Remove("revision");
            var tool = AssistantTools.Check(name, input, mode);
            if (tool.ChangesProject && revision != ProjectCommands.Fingerprint(ModManager.CurrentMod!))
            {
                result = new(false, Tr("AiStale"));
                return;
            }
            SetStatus($"MCP · {name}");
            var batch = BeginBatch(selection, mode);
            var call = await Task.Run(() => batch.ExecuteAsync(name, input, cancel), cancel);
            if (!call.Success) { SetStatus(batch.ErrorDetail ?? call.Text); return; }
            if (!await FinishAsync(batch, cancel)) { result = new(false, Tr("AiDeclined")); return; }
            result = new(true, JsonSerializer.Serialize(new
            {
                revision = ProjectCommands.Fingerprint(ModManager.CurrentMod!),
                result = JsonNode.Parse(call.Text), applied = tool.ChangesProject
            }, ProjectCommands.Json));
        }, token);
        return result;
    }
}
