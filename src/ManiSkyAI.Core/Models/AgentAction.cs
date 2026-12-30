namespace ManiSkyAI.Core.Models;

public sealed class AgentAction
{
    public string Action { get; set; } = "done";
    public int X { get; set; } = 500;
    public int Y { get; set; } = 500;
    public int EndX { get; set; } = 500;
    public int EndY { get; set; } = 500;
    public int ScrollAmount { get; set; } = -5;
    public string Text { get; set; } = string.Empty;
    public bool PressEnter { get; set; }
    public List<string> Keys { get; set; } = [];
    public string Key { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public string Query { get; set; } = string.Empty;
    public string Browser { get; set; } = "chrome";
    public string Message { get; set; } = string.Empty;
    public string Plan { get; set; } = string.Empty;
    public string Thought { get; set; } = string.Empty;
    public string Speak { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public double Seconds { get; set; } = 1.0;
    public bool RequiresConfirmation { get; set; }
    public bool NeedsScreenshot { get; set; } = true;
}

public sealed class ActionResult
{
    public bool Success { get; init; }
    public string Output { get; init; } = string.Empty;
    public static ActionResult Ok(string output) => new() { Success = true, Output = output };
    public static ActionResult Fail(string output) => new() { Success = false, Output = output };
}
