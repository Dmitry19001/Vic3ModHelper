using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Vic3ModManager.Assistant;
using Vic3ModManager.Audio;
using Vic3ModManager.Essentials;
using Xunit;

namespace Vic3ModManager.Tests;

public class AssistantTests
{
    private static ProjectCommands New(Mod? project = null, AssistantMode mode = AssistantMode.Assist, params ApprovedFile[] files)
        => new(project ?? new("Test project", "Test", "1.0"), mode,
            new AppConfig { FfmpegDirectory = MediaConversionTests.FfmpegDirectory ?? "" }, files, new("Music Manager", null, null));

    private static Task<ToolResult> Call(ProjectCommands commands, string name, object? args = null) =>
        commands.ExecuteAsync(name, JsonSerializer.SerializeToNode(args ?? new { })!.AsObject(), default);

    [Fact]
    public async Task AskCannotEditAndMalformedCommandsCannotEscapeTheCatalog()
    {
        var ask = New(mode: AssistantMode.Ask);
        Assert.Equal(4, AssistantTools.Available(AssistantMode.Ask).Count());
        foreach (var tool in AssistantTools.Available(AssistantMode.Assist).Where(t => t.ChangesProject))
            Assert.False((await Call(ask, tool.Name, new { title = "New" })).Success);
        var batch = New();
        Assert.False((await Call(batch, "shell", new { command = "test" })).Success);
        Assert.False((await Call(batch, "album_create", new { title = "test", path = "/" })).Success);
        Assert.False((await Call(batch, "album_create", new { title = "a\nb" })).Success);
        Assert.False((await Call(batch, "project_export", new { destination = "." })).Success);
        Assert.Empty(batch.Draft.MusicAlbums);
        Assert.Null(batch.Request);
        Assert.Empty(batch.Changes);
    }

    [Fact]
    public async Task UserSelectedMediaAndTranslationsAreStagedAndValidatedWithoutExposingPaths()
    {
        var project = new Mod("Radio", "Test", "1.0") { SourceModDirectory = Path.GetTempPath() };
        var audio = ApprovedFile.Select(TemporaryDirectory.TestAudioPath);
        var cover = ApprovedFile.Select(MediaConversionTests.Fixture("cover.png"));
        var batch = New(project, AssistantMode.Assist, audio, cover);
        Assert.True((await Call(batch, "album_create", new { title = "New music" })).Success);
        string album = Assert.Single(batch.Draft.MusicAlbums).Id;
        Assert.False((await Call(batch, "tracks_import", new { album, files = new[] { audio.Path } })).Success);
        Assert.True((await Call(batch, "tracks_import", new { album, files = new[] { audio.Id } })).Success);
        Assert.True((await Call(batch, "cover_set", new { album, file = cover.Id })).Success);
        Assert.True((await Call(batch, "localization_add_language", new { language = "Russian" })).Success);
        string key = batch.Draft.MusicAlbums[0].Songs[0].Title!.Key;
        Assert.True((await Call(batch, "localization_update", new { entries = new[] { new { key, language = "Russian", text = "Тишина" } } })).Success);
        Assert.Equal("Тишина", batch.Draft.MusicAlbums[0].Songs[0].Title!.ToStringByLanguage("Russian"));
        Assert.True((await Call(batch, "project_validate")).Success, batch.ErrorDetail);
        var context = (await Call(batch, "project_get_context")).Text;
        Assert.Contains("silence.ogg", context);
        Assert.DoesNotContain("Fixtures", context);
        Assert.DoesNotContain("sourceModDirectory", context);
        Assert.Equal(cover.Path, batch.Draft.MusicAlbums[0].CoverImagePath);
        Assert.False((await Call(batch, "audio_apply_tuning", new { tracks = new[] { new { id = key, quality = 9, gainDb = -10.5 } } })).Success);
        Assert.Null(batch.Draft.MusicAlbums[0].Songs[0].Tuning);
        Assert.False((await Call(batch, "project_export")).Success);
        Assert.Empty(project.MusicAlbums);
        batch.CheckCurrent(project);
        project.Description = "Manual edit";
        Assert.Throws<InvalidOperationException>(() => batch.CheckCurrent(project));
    }

    [Fact]
    public async Task FailedMultiCellEditRollsBackAndReplacementsRequireReview()
    {
        var batch = New(mode: AssistantMode.Automatic);
        await Call(batch, "album_create", new { title = "First" });
        Assert.False(batch.RequiresReview);
        var first = new { key = "First", language = "English", text = "Replaced" };
        Assert.False((await Call(batch, "localization_update", new { entries = new[] { first, new { key = "absent", first.language, first.text } } })).Success);
        Assert.Equal("First", batch.Draft.MusicAlbums[0].Title.ToStringByLanguage("English"));
        Assert.Single(batch.Changes);
        var overwrite = New(batch.Draft, AssistantMode.Automatic);
        Assert.True((await Call(overwrite, "localization_update", new { entries = new[] { first } })).Success);
        Assert.True(overwrite.RequiresReview);
    }

    [Fact]
    public async Task ChangedFilesAndCancellationDoNotPublishChanges()
    {
        using var temp = new TemporaryDirectory();
        var audio = ApprovedFile.Select(temp.CopyAudio("approved.ogg"));
        var project = new Mod("Test", "", "1");
        var batch = New(project, AssistantMode.Assist, audio);
        await Call(batch, "album_create", new { title = "Album" });
        await Call(batch, "tracks_import", new { album = "Album", files = new[] { audio.Id } });
        File.AppendAllText(audio.Path, "changed");
        Assert.Throws<IOException>(() => batch.CheckCurrent(project));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => batch.ExecuteAsync("project_validate", new(), new(true)));
        Assert.Empty(project.MusicAlbums);
    }

    [Fact]
    public void GainUsesTheExistingPlanAndCeilingAndPreservesCopiedAudio()
    {
        var plan = new AudioPlan(9, -2, true);
        Assert.Equal(-10.5m, ProjectCommands.MatchGain(plan, -8.1, -2, -16.6));
        Assert.Equal(-3.5m, ProjectCommands.MatchGain(plan, -20, 0.1, -16.6));
        Assert.Equal(-12m, ProjectCommands.MatchGain(plan, -1, 0, -20));
        Assert.Equal(0m, ProjectCommands.MatchGain(plan, -25, -13, -16.6));
        Assert.Null(ProjectCommands.MatchGain(plan, double.NegativeInfinity, -4, -16.6));
        Assert.Null(ProjectCommands.MatchGain(plan with { Convert = false }, -14, -2, -16.6));
    }

    [FfmpegFact]
    public async Task FlacCanBeMeasuredMatchedTunedAndRecheckedWithoutChangingSource()
    {
        using var temp = new TemporaryDirectory();
        byte[] source = File.ReadAllBytes(MediaConversionTests.Fixture("tone.flac"));
        var audio = ApprovedFile.Select(temp.WriteBytes("sample.flac", source));
        var batch = New(null, AssistantMode.Assist, audio);
        var measured = await Call(batch, "audio_analyze", new { ids = new[] { audio.Id } });
        Assert.True(measured.Success, batch.ErrorDetail);
        Assert.Contains("flac", measured.Text);
        Assert.DoesNotContain(temp.Root, measured.Text);
        await Call(batch, "album_create", new { title = "Album" });
        await Call(batch, "tracks_import", new { album = "Album", files = new[] { audio.Id } });
        var match = await Call(batch, "audio_match_album", new { album = "Album", reference = "Album" });
        Assert.True(match.Success, batch.ErrorDetail);
        Assert.Contains("suggestedGainDb", match.Text);
        var tracks = new[] { new { id = "sample", quality = 9, gainDb = -10.5 } };
        Assert.True((await Call(batch, "audio_apply_tuning", new { tracks })).Success, batch.ErrorDetail);
        Assert.Equal(new TrackTuning(9, -10.5m), batch.Draft.MusicAlbums[0].Songs[0].Tuning);
        var output = await Call(batch, "audio_analyze", new { ids = new[] { "sample" } });
        Assert.True(output.Success, batch.ErrorDetail);
        Assert.Contains("-10.5", output.Text);
        Assert.Equal(source, File.ReadAllBytes(audio.Path));
        await batch.CheckMeasurementsAsync(default);
        File.AppendAllText(audio.Path, "changed");
        File.SetLastWriteTimeUtc(audio.Path, audio.Modified);
        await Assert.ThrowsAsync<IOException>(() => batch.CheckMeasurementsAsync(default));
    }

    [Fact]
    public void ConversationsAreBoundedAndSeparateFromTheProject()
    {
        using var temp = new TemporaryDirectory();
        var store = new ProjectStore(temp.GetPath("Mods"));
        string path = Conversation.Location(store, "One");
        var conversation = new Conversation { Instructions = "Use Finnish" };
        for (int i = 0; i < 100; i++) conversation.Add("user", $"message {i}");
        conversation.Save(path);
        var chat = Conversation.Load(path);
        Assert.Equal(80, chat.Messages.Count);
        Assert.Contains("Use Finnish", chat.Prompt(New(), "Prepare album"));
        Assert.DoesNotContain("message 20", chat.Prompt(New(), "Prepare album"));
        Assert.Empty(Conversation.Load(Conversation.Location(store, "Two")).Messages);
        Assert.Empty(store.GetAvailableMods());
        Conversation.MoveProject(store, "One", "Renamed");
        Assert.Empty(Conversation.Load(path).Messages);
        Assert.Equal("Use Finnish", Conversation.Load(Conversation.Location(store, "Renamed")).Instructions);
        Conversation.MoveProject(store, null, "Renamed");
        Assert.Empty(Conversation.Load(Conversation.Location(store, "Renamed")).Messages);
    }

    [Fact]
    public async Task LoginOpensOnlyTheExpectedSecureProviderAndNeverStoresTheResponse()
    {
        const string input = """
            {"id":1,"result":{"loginId":"abc","authUrl":"https://auth.openai.com/authorize"}}
            {"method":"account/login/completed","params":{"loginId":"unrelated","success":false}}
            {"method":"account/login/completed","params":{"loginId":"abc","success":true}}
            """;
        var writer = new StringWriter();
        var client = new CodexProtocol(new StringReader(input), writer);
        Uri? opened = null;
        await client.LoginAsync(uri => opened = uri, default);
        Assert.Equal("auth.openai.com", opened?.Host);
        Assert.DoesNotContain("authorize", writer.ToString());
        var invalid = new CodexProtocol(new StringReader(input.Replace("auth.openai.com", "localhost")), writer);
        await Assert.ThrowsAsync<InvalidDataException>(() => invalid.LoginAsync(_ => Assert.Fail(), default));
    }

    [Fact]
    public async Task ProtocolRequiresPositiveIsolationBeforeSendingAnyProjectData()
    {
        const string input = """{"id":1,"result":{"thread":{"id":"t","ephemeral":true,"environments":[]}}}""";
        var writer = new StringWriter();
        var client = new CodexProtocol(new StringReader(input), writer);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ChatAsync(New(), "do not send", _ => { }, _ => { }, default));
        Assert.DoesNotContain("do not send", writer.ToString());
        Assert.DoesNotContain("turn/start", writer.ToString());
    }

    [Fact]
    public async Task ProtocolStreamsOnlyItsOwnTurnAndRejectsOtherRequests()
    {
        const string input = """
            {"id":1,"result":{}}
            {"id":2,"result":{"account":{"type":"chatgpt"}}}
            {"id":3,"result":{"isolatedDynamicTools":true,"thread":{"id":"t","ephemeral":true,"environments":[]}}}
            {"id":4,"result":{"turn":{"id":"a"}}}
            {"method":"item/agentMessage/delta","params":{"threadId":"t","turnId":"x","itemId":"1","delta":"bad"}}
            {"id":90,"method":"item/commandExecution/requestApproval","params":{}}
            {"id":91,"method":"item/tool/call","params":{"threadId":"x","turnId":"a","tool":"album_create","arguments":{"title":"Bad"}}}
            {"id":92,"method":"item/tool/call","params":{"threadId":"t","turnId":"a","tool":"album_create","arguments":{"title":"Test"}}}
            {"method":"item/agentMessage/delta","params":{"threadId":"t","turnId":"a","itemId":"1","delta":"All "}}
            {"method":"item/agentMessage/delta","params":{"threadId":"t","turnId":"a","itemId":"1","delta":"done"}}
            {"method":"item/completed","params":{"threadId":"t","turnId":"a","item":{"type":"agentMessage","id":"1","text":"All done"}}}
            {"method":"turn/completed","params":{"threadId":"t","turn":{"id":"a","status":"completed"}}}
            """;
        var writer = new StringWriter();
        var client = new CodexProtocol(new StringReader(input), writer);
        await client.InitializeAsync(default);
        Assert.True(await client.SignedInAsync(default));
        var batch = New();
        var stream = new StringBuilder();
        Assert.Equal("All done", await client.ChatAsync(batch, "test", s => stream.Append(s), _ => { }, default));
        Assert.Equal("All done", stream.ToString());
        Assert.Equal("Test", Assert.Single(batch.Draft.MusicAlbums).Id);
        Assert.Equal(2, writer.ToString().Split("-32601").Length - 1);
        Assert.Contains("inputText", writer.ToString());
    }

    [LinuxFact]
    public async Task CancelTerminatesAnUnresponsiveCodexProcess()
    {
        if (!OperatingSystem.IsLinux()) return;
        using var temp = new TemporaryDirectory();
        var path = temp.GetPath("test cli");
        File.WriteAllText(path, "#!/bin/sh\nprintf '%s' $$ > \"$0.pid\"\nexec sleep 60\n");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var job = CodexClient.RunAsync(path, _ => Task.FromResult(true), cancel.Token);
        for (int i = 0; i < 100 && !File.Exists(path + ".pid"); i++) await Task.Delay(20);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => job.WaitAsync(TimeSpan.FromSeconds(5)));
        int pid = int.Parse(File.ReadAllText(path + ".pid"));
        Assert.Throws<ArgumentException>(() => System.Diagnostics.Process.GetProcessById(pid));
    }

    [Fact]
    public async Task SessionIdIsRequiredAndTheBridgeCannotStartAnArbitraryPipe()
    {
        Assert.Equal(2, await McpBridge.RelayAsync("../test", Stream.Null, Stream.Null, default));
        Assert.Null(CodexClient.Find("./codex"));
    }
}
