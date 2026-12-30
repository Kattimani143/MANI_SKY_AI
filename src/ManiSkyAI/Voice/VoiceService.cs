using System.IO;
using System.Speech.Recognition;
using NAudio.Wave;

namespace ManiSkyAI.Voice;

/// <summary>
/// Dual-engine voice assistant:
/// 1. NAudio 16kHz WAV microphone recorder with simple RMS Voice Activity Detection (VAD) -> Gemini audio transcription (best for Telugu + auto-detect).
/// 2. Windows SpeechRecognitionEngine for offline "Hey Mani" wake word detection.
/// </summary>
public sealed class VoiceService : IDisposable
{
    private WaveInEvent? _waveIn;
    private MemoryStream? _wavBuffer;
    private WaveFileWriter? _wavWriter;
    private DateTime _lastVoiceUtc = DateTime.UtcNow;
    private bool _hasHeardSpeech;
    private readonly object _lock = new();

    private SpeechRecognitionEngine? _wakeEngine;

    public bool IsRecording { get; private set; }
    public event Action<byte[]>? AutoStoppedWithAudio;
    public event Action<float>? AudioLevelChanged;
    public event Action? WakeWordDetected;

    public void StartRecording(bool enableVadAutoStop = true)
    {
        lock (_lock)
        {
            if (IsRecording) return;
            _wavBuffer = new MemoryStream();
            var fmt = new WaveFormat(16000, 16, 1);
            _wavWriter = new WaveFileWriter(_wavBuffer, fmt);
            _waveIn = new WaveInEvent { WaveFormat = fmt, BufferMilliseconds = 100 };
            _hasHeardSpeech = false;
            _lastVoiceUtc = DateTime.UtcNow;

            _waveIn.DataAvailable += (_, e) =>
            {
                if (!IsRecording) return;
                _wavWriter?.Write(e.Buffer, 0, e.BytesRecorded);

                // Compute RMS energy for Voice Activity Detection (VAD)
                double sum = 0;
                int samples = e.BytesRecorded / 2;
                for (int i = 0; i < e.BytesRecorded - 1; i += 2)
                {
                    short s = BitConverter.ToInt16(e.Buffer, i);
                    double norm = s / 32768.0;
                    sum += norm * norm;
                }
                var rms = samples > 0 ? (float)Math.Sqrt(sum / samples) : 0f;
                AudioLevelChanged?.Invoke(rms);

                if (rms > 0.025f)
                {
                    _hasHeardSpeech = true;
                    _lastVoiceUtc = DateTime.UtcNow;
                }
                else if (enableVadAutoStop && _hasHeardSpeech && (DateTime.UtcNow - _lastVoiceUtc).TotalSeconds > 1.6)
                {
                    Task.Run(() =>
                    {
                        var wav = StopRecording();
                        if (wav.Length > 0) AutoStoppedWithAudio?.Invoke(wav);
                    });
                }
            };

            IsRecording = true;
            _waveIn.StartRecording();
        }
    }

    public byte[] StopRecording()
    {
        lock (_lock)
        {
            if (!IsRecording) return [];
            IsRecording = false;
            try { _waveIn?.StopRecording(); } catch { }
            try { _waveIn?.Dispose(); } catch { }
            _waveIn = null;

            byte[] bytes = [];
            try
            {
                _wavWriter?.Flush();
                bytes = _wavBuffer?.ToArray() ?? [];
            }
            finally
            {
                _wavWriter?.Dispose();
                _wavWriter = null;
                _wavBuffer?.Dispose();
                _wavBuffer = null;
            }
            return bytes;
        }
    }

    public void SetWakeWordEnabled(bool enabled, string wakePhrase = "hey mani")
    {
        StopWakeWord();
        if (!enabled) return;

        try
        {
            var eng = new SpeechRecognitionEngine();
            var choices = new Choices(wakePhrase, "hey mani", "mani sky");
            var gb = new GrammarBuilder(choices);
            eng.LoadGrammar(new Grammar(gb));
            eng.SpeechRecognized += (_, e) =>
            {
                if (e.Result.Confidence >= 0.55f)
                    WakeWordDetected?.Invoke();
            };
            eng.SetInputToDefaultAudioDevice();
            eng.RecognizeAsync(RecognizeMode.Multiple);
            _wakeEngine = eng;
        }
        catch
        {
            // No Windows speech pack or microphone available — degrade gracefully
            _wakeEngine = null;
        }
    }

    public void StopWakeWord()
    {
        try
        {
            if (_wakeEngine is not null)
            {
                _wakeEngine.RecognizeAsyncCancel();
                _wakeEngine.Dispose();
                _wakeEngine = null;
            }
        }
        catch { }
    }

    public void Dispose()
    {
        StopRecording();
        StopWakeWord();
    }
}
