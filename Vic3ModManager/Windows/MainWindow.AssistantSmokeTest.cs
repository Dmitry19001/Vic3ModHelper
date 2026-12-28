using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Vic3ModManager.Assistant;
using Vic3ModManager.Windows;

namespace Vic3ModManager;

public partial class MainWindow
{
    private async Task TestAssistantAsync()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        T Find<T>(string name) where T : Control => Assistant.FindControl<T>(name)!;
        Click(AssistantButton);
        await Task.Delay(150);
        Check(Assistant.IsVisible && Find<ComboBox>("ModePicker").SelectedIndex == 1, "Assistant defaults to review mode");
        CaptureLanguagePreview(Assistant);
        Click(Find<Button>("SetupButton"));
        Find<TextBox>("Instructions").Text = "Use Finnish";
        Click(Find<Button>("SaveInstructionsButton"));
        Click(Find<Button>("CloseButton"));
        Click(AssistantButton);
        Check(Find<TextBox>("Instructions").Text == "Use Finnish", "Reload project instructions");
        Click(Find<Button>("SetupButton"));
        Click(Find<Button>("McpButton"));
        await CompleteDialogAsync(DialogChoice.Confirm);
        for (int i = 0; i < 50 && !Find<TextBox>("McpCommand").IsVisible; i++) await Task.Delay(20);
        string session = Find<TextBox>("McpCommand").Text!.Split(' ').Last();
        Check(Guid.TryParseExact(session, "N", out _), "Explicit MCP session grant");

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var relay = Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { "--mcp", session }
        })!;
        int id = 0;
        async Task<JsonNode> Request(string method, object args)
        {
            string json = JsonSerializer.Serialize(new { jsonrpc = "2.0", id = ++id, method, @params = args });
            await relay.StandardInput.WriteLineAsync(json);
            string line = await relay.StandardOutput.ReadLineAsync(timeout.Token) ?? throw new IOException("MCP exited");
            var reply = JsonNode.Parse(line)!;
            return reply["result"] ?? throw new InvalidDataException(line);
        }
        try
        {
            var init = await Request("initialize", new { protocolVersion = "2025-06-18" });
            Check(init["serverInfo"]!["name"]!.ToString() == "vic3-mod-helper", "Packaged MCP stdio handshake");
            var catalog = await Request("tools/list", new { });
            Check(catalog["tools"]!.AsArray().Count == AssistantTools.Available(AssistantMode.Assist).Count(), "Shared tool catalog");
            var result = await Request("tools/call", new { name = "project_get_context" });
            var context = JsonNode.Parse(result["content"]![0]!["text"]!.ToString())!;
            string revision = context["revision"]!.ToString();
            Check(context["result"]!["name"]!.ToString() == ModManager.CurrentMod!.Name, "MCP sees the active temporary project");
            var edit = new { name = "album_create", arguments = new { title = "MCP album", revision } };
            var declined = Request("tools/call", edit);
            await CompleteDialogAsync(DialogChoice.Cancel);
            Check((await declined)["isError"]!.GetValue<bool>() && !HasUnsavedChanges, "Declining a proposed edit preserves the project");
            var approved = Request("tools/call", edit);
            await CompleteDialogAsync(DialogChoice.Confirm);
            Check(!(await approved)["isError"]!.GetValue<bool>() && HasUnsavedChanges &&
                musicManager.SelectedAlbum?.Id == "MCP_album" && Projects.Load("Smoke_Test_Renamed").MusicAlbums.Count == 0,
                "Approved changes appear in the editor without saving");
            Check((await Request("tools/call", edit))["isError"]!.GetValue<bool>(), "Stale external revision rejected");
            Click(Find<Button>("UndoButton"));
            await CompleteDialogAsync(DialogChoice.Confirm);
            Check(!HasUnsavedChanges && ModManager.CurrentMod.MusicAlbums.Count == 0, "Undo assistant edit restores saved state");
        }
        finally
        {
            CloseAssistant();
            relay.StandardInput.Close();
            if (!relay.WaitForExit(3000)) relay.Kill(true);
        }

        // Test a multi-tool turn as one unit, including an unsaved manual change.
        Mod project = ModManager.CurrentMod!;
        var manual = Essentials.MusicAlbumEditor.CreateAlbum(project, "Manual");
        MarkProjectChanged("Manual edit");
        var batch = new ProjectCommands(project, AssistantMode.Automatic, config, [], new("Music Manager", manual.Id, null));
        await batch.ExecuteAsync("album_create", new() { ["title"] = "Automatic" }, default);
        await batch.ExecuteAsync("localization_add_language", new() { ["language"] = "Finnish" }, default);
        Check(await PublishAsync(batch, default) && project.MusicAlbums.Count == 2, "Automatic additions are applied as one batch");
        var undo = new ProjectCommands(project, AssistantMode.Assist, config, [], new("Music Manager", null, null));
        await undo.ExecuteAsync("project_undo", new(), default);
        var undoResult = PublishAsync(undo, default);
        await CompleteDialogAsync(DialogChoice.Confirm);
        Check(await undoResult && project.MusicAlbums.Single().Id == "Manual" && HasUnsavedChanges &&
            !project.LocalizationLanguages.Contains("Finnish"), "Batch undo preserves earlier manual edits");
        DiscardProjectChanges();
        Navigate("Home");
    }
}
