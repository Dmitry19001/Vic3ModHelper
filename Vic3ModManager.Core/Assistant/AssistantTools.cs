using System.Text.Json.Nodes;

namespace Vic3ModManager.Assistant;

public enum AssistantMode { Ask, Assist, Automatic }

public sealed record AssistantTool(string Name, string Description, JsonObject InputSchema, bool ChangesProject);

/// <summary>One allowlist for the embedded app-server, MCP and the command handler.</summary>
public static class AssistantTools
{
    private static JsonObject Text() => new() { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = 512 };
    private static JsonObject Number(int low, int high) => new() { ["type"] = "number", ["minimum"] = low, ["maximum"] = high };
    private static JsonObject ListOf(JsonObject item) => new()
    {
        ["type"] = "array", ["items"] = item, ["minItems"] = 1, ["maxItems"] = 100
    };

    private static JsonObject Fields(params (string Name, JsonObject Type)[] fields)
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var (name, type) in fields)
        {
            properties[name.TrimEnd('?')] = type;
            if (!name.EndsWith('?')) required.Add(name);
        }
        return new() { ["type"] = "object", ["properties"] = properties, ["required"] = required, ["additionalProperties"] = false };
    }

    private static readonly AssistantTool[] Catalog =
    [
        new("project_get_context", "Read project summary, selection, approved file IDs and a page of albums, track IDs and localizations. Offset counts rows in each list.",
            Fields(("offset?", new() { ["type"] = "integer", ["minimum"] = 0, ["maximum"] = 1000000 })), false),
        new("project_validate", "Check export structure, local files and translations without writing the mod.", Fields(), false),
        new("audio_analyze", "Measure original and planned Ogg locally. Supply track IDs or approved file IDs, up to 100.",
            Fields(("ids", ListOf(Text()))), false),
        new("audio_match_album", "Suggest per-track gains for one album using the reference album's median rendered LUFS or an explicit target. Aim for at most -1 dBTP. Does not edit.",
            Fields(("album", Text()), ("reference?", Text()), ("targetLufs?", Number(-60, -1))), false),
        new("album_create", "Add an album and return the generated album ID and title key.", Fields(("title", Text())), true),
        new("tracks_import", "Import approved audio/video file IDs in order. Returns track IDs and localization keys.",
            Fields(("album", Text()), ("files", ListOf(Text()))), true),
        new("cover_set", "Assign an approved image file ID to an album.", Fields(("album", Text()), ("file", Text())), true),
        new("localization_add_language", "Add a game language by name such as Finnish.", Fields(("language", Text())), true),
        new("localization_update", "Set album or track title translations by key in existing languages.",
            Fields(("entries", ListOf(Fields(("key", Text()), ("language", Text()), ("text", Text()))))), true),
        new("audio_apply_tuning", "Set total gain in dB and Vorbis quality per converted track. Affects all references to the same output. Preserves copied Vorbis.",
            Fields(("tracks", ListOf(Fields(("id", Text()), ("quality", Number(-1, 10)), ("gainDb", Number(-12, 0)))))), true),
        new("project_export", "Request a separately confirmed export using the open project's Export page. Use alone after edits are applied.", Fields(), true),
        new("project_undo", "Request confirmation to undo the last applied assistant batch. Use alone.", Fields(), true)
    ];

    public static IEnumerable<AssistantTool> Available(AssistantMode mode) =>
        Catalog.Where(tool => !tool.ChangesProject || mode is AssistantMode.Assist or AssistantMode.Automatic);

    public static AssistantTool Check(string name, JsonObject input, AssistantMode mode)
    {
        var tool = Available(mode).SingleOrDefault(t => t.Name == name);
        if (tool is null || !Matches(input, tool.InputSchema)) throw new InvalidDataException(Tr("AiInvalidTool"));
        return tool;
    }

    // Validate the same schema the client saw before resolving any user files or changing the draft.
    private static bool Matches(JsonNode? value, JsonNode schema)
    {
        switch (schema["type"]!.GetValue<string>())
        {
            case "object":
                return value is JsonObject obj &&
                    schema["required"]!.AsArray().All(k => obj.ContainsKey(k!.GetValue<string>())) &&
                    obj.All(kv => schema["properties"]![kv.Key] is { } field && Matches(kv.Value, field));
            case "array":
                return value is JsonArray array && array.Count >= schema["minItems"]!.GetValue<int>() &&
                    array.Count <= schema["maxItems"]!.GetValue<int>() && array.All(item => Matches(item, schema["items"]!));
            case "string":
                return value is JsonValue s && s.TryGetValue<string>(out string? text) &&
                    !string.IsNullOrWhiteSpace(text) && text.Length <= schema["maxLength"]!.GetValue<int>() && !text.Any(char.IsControl);
            case "integer":
            case "number":
                return value?.GetValueKind() == System.Text.Json.JsonValueKind.Number &&
                    decimal.TryParse(value.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n) &&
                    n >= schema["minimum"]!.GetValue<int>() && n <= schema["maximum"]!.GetValue<int>() &&
                    (schema["type"]!.GetValue<string>() != "integer" || int.TryParse(value.ToJsonString(), out _));
            default: return false;
        }
    }
}
