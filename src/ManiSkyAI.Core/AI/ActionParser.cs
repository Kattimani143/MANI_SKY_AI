using System.Text.Json;
using System.Text.RegularExpressions;
using ManiSkyAI.Core.Models;

namespace ManiSkyAI.Core.AI;

public static class ActionParser
{
    private static readonly Regex FenceRegex = new(@"```(?:json)?\s*([\s\S]*?)```", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly HashSet<string> ValidActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "mouse_move", "left_click", "right_click", "double_click", "scroll", "drag_drop",
        "type_text", "hotkey", "press_key", "copy", "paste", "select_all",
        "open_app", "close_app", "switch_window", "minimize_window", "maximize_window",
        "open_url", "google_search",
        "create_folder", "create_file", "rename_file", "move_file", "copy_file",
        "search_files", "read_document", "open_folder", "delete_file",
        "capture_screen", "ask_confirm", "wait", "speak", "done"
    };

    public static AgentAction Parse(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return new AgentAction { Action = "done", Summary = "Empty response from Gemini." };

        var text = rawText.Trim();
        var fence = FenceRegex.Match(text);
        if (fence.Success)
            text = fence.Groups[1].Value.Trim();

        JsonDocument? doc = null;
        try
        {
            doc = JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            var start = text.IndexOf('{');
            var end = text.LastIndexOf('}');
            if (start < 0 || end <= start)
                return new AgentAction { Action = "done", Summary = text.Length > 300 ? text[..300] : text };
            try
            {
                doc = JsonDocument.Parse(text[start..(end + 1)]);
            }
            catch (JsonException)
            {
                return new AgentAction { Action = "done", Summary = text.Length > 300 ? text[..300] : text };
            }
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return new AgentAction { Action = "done", Summary = text };

            var actionName = GetStr(root, "action", "done").ToLowerInvariant();
            if (!ValidActions.Contains(actionName))
                actionName = "done";

            var act = new AgentAction
            {
                Action = actionName,
                X = Clamp(GetInt(root, "x", 500), 0, 1000),
                Y = Clamp(GetInt(root, "y", 500), 0, 1000),
                EndX = Clamp(GetInt(root, "end_x", 500), 0, 1000),
                EndY = Clamp(GetInt(root, "end_y", 500), 0, 1000),
                ScrollAmount = Clamp(GetInt(root, "amount", -5), -20, 20),
                Text = GetStr(root, "text"),
                PressEnter = GetBool(root, "press_enter"),
                Key = GetStr(root, "key").ToLowerInvariant(),
                Target = GetStr(root, "target"),
                Destination = GetStr(root, "destination"),
                Query = GetStr(root, "query"),
                Browser = GetStr(root, "browser", "chrome").ToLowerInvariant(),
                Message = GetStr(root, "message"),
                Plan = GetStr(root, "plan"),
                Thought = GetStr(root, "thought"),
                Speak = GetStr(root, "speak"),
                Summary = GetStr(root, "summary"),
                Seconds = Math.Clamp(GetDouble(root, "seconds", 1.0), 0.2, 5.0),
                RequiresConfirmation = GetBool(root, "requires_confirmation"),
                NeedsScreenshot = !root.TryGetProperty("needs_screenshot", out var ns) || ns.ValueKind != JsonValueKind.False
            };

            if (root.TryGetProperty("keys", out var keysEl) && keysEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var k in keysEl.EnumerateArray())
                {
                    if (k.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(k.GetString()))
                        act.Keys.Add(k.GetString()!.Trim().ToLowerInvariant());
                }
            }

            return act;
        }
    }

    public static bool LooksLikeAutomationCommand(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return false;

        var low = input.ToLowerInvariant();
        string[] triggers =
        [
            "open ", "launch ", "close ", "switch to ", "minimize", "maximize",
            "search ", "google ", "chrome", "edge", "notepad", "vs code", "vscode",
            "calculator", "paint", "explorer", "downloads", "desktop", "documents",
            "create folder", "create file", "new folder", "new file", "new project",
            "rename ", "move ", "copy ", "delete ", "find ", "pdf", "type ",
            "click ", "scroll ", "screenshot", "my screen", "what is on", "check screen",
            // Telugu / Tanglish command words
            "ఓపెన్", "సెర్చ్", "ఫైల్", "ఫోల్డర్", "టైప్", "క్లోజ్", "క్రియేట్", "చూపించు", "స్క్రీన్",
            "open chey", "open chesi", "search chey", "type chey", "create chey", "chupinchu",
            "close chey", "chudu", "screen chudu"
        ];

        return triggers.Any(t => low.Contains(t, StringComparison.Ordinal));
    }

    private static int Clamp(int v, int min, int max) => Math.Max(min, Math.Min(max, v));

    private static string GetStr(JsonElement el, string prop, string fallback = "")
    {
        if (!el.TryGetProperty(prop, out var p)) return fallback;
        return p.ValueKind == JsonValueKind.String ? (p.GetString() ?? fallback) : p.ToString();
    }

    private static int GetInt(JsonElement el, string prop, int fallback)
    {
        if (!el.TryGetProperty(prop, out var p)) return fallback;
        if (p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var iv)) return iv;
        if (p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out var dv)) return (int)Math.Round(dv);
        return int.TryParse(p.ToString(), out var parsed) ? parsed : fallback;
    }

    private static double GetDouble(JsonElement el, string prop, double fallback)
    {
        if (!el.TryGetProperty(prop, out var p)) return fallback;
        if (p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out var dv)) return dv;
        return double.TryParse(p.ToString(), out var parsed) ? parsed : fallback;
    }

    private static bool GetBool(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var p)) return false;
        return p.ValueKind == JsonValueKind.True || string.Equals(p.ToString(), "true", StringComparison.OrdinalIgnoreCase);
    }
}
