using ManiSkyAI.Core.Models;

namespace ManiSkyAI.Core.Interfaces;

public sealed record ScreenFrame(byte[] JpegBytes, int Width, int Height, int OriginX = 0, int OriginY = 0);

public interface IScreenCapturer
{
    ScreenFrame Capture(int maxWidth = 1280, int jpegQuality = 80);
    (int X, int Y) GetCursorPosition();
}

public interface IConfirmationService
{
    Task<bool> ConfirmAsync(string title, string message, CancellationToken ct = default);
}

public interface IWindowsController
{
    Task<ActionResult> ExecuteAsync(AgentAction action, ScreenFrame? frame, AppSettings settings, CancellationToken ct = default);
}

public interface ISpeechSpeaker
{
    void Speak(string text, string? preferredLanguage = null);
    void Stop();
}
