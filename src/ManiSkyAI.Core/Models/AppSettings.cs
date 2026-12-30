namespace ManiSkyAI.Core.Models;

public enum LanguagePreference
{
    Auto,
    Telugu,
    English
}

public enum AppTheme
{
    CyberCyan,
    EmeraldMatrix,
    RoyalViolet
}

public sealed class AppSettings
{
    public string Model { get; set; } = "gemini-3.8-flash";
    public LanguagePreference Language { get; set; } = LanguagePreference.Auto;
    public string VoiceName { get; set; } = "";
    public int SpeechRate { get; set; } = 0; // -10 to +10 for System.Speech
    public bool TtsEnabled { get; set; } = true;
    public bool WakeWordEnabled { get; set; } = false;
    public string WakeWord { get; set; } = "hey mani";
    public bool LaunchAtStartup { get; set; } = false;
    public AppTheme Theme { get; set; } = AppTheme.CyberCyan;
    public bool AllowMouseKeyboardControl { get; set; } = true;
    public bool AllowFileControl { get; set; } = true;
    public bool AllowAppAndBrowserControl { get; set; } = true;
    public bool RequireConfirmForRiskyActions { get; set; } = true;
    public int MaxAutonomousSteps { get; set; } = 20;
    public int StepDelayMs { get; set; } = 500;
    public bool ShowScreenPreview { get; set; } = true;

    public static readonly string[] SupportedModels =
    [
        "gemini-3.8-flash",
        "gemini-3.6-flash",
        "gemini-3.1-flash-lite",
        "gemini-4-hydrogen"
    ];
}
