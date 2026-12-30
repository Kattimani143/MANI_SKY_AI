using ManiSkyAI.Core.AI;
using ManiSkyAI.Core.Database;
using ManiSkyAI.Core.Interfaces;
using ManiSkyAI.Core.Models;
using ManiSkyAI.Core.Services;

namespace ManiSkyAI.AI;

/// <summary>
/// Autonomous multi-step task runner: Plan -> Screen Capture -> Gemini Decide -> Safety Gate -> Execute -> Verify -> Recover -> Report.
/// </summary>
public sealed class AutonomousAgent
{
    private readonly GeminiRestClient _gemini;
    private readonly IScreenCapturer _screen;
    private readonly IWindowsController _controller;
    private readonly IConfirmationService _confirm;
    private readonly ISpeechSpeaker _speaker;
    private readonly ChatDatabase _db;

    public event Action<string>? StatusChanged;
    public event Action<ScreenFrame>? ScreenUpdated;
    public event Action<string>? StepLogged;

    public AutonomousAgent(
        GeminiRestClient gemini,
        IScreenCapturer screen,
        IWindowsController controller,
        IConfirmationService confirm,
        ISpeechSpeaker speaker,
        ChatDatabase db)
    {
        _gemini = gemini;
        _screen = screen;
        _controller = controller;
        _confirm = confirm;
        _speaker = speaker;
        _db = db;
    }

    public async Task<string> RunTaskAsync(
        string apiKey,
        AppSettings settings,
        string goal,
        CancellationToken ct)
    {
        var history = new List<string>();
        var maxSteps = Math.Clamp(settings.MaxAutonomousSteps, 1, 50);
        var finalSummary = "Task stopped.";
        var lang = SafetyGuard.DetectLanguage(goal, settings.Language);

        StatusChanged?.Invoke(lang == "te" ? "ప్లాన్ సిద్ధం చేస్తోంది..." : "Planning autonomous task...");

        for (var step = 1; step <= maxSteps; step++)
        {
            ct.ThrowIfCancellationRequested();

            ScreenFrame? frame = null;
            (int X, int Y) cursorNorm = (500, 500);
            try
            {
                frame = _screen.Capture(maxWidth: 1280, jpegQuality: 78);
                ScreenUpdated?.Invoke(frame);
                var (cx, cy) = _screen.GetCursorPosition();
                cursorNorm = (
                    (int)Math.Round(cx / (double)Math.Max(1, frame.Width - 1) * 1000),
                    (int)Math.Round(cy / (double)Math.Max(1, frame.Height - 1) * 1000)
                );
            }
            catch (Exception ex)
            {
                StepLogged?.Invoke($"Screen capture warning: {ex.Message}");
            }

            StatusChanged?.Invoke($"Step {step}/{maxSteps}: Thinking with {settings.Model}...");
            var action = await _gemini.NextActionAsync(
                apiKey: apiKey,
                model: settings.Model,
                goal: goal,
                screenshotJpeg: frame?.JpegBytes,
                screenWidth: frame?.Width ?? 1920,
                screenHeight: frame?.Height ?? 1080,
                cursorNorm: cursorNorm,
                stepHistory: history,
                languagePref: settings.Language,
                ct: ct).ConfigureAwait(false);

            ct.ThrowIfCancellationRequested();

            if (!string.IsNullOrWhiteSpace(action.Plan) && step == 1)
                StepLogged?.Invoke($"Plan: {action.Plan}");

            if (!string.IsNullOrWhiteSpace(action.Speak) && settings.TtsEnabled)
                _speaker.Speak(action.Speak, lang);

            if (action.Action == "done")
            {
                finalSummary = string.IsNullOrWhiteSpace(action.Summary)
                    ? (lang == "te" ? "పని పూర్తయింది!" : "Task completed.")
                    : action.Summary;
                StepLogged?.Invoke($"Done: {finalSummary}");
                if (string.IsNullOrWhiteSpace(action.Speak) && settings.TtsEnabled)
                    _speaker.Speak(finalSummary, lang);
                break;
            }

            if (settings.RequireConfirmForRiskyActions && SafetyGuard.RequiresConfirmation(action, out var reason))
            {
                StatusChanged?.Invoke("Waiting for user confirmation...");
                var approved = await _confirm.ConfirmAsync("MANI SKY AI — Safety Confirmation", reason, ct).ConfigureAwait(false);
                if (!approved)
                {
                    finalSummary = lang == "te" ? "యూజర్ రద్దు చేశారు." : "Action cancelled by user.";
                    StepLogged?.Invoke(finalSummary);
                    break;
                }
                if (action.Action == "ask_confirm")
                {
                    history.Add($"{step}. ask_confirm -> User approved.");
                    continue;
                }
            }

            StatusChanged?.Invoke($"Step {step}/{maxSteps}: {action.Action} — {action.Thought}");
            var result = await _controller.ExecuteAsync(action, frame, settings, ct).ConfigureAwait(false);

            var safeDetails = SafetyGuard.RedactSecrets($"{action.Target} {action.Query} {action.Text}".Trim());
            var safeResult = SafetyGuard.RedactSecrets(result.Output);
            _db.AddActionLog(new ActionLogEntry
            {
                ActionType = action.Action,
                Details = safeDetails,
                Result = safeResult,
                Success = result.Success
            });

            history.Add($"{step}. {action.Action}({safeDetails}) -> {(result.Success ? "OK" : "ERR")}: {safeResult}");
            StepLogged?.Invoke($"[{step}] {action.Action}: {safeResult}");

            await Task.Delay(Math.Clamp(settings.StepDelayMs, 150, 3000), ct).ConfigureAwait(false);
        }

        StatusChanged?.Invoke("Ready");
        return finalSummary;
    }
}
