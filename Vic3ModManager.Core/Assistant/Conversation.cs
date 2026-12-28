using System.Text;
using System.Text.Json;
using Vic3ModManager.Essentials;

namespace Vic3ModManager.Assistant;

public sealed record ChatLine(string Role, string Text);

/// <summary>Local sidecar. Never write chat, file grants or credentials into the exported project.</summary>
public sealed class Conversation
{
    public string Instructions { get; set; } = "";
    public List<ChatLine> Messages { get; set; } = [];

    public void Add(string role, string text)
    {
        Messages.Add(new(role, text[..Math.Min(text.Length, 32000)]));
        if (Messages.Count > 80) Messages.RemoveRange(0, Messages.Count - 80);
    }

    public static string Location(ProjectStore store, string name) =>
        Path.Combine(Path.GetDirectoryName(store.DirectoryPath)!, "Conversations", Path.GetFileName(store.GetPath(name)));

    // A project rename keeps the conversation. Replacing a project must never reuse the previous chat.
    public static void MoveProject(ProjectStore store, string? previousName, string name)
    {
        string? previous = previousName == null ? null : Location(store, previousName);
        string current = Location(store, name);
        if (string.Equals(previous, current, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) return;
        if (File.Exists(current)) File.Move(current, current + $".archived-{Guid.NewGuid():N}");
        if (previous != null && File.Exists(previous)) File.Move(previous, current);
    }

    public static Conversation Load(string path)
    {
        if (!File.Exists(path)) return new();
        var chat = JsonSerializer.Deserialize<Conversation>(File.ReadAllText(path));
        if (chat?.Instructions == null || chat.Messages == null || chat.Messages.Any(line => line?.Text == null))
            throw new InvalidDataException(Tr("AiChatError"));
        return chat;
    }

    public void Save(string path) => AtomicFile.WriteAllText(path, JsonSerializer.Serialize(this), new UTF8Encoding(false));

    public string Prompt(ProjectCommands commands, string message)
    {
        var recent = new List<ChatLine>();
        int budget = 16000;
        foreach (var line in Messages.AsEnumerable().Reverse().Take(16))
        {
            if (line.Text.Length > budget) break;
            recent.Insert(0, line);
            budget -= line.Text.Length;
        }
        var context = new { interfaceLanguage = UiText.Language, project = commands.Context(), preferences = Instructions,
            history = recent, userRequest = message };
        var json = JsonSerializer.Serialize(context, ProjectCommands.Json);
        return json.Length > 160000 ? throw new InvalidDataException(Tr("AiBatchLimit")) : json;
    }
}
