using System.Speech.Synthesis;
using ManiSkyAI.Core.Interfaces;

namespace ManiSkyAI.Voice;

public sealed class TtsService : ISpeechSpeaker, IDisposable
{
    private readonly SpeechSynthesizer _synth = new();
    private bool _enabled = true;
    private string _preferredVoice = string.Empty;

    public TtsService()
    {
        try { _synth.SetOutputToDefaultAudioDevice(); } catch { }
    }

    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public int Rate
    {
        get => _synth.Rate;
        set => _synth.Rate = Math.Clamp(value, -10, 10);
    }

    public string PreferredVoice
    {
        get => _preferredVoice;
        set
        {
            _preferredVoice = value ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(_preferredVoice))
            {
                try { _synth.SelectVoice(_preferredVoice); } catch { }
            }
        }
    }

    public List<string> GetInstalledVoices()
    {
        try
        {
            return _synth.GetInstalledVoices()
                .Where(v => v.Enabled)
                .Select(v => v.VoiceInfo.Name)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    public void Speak(string text, string? preferredLanguage = null)
    {
        if (!_enabled || string.IsNullOrWhiteSpace(text)) return;
        try
        {
            _synth.SpeakAsyncCancelAll();
            if (string.IsNullOrWhiteSpace(_preferredVoice) && !string.IsNullOrWhiteSpace(preferredLanguage))
            {
                var targetCulture = preferredLanguage.StartsWith("te", StringComparison.OrdinalIgnoreCase) ? "te" : "en";
                var match = _synth.GetInstalledVoices()
                    .FirstOrDefault(v => v.Enabled && v.VoiceInfo.Culture.Name.StartsWith(targetCulture, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                    _synth.SelectVoice(match.VoiceInfo.Name);
            }
            _synth.SpeakAsync(text.Trim());
        }
        catch
        {
            // Ignore audio device errors gracefully
        }
    }

    public void Stop()
    {
        try { _synth.SpeakAsyncCancelAll(); } catch { }
    }

    public void Dispose() => _synth.Dispose();
}
