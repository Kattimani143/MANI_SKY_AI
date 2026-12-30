using System.IO.Compression;
using System.Net;
using System.Text;
using ManiSkyAI.Core.AI;
using ManiSkyAI.Core.Database;
using ManiSkyAI.Core.Models;
using ManiSkyAI.Core.Services;
using Xunit;

namespace ManiSkyAI.Tests;

public sealed class CoreTests
{
    [Fact]
    public void ActionParser_ParsesFencedJsonAndClampsCoordinates()
    {
        var raw = """
            ```json
            {"action":"left_click","x":1400,"y":-20,"thought":"Click submit","speak":"Clicking"}
            ```
            """;
        var act = ActionParser.Parse(raw);
        Assert.Equal("left_click", act.Action);
        Assert.Equal(1000, act.X);
        Assert.Equal(0, act.Y);
        Assert.Equal("Click submit", act.Thought);
    }

    [Fact]
    public void ActionParser_DetectsEnglishAndTeluguAutomationCommands()
    {
        Assert.True(ActionParser.LooksLikeAutomationCommand("Open Chrome and search for Android Studio."));
        Assert.True(ActionParser.LooksLikeAutomationCommand("నా Downloads folder ఓపెన్ చేసి PDF files చూపించు."));
        Assert.True(ActionParser.LooksLikeAutomationCommand("Open Notepad and type Hello World."));
        Assert.False(ActionParser.LooksLikeAutomationCommand("What is the capital of India?"));
    }

    [Fact]
    public void SafetyGuard_RedactsApiKeysAndDetectsTelugu()
    {
        var leak = "Failed calling https://generativelanguage.googleapis.com/v1beta/models/x?key=AIzaSyTESTKEY1234567890ABCDEFGHIJ";
        var clean = SafetyGuard.RedactSecrets(leak);
        Assert.DoesNotContain("AIzaSyTESTKEY", clean);
        Assert.Contains("[REDACTED", clean);

        Assert.True(SafetyGuard.ContainsTelugu("నమస్కారం మణి"));
        Assert.Equal("te", SafetyGuard.DetectLanguage("నమస్కారం", LanguagePreference.Auto));
        Assert.Equal("en", SafetyGuard.DetectLanguage("Hello", LanguagePreference.Auto));
    }

    [Fact]
    public void SafetyGuard_FlagsDeleteAndPaymentActions()
    {
        Assert.True(SafetyGuard.RequiresConfirmation(new AgentAction { Action = "delete_file", Target = "C:\\temp\\a.txt" }, out _));
        Assert.True(SafetyGuard.RequiresConfirmation(new AgentAction { Action = "left_click", Thought = "Click pay now button" }, out _));
        Assert.False(SafetyGuard.RequiresConfirmation(new AgentAction { Action = "open_app", Target = "notepad" }, out _));
    }

    [Fact]
    public void ChatDatabase_SavesLoadsAndClearsSqliteHistory()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"manisky_test_{Guid.NewGuid():N}.db");
        try
        {
            var db = new ChatDatabase(dbPath);
            db.AddMessage(new ChatMessage { Role = "user", Content = "నమస్కారం", Language = "te" });
            db.AddMessage(new ChatMessage { Role = "assistant", Content = "నమస్కారం! ఎలా సహాయం చేయగలను?", Language = "te" });
            db.AddActionLog(new ActionLogEntry { ActionType = "open_app", Details = "notepad", Result = "OK", Success = true });

            var msgs = db.GetMessages("default", 10);
            Assert.Equal(2, msgs.Count);
            Assert.Equal("నమస్కారం", msgs[0].Content);

            var logs = db.GetRecentActionLogs("default", 10);
            Assert.Single(logs);
            Assert.True(logs[0].Success);

            db.ClearSession("default");
            Assert.Empty(db.GetMessages("default", 10));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath)) File.Delete(dbPath);
        }
    }

    [Fact]
    public void FileService_FullLifecycleAndDocxRead()
    {
        var root = Path.Combine(Path.GetTempPath(), $"manisky_fs_{Guid.NewGuid():N}");
        var fs = new FileService();
        try
        {
            Assert.True(fs.CreateFolder(root).Success);
            var f1 = Path.Combine(root, "hello.txt");
            Assert.True(fs.CreateTextFile(f1, "Hello World Telugu తెలుగు").Success);
            Assert.Contains("తెలుగు", fs.ReadDocument(f1).Output);

            var renamed = Path.Combine(root, "renamed.txt");
            Assert.True(fs.RenamePath(f1, "renamed.txt").Success);
            Assert.True(File.Exists(renamed));

            var copied = Path.Combine(root, "copied.txt");
            Assert.True(fs.CopyPath(renamed, copied).Success);
            Assert.True(File.Exists(copied));

            var search = fs.SearchFiles(root, "*.txt");
            Assert.True(search.Success);
            Assert.Contains("copied.txt", search.Output);

            // Create minimal .docx and verify reading
            var docx = Path.Combine(root, "sample.docx");
            using (var zip = ZipFile.Open(docx, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("word/document.xml");
                using var sw = new StreamWriter(entry.Open(), Encoding.UTF8);
                sw.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>ManiSkyDocxOK</w:t></w:r></w:p></w:body></w:document>");
            }
            Assert.Contains("ManiSkyDocxOK", fs.ReadDocument(docx).Output);

            Assert.True(fs.DeletePath(copied).Success);
            Assert.False(File.Exists(copied));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task GeminiRestClient_StreamsSseAndParsesActions()
    {
        var sseBody = """
            data: {"candidates":[{"content":{"parts":[{"text":"Hello "}]}}]}

            data: {"candidates":[{"content":{"parts":[{"text":"Mani!"}]}}]}

            data: [DONE]
            """;

        var handler = new FakeHttpHandler(req =>
        {
            var path = req.RequestUri?.AbsolutePath ?? "";
            if (path.Contains("streamGenerateContent", StringComparison.Ordinal))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sseBody, Encoding.UTF8, "text/event-stream") };

            var json = """{"candidates":[{"content":{"parts":[{"text":"{\"action\":\"google_search\",\"query\":\"Android Studio\",\"thought\":\"Searching\"}"}]}}]}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        });

        using var http = new HttpClient(handler);
        using var client = new GeminiRestClient(http);

        var streamed = new StringBuilder();
        await foreach (var chunk in client.StreamChatAsync("AIzaFakeKey12345678901234567890", "gemini-3.8-flash", [], "Hi", LanguagePreference.Auto))
            streamed.Append(chunk);
        Assert.Equal("Hello Mani!", streamed.ToString());

        var action = await client.NextActionAsync(
            "AIzaFakeKey12345678901234567890", "gemini-3.8-flash",
            "Open Chrome and search for Android Studio",
            null, 1920, 1080, (500, 500), [], LanguagePreference.Auto);
        Assert.Equal("google_search", action.Action);
        Assert.Equal("Android Studio", action.Query);
    }

    [Fact]
    public async Task GeminiRestClient_RedactsKeyOnHttpError()
    {
        var handler = new FakeHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("Bad key AIzaSySECRETKEY1234567890ABCDEFGH", Encoding.UTF8, "application/json")
        });
        using var http = new HttpClient(handler);
        using var client = new GeminiRestClient(http);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.TestConnectionAsync("AIzaSySECRETKEY1234567890ABCDEFGH", "gemini-3.8-flash"));
        Assert.DoesNotContain("AIzaSySECRETKEY", ex.Message);
    }

    [Fact]
    public void ThemePalette_ReturnsAllThemes()
    {
        foreach (var theme in Enum.GetValues<AppTheme>())
        {
            var p = ThemePalette.Get(theme);
            Assert.StartsWith("#", p.Accent);
            Assert.StartsWith("#", p.Background);
        }
    }

    private sealed class FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
