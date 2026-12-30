namespace ManiSkyAI.Core.Models;

public sealed class ChatMessage
{
    public long Id { get; set; }
    public string SessionId { get; set; } = "default";
    public string Role { get; set; } = "user"; // "user" | "assistant" | "system"
    public string Content { get; set; } = string.Empty;
    public string Language { get; set; } = "en";
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ActionLogEntry
{
    public long Id { get; set; }
    public string SessionId { get; set; } = "default";
    public string ActionType { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string Result { get; set; } = string.Empty;
    public bool Success { get; set; }
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
}
