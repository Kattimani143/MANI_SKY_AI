using System.Text.RegularExpressions;
using ManiSkyAI.Core.Models;

namespace ManiSkyAI.Core.Services;

public static class SafetyGuard
{
    private static readonly Regex ApiKeyRegex = new(@"AIza[0-9A-Za-z_\-]{20,}", RegexOptions.Compiled);
    private static readonly Regex QueryKeyRegex = new(@"([?&]key=)[^&\s""']+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly string[] RiskyKeywords =
    [
        "delete", "remove-item", "del ", "rmdir", "rd /s", "format ", "diskpart",
        "empty recycle", "shutdown", "restart-computer", "reg delete", "reg add",
        "bcdedit", "netsh", "runas", "sudo", "powershell -enc", "send email",
        "send message", "whatsapp send", "purchase", "buy now", "checkout", "pay now",
        "transfer money", "credit card"
    ];

    /// <summary>Strip any Gemini API key fragments before writing to logs, DB, or UI.</summary>
    public static string RedactSecrets(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;
        var s = ApiKeyRegex.Replace(input, "[REDACTED_API_KEY]");
        return QueryKeyRegex.Replace(s, "$1[REDACTED]");
    }

    /// <summary>Detect whether text contains Telugu script (U+0C00..U+0C7F).</summary>
    public static bool ContainsTelugu(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        foreach (var ch in text)
        {
            if (ch >= '\u0C00' && ch <= '\u0C7F')
                return true;
        }
        return false;
    }

    /// <summary>Detect language code ("te" or "en") honoring explicit preference.</summary>
    public static string DetectLanguage(string? text, LanguagePreference pref = LanguagePreference.Auto)
    {
        if (pref == LanguagePreference.Telugu) return "te";
        if (pref == LanguagePreference.English) return "en";
        return ContainsTelugu(text) ? "te" : "en";
    }

    /// <summary>Evaluate whether an action must pause for explicit user confirmation.</summary>
    public static bool RequiresConfirmation(AgentAction action, out string reason)
    {
        reason = string.Empty;
        if (action.RequiresConfirmation || action.Action == "ask_confirm")
        {
            reason = string.IsNullOrWhiteSpace(action.Message)
                ? $"Confirm risky action: {action.Action}"
                : action.Message;
            return true;
        }

        if (action.Action == "delete_file")
        {
            reason = $"Delete file or folder?\n{action.Target}";
            return true;
        }

        var combined = $"{action.Target} {action.Text} {action.Query} {action.Message} {action.Thought}".ToLowerInvariant();
        foreach (var kw in RiskyKeywords)
        {
            if (combined.Contains(kw, StringComparison.Ordinal))
            {
                reason = $"Safety check: action mentions '{kw.Trim()}'.\nProceed with: {action.Action} ({action.Target}{action.Text})?";
                return true;
            }
        }

        if (action.Action == "open_app")
        {
            var t = action.Target.ToLowerInvariant();
            if (t.Contains("admin") || t.Contains("elevat") || t.Contains("runas"))
            {
                reason = $"Administrator/elevated launch requested:\n{action.Target}";
                return true;
            }
        }

        return false;
    }
}
