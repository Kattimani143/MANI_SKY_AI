using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using ManiSkyAI.Core.Models;
using ManiSkyAI.Core.Services;

namespace ManiSkyAI.Core.AI;

/// <summary>
/// Pure HTTPS REST client for Google Gemini API (zero Python, zero external SDK lock-in).
/// Supports SSE streaming chat, screenshot vision actions, and multimodal Telugu/English audio transcription.
/// </summary>
public sealed class GeminiRestClient : IDisposable
{
    private const string BaseUrl = "https://generativelanguage.googleapis.com/v1beta/models";
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public const string ChatSystemPrompt = """
        You are MANI SKY AI, a friendly, fast, intelligent Windows desktop assistant.
        Language rule:
        - Automatically detect whether the user writes/speaks in Telugu, English, or Tanglish (Telugu in English letters).
        - ALWAYS reply in the SAME language as the user (natural Telugu script when user uses Telugu; clear English when user uses English; friendly Tanglish when user uses Tanglish).
        - If an explicit language override is specified, follow that language.
        Keep replies concise, helpful, and natural for voice playback.
        """;

    public const string AgentSystemPrompt = """
        You are MANI SKY AI, an autonomous Windows 10/11 desktop agent.
        Understand commands in Telugu, English, or Tanglish and reply in the SAME language.
        You receive the user's goal, optional live screenshot, cursor position, screen resolution, and recent step results.
        Respond with EXACTLY ONE JSON object (no markdown fences, no extra prose).

        COORDINATES: x, y, end_x, end_y are normalized integers 0..1000 (0,0 top-left; 1000,1000 bottom-right).

        SUPPORTED ACTIONS:
        - {"action":"open_app","target":"notepad|calc|mspaint|explorer|chrome|msedge|code|cmd|powershell|settings|taskmgr|...","plan":"...","thought":"...","speak":"..."}
        - {"action":"close_app","target":"notepad","thought":"...","speak":"..."}
        - {"action":"switch_window","target":"Chrome","thought":"...","speak":"..."}
        - {"action":"minimize_window","target":"active|window_title","thought":"...","speak":"..."}
        - {"action":"maximize_window","target":"active|window_title","thought":"...","speak":"..."}
        - {"action":"open_url","target":"https://example.com","browser":"chrome|edge","thought":"...","speak":"..."}
        - {"action":"google_search","query":"Android Studio","browser":"chrome|edge","thought":"...","speak":"..."}
        - {"action":"mouse_move","x":500,"y":500,"thought":"...","speak":""}
        - {"action":"left_click","x":500,"y":500,"thought":"...","speak":""}
        - {"action":"right_click","x":500,"y":500,"thought":"...","speak":""}
        - {"action":"double_click","x":500,"y":500,"thought":"...","speak":""}
        - {"action":"scroll","x":500,"y":500,"amount":-5,"thought":"...","speak":""}
        - {"action":"drag_drop","x":200,"y":200,"end_x":600,"end_y":600,"thought":"...","speak":""}
        - {"action":"type_text","text":"Hello World","press_enter":false,"thought":"...","speak":""}
        - {"action":"hotkey","keys":["ctrl","s"],"thought":"...","speak":""}
        - {"action":"press_key","key":"enter","thought":"...","speak":""}
        - {"action":"copy","thought":"...","speak":""}
        - {"action":"paste","thought":"...","speak":""}
        - {"action":"select_all","thought":"...","speak":""}
        - {"action":"create_folder","target":"Desktop/MyProject","thought":"...","speak":""}
        - {"action":"create_file","target":"Desktop/MyProject/notes.txt","text":"content","thought":"...","speak":""}
        - {"action":"rename_file","target":"path","destination":"newname.txt","thought":"...","speak":""}
        - {"action":"move_file","target":"src","destination":"dst","thought":"...","speak":""}
        - {"action":"copy_file","target":"src","destination":"dst","thought":"...","speak":""}
        - {"action":"search_files","target":"downloads","query":"*.pdf","thought":"...","speak":""}
        - {"action":"read_document","target":"path/to/file.pdf","thought":"...","speak":""}
        - {"action":"open_folder","target":"downloads","thought":"...","speak":""}
        - {"action":"delete_file","target":"path","requires_confirmation":true,"message":"Confirm delete?","thought":"...","speak":""}
        - {"action":"ask_confirm","message":"Confirm risky action?","thought":"...","speak":""}
        - {"action":"wait","seconds":1.0,"thought":"...","speak":""}
        - {"action":"done","summary":"Task completion report in user's language","thought":"...","speak":"Short spoken reply"}

        SAFETY RULES:
        - NEVER delete files, send messages/emails, make payments, or run unknown admin commands without "ask_confirm".
        - Prefer dedicated actions (open_app, google_search, search_files, open_folder, create_folder) over fragile clicks when faster.
        - Once the goal is verified complete (check previous step result!), return "done" with a clear summary in the user's language.
        """;

    public GeminiRestClient(HttpClient? httpClient = null)
    {
        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            _ownsHttp = true;
        }
    }

    public async IAsyncEnumerable<string> StreamChatAsync(
        string apiKey,
        string model,
        IReadOnlyList<ChatMessage> history,
        string userPrompt,
        LanguagePreference languagePref,
        byte[]? screenshotJpeg = null,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        ValidateKey(apiKey);
        var url = $"{BaseUrl}/{Uri.EscapeDataString(model)}:streamGenerateContent?alt=sse&key={Uri.EscapeDataString(apiKey)}";

        var contents = new List<object>();
        foreach (var msg in history.TakeLast(16))
        {
            if (msg.Role is not ("user" or "assistant")) continue;
            contents.Add(new
            {
                role = msg.Role == "assistant" ? "model" : "user",
                parts = new object[] { new { text = msg.Content } }
            });
        }

        var userParts = new List<object>();
        if (screenshotJpeg is { Length: > 0 })
        {
            userParts.Add(new
            {
                inlineData = new
                {
                    mimeType = "image/jpeg",
                    data = Convert.ToBase64String(screenshotJpeg)
                }
            });
        }
        var langHint = languagePref switch
        {
            LanguagePreference.Telugu => "\n[Reply in Telugu script.]",
            LanguagePreference.English => "\n[Reply in English.]",
            _ => ""
        };
        userParts.Add(new { text = userPrompt + langHint });
        contents.Add(new { role = "user", parts = userParts });

        var payload = new
        {
            systemInstruction = new { parts = new[] { new { text = ChatSystemPrompt } } },
            contents,
            generationConfig = new { temperature = 0.6, maxOutputTokens = 1024 }
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        HttpResponseMessage resp;
        try
        {
            resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Gemini connection failed: {SafetyGuard.RedactSecrets(ex.Message)}", ex);
        }

        using (resp)
        {
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                throw new InvalidOperationException(
                    $"Gemini API HTTP {(int)resp.StatusCode}: {SafetyGuard.RedactSecrets(TrimError(err))}");
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (!reader.EndOfStream && !ct.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                    continue;
                var json = line[5..].Trim();
                if (json == "[DONE]") break;

                var chunk = ExtractTextFromCandidateJson(json);
                if (!string.IsNullOrEmpty(chunk))
                    yield return chunk;
            }
        }
    }

    public async Task<AgentAction> NextActionAsync(
        string apiKey,
        string model,
        string goal,
        byte[]? screenshotJpeg,
        int screenWidth,
        int screenHeight,
        (int X, int Y) cursorNorm,
        IReadOnlyList<string> stepHistory,
        LanguagePreference languagePref,
        CancellationToken ct = default)
    {
        ValidateKey(apiKey);
        var parts = new List<object>();
        if (screenshotJpeg is { Length: > 0 })
        {
            parts.Add(new
            {
                inlineData = new
                {
                    mimeType = "image/jpeg",
                    data = Convert.ToBase64String(screenshotJpeg)
                }
            });
        }

        var langLine = languagePref switch
        {
            LanguagePreference.Telugu => "REPLY LANGUAGE: Telugu",
            LanguagePreference.English => "REPLY LANGUAGE: English",
            _ => "REPLY LANGUAGE: Same as user goal"
        };
        var histBlock = stepHistory.Count > 0 ? string.Join("\n", stepHistory.TakeLast(10)) : "(none yet)";
        var prompt = $"""
            GOAL: {goal}
            {langLine}
            SCREEN: {screenWidth}x{screenHeight}
            CURSOR (0-1000): ({cursorNorm.X}, {cursorNorm.Y})
            COMPLETED STEPS:
            {histBlock}

            Return the SINGLE next JSON action object.
            """;
        parts.Add(new { text = prompt });

        var payload = new
        {
            systemInstruction = new { parts = new[] { new { text = AgentSystemPrompt } } },
            contents = new[] { new { role = "user", parts } },
            generationConfig = new
            {
                temperature = 0.15,
                maxOutputTokens = 400,
                responseMimeType = "application/json"
            }
        };

        var raw = await GenerateContentWithRetryAsync(apiKey, model, payload, ct).ConfigureAwait(false);
        return ActionParser.Parse(ExtractTextFromCandidateJson(raw));
    }

    public async Task<string> TranscribeAudioAsync(
        string apiKey,
        string model,
        byte[] wavBytes,
        LanguagePreference languagePref,
        CancellationToken ct = default)
    {
        ValidateKey(apiKey);
        var langHint = languagePref switch
        {
            LanguagePreference.Telugu => "Prefer Telugu script output if spoken in Telugu.",
            LanguagePreference.English => "Output in English.",
            _ => "If spoken in Telugu, output in Telugu script; if English, output in English; preserve exact intent."
        };
        var payload = new
        {
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new object[]
                    {
                        new { inlineData = new { mimeType = "audio/wav", data = Convert.ToBase64String(wavBytes) } },
                        new { text = $"Transcribe this spoken command verbatim as one short line. {langHint} No quotes or explanation." }
                    }
                }
            },
            generationConfig = new { temperature = 0.0, maxOutputTokens = 200 }
        };

        var raw = await GenerateContentWithRetryAsync(apiKey, model, payload, ct).ConfigureAwait(false);
        return ExtractTextFromCandidateJson(raw).Trim();
    }

    public async Task<string> TestConnectionAsync(string apiKey, string model, CancellationToken ct = default)
    {
        ValidateKey(apiKey);
        var payload = new
        {
            contents = new[]
            {
                new { role = "user", parts = new[] { new { text = "Reply with only: Connected OK" } } }
            },
            generationConfig = new { temperature = 0.0, maxOutputTokens = 20 }
        };
        var raw = await GenerateContentWithRetryAsync(apiKey, model, payload, ct).ConfigureAwait(false);
        return ExtractTextFromCandidateJson(raw).Trim();
    }

    private async Task<string> GenerateContentWithRetryAsync(string apiKey, string model, object payload, CancellationToken ct)
    {
        var url = $"{BaseUrl}/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(apiKey)}";
        var jsonBody = JsonSerializer.Serialize(payload);
        Exception? lastError = null;

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
                };
                using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
                var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode)
                    return body;

                var code = (int)resp.StatusCode;
                lastError = new InvalidOperationException($"Gemini API HTTP {code}: {SafetyGuard.RedactSecrets(TrimError(body))}");
                if (code is 429 or >= 500 && attempt < 3)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(600 * attempt), ct).ConfigureAwait(false);
                    continue;
                }
                throw lastError;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (attempt < 3 && ex is HttpRequestException)
            {
                lastError = ex;
                await Task.Delay(TimeSpan.FromMilliseconds(600 * attempt), ct).ConfigureAwait(false);
            }
        }
        throw new InvalidOperationException($"Gemini request failed: {SafetyGuard.RedactSecrets(lastError?.Message)}");
    }

    public static string ExtractTextFromCandidateJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("candidates", out var cands) || cands.GetArrayLength() == 0)
                return string.Empty;
            var cand = cands[0];
            if (!cand.TryGetProperty("content", out var content))
                return string.Empty;
            if (!content.TryGetProperty("parts", out var parts))
                return string.Empty;

            var sb = new StringBuilder();
            foreach (var p in parts.EnumerateArray())
            {
                if (p.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                    sb.Append(t.GetString());
            }
            return sb.ToString();
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private static void ValidateKey(string apiKey)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Gemini API key is not configured. Open Settings to add your key.");
    }

    private static string TrimError(string body) =>
        body.Length > 350 ? body[..350] + "..." : body;

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }
}
