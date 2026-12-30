using System.Collections.ObjectModel;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using ManiSkyAI.AI;
using ManiSkyAI.Automation;
using ManiSkyAI.Core.AI;
using ManiSkyAI.Core.Database;
using ManiSkyAI.Core.Interfaces;
using ManiSkyAI.Core.Models;
using ManiSkyAI.Core.Services;
using ManiSkyAI.Database;
using ManiSkyAI.Models;
using ManiSkyAI.Services;
using ManiSkyAI.Voice;

namespace ManiSkyAI;

public partial class MainWindow : Window, IConfirmationService
{
    private readonly SettingsService _settingsService = new();
    private readonly CredentialManagerService _creds = new();
    private readonly GeminiRestClient _gemini = new();
    private readonly ScreenCaptureService _screen = new();
    private readonly WindowsControlService _controller = new();
    private readonly TtsService _tts = new();
    private readonly VoiceService _voice = new();
    private readonly ChatDatabase _db;
    private readonly AutonomousAgent _agent;
    private readonly AppSettings _settings;
    private readonly ObservableCollection<ChatItemViewModel> _messages = [];

    private CancellationTokenSource? _activeCts;
    private byte[]? _lastScreenshot;

    public MainWindow()
    {
        InitializeComponent();

        _settings = _settingsService.Load();
        _db = AppDatabaseFactory.CreateDefault();
        _agent = new AutonomousAgent(_gemini, _screen, _controller, this, _tts, _db);

        ChatItemsControl.ItemsSource = _messages;
        ApplySettingsToRuntime();
        LoadChatHistory();

        _agent.StatusChanged += msg => Dispatcher.Invoke(() => SetStatus("WORKING", msg));
        _agent.StepLogged += msg => Dispatcher.Invoke(() => AddSystemBubble(msg));
        _agent.ScreenUpdated += frame => Dispatcher.Invoke(() => UpdatePreview(frame));

        _voice.AutoStoppedWithAudio += async wav => await Dispatcher.InvokeAsync(() => HandleVoiceAudioAsync(wav));
        _voice.AudioLevelChanged += rms => Dispatcher.Invoke(() =>
        {
            if (_voice.IsRecording)
            {
                var bars = Math.Min(12, (int)(rms * 120));
                VoiceLevelText.Text = "Listening " + new string('▮', Math.Max(1, bars));
            }
        });
        _voice.WakeWordDetected += () => Dispatcher.Invoke(() =>
        {
            if (!_voice.IsRecording && _activeCts is null)
            {
                SetStatus("LISTENING", "Wake word 'Hey Mani' detected!");
                StartMicCapture();
            }
        });

        Loaded += (_, _) =>
        {
            if (Resources["OrbSpinStoryboard"] is Storyboard sb) sb.Begin();
            InputBox.Focus();
            if (string.IsNullOrWhiteSpace(_creds.LoadApiKey()))
            {
                AddSystemBubble("Welcome to MANI SKY AI! Click '⚙ Settings' to save your Gemini API key securely in Windows Credential Manager.");
            }
        };

        Closing += (_, _) =>
        {
            _activeCts?.Cancel();
            _voice.Dispose();
            _tts.Dispose();
            _gemini.Dispose();
        };
    }

    private void ApplySettingsToRuntime()
    {
        ModelBadgeText.Text = _settings.Model;
        _tts.Enabled = _settings.TtsEnabled;
        _tts.Rate = _settings.SpeechRate;
        _tts.PreferredVoice = _settings.VoiceName;
        PreviewCard.Visibility = _settings.ShowScreenPreview ? Visibility.Visible : Visibility.Collapsed;
        _voice.SetWakeWordEnabled(_settings.WakeWordEnabled, _settings.WakeWord);
        ThemeService.Apply(_settings.Theme);
    }

    private void LoadChatHistory()
    {
        _messages.Clear();
        var history = _db.GetMessages("default", 50);
        if (history.Count == 0)
        {
            _messages.Add(new ChatItemViewModel
            {
                Role = "assistant",
                Content = "Namaste! I'm MANI SKY AI. Speak or type in Telugu or English — I can chat, analyze your screen, and control Windows apps, files, and browsers."
            });
            return;
        }
        foreach (var m in history)
        {
            _messages.Add(new ChatItemViewModel
            {
                Role = m.Role,
                Content = m.Content,
                TimeLabel = m.TimestampUtc.ToLocalTime().ToString("HH:mm")
            });
        }
        ScrollToBottom();
    }

    private void AddSystemBubble(string text)
    {
        _messages.Add(new ChatItemViewModel { Role = "system", Content = SafetyGuard.RedactSecrets(text) });
        ScrollToBottom();
    }

    private void ScrollToBottom() => ChatScroll.ScrollToEnd();

    private void SetStatus(string orbState, string message)
    {
        OrbStateText.Text = orbState;
        LiveStatusText.Text = SafetyGuard.RedactSecrets(message);
    }

    private void UpdatePreview(ScreenFrame frame)
    {
        _lastScreenshot = frame.JpegBytes;
        ScreenPreviewImg.Source = ScreenCaptureService.ToBitmapImage(frame.JpegBytes);
        ScreenResText.Text = $"{frame.Width}×{frame.Height}";
        NoPreviewText.Visibility = Visibility.Collapsed;
    }

    public Task<bool> ConfirmAsync(string title, string message, CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<bool>();
        Dispatcher.Invoke(() =>
        {
            var dlg = new ConfirmDialog(title, message) { Owner = this };
            tcs.TrySetResult(dlg.ShowDialog() == true);
        });
        return tcs.Task;
    }

    private async Task SendPromptAsync(string prompt)
    {
        var text = (prompt ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(text)) return;

        var apiKey = _creds.LoadApiKey();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            OnOpenSettings(this, new RoutedEventArgs());
            return;
        }

        // Cancel any previous run safely
        _activeCts?.Cancel();
        _activeCts = new CancellationTokenSource();
        var ct = _activeCts.Token;

        InputBox.Clear();
        StopBtn.IsEnabled = true;
        SendBtn.IsEnabled = false;

        var lang = SafetyGuard.DetectLanguage(text, _settings.Language);
        var userMsg = new ChatMessage { Role = "user", Content = text, Language = lang };
        _db.AddMessage(userMsg);
        _messages.Add(new ChatItemViewModel { Role = "user", Content = text });
        ScrollToBottom();

        try
        {
            var runAsAgent = AutoModeCheck.IsChecked == true && ActionParser.LooksLikeAutomationCommand(text);
            if (runAsAgent)
            {
                SetStatus("EXECUTING", "Autonomous Windows task running...");
                var summary = await _agent.RunTaskAsync(apiKey, _settings, text, ct);
                var botMsg = new ChatMessage { Role = "assistant", Content = summary, Language = lang };
                _db.AddMessage(botMsg);
                _messages.Add(new ChatItemViewModel { Role = "assistant", Content = summary });
                ScrollToBottom();
            }
            else
            {
                byte[]? shot = null;
                if (AttachScreenCheck.IsChecked == true)
                {
                    var frame = _screen.Capture(maxWidth: 1280, jpegQuality: 78);
                    UpdatePreview(frame);
                    shot = frame.JpegBytes;
                }

                SetStatus("STREAMING", $"Streaming reply ({_settings.Model})...");
                var assistantVm = new ChatItemViewModel { Role = "assistant", Content = "" };
                _messages.Add(assistantVm);

                var full = new StringBuilder();
                var history = _db.GetMessages("default", 16);
                await foreach (var chunk in _gemini.StreamChatAsync(apiKey, _settings.Model, history, text, _settings.Language, shot, ct))
                {
                    full.Append(chunk);
                    assistantVm.Content = full.ToString();
                    ScrollToBottom();
                }

                var finalReply = full.ToString().Trim();
                if (string.IsNullOrEmpty(finalReply)) finalReply = "Done.";
                assistantVm.Content = finalReply;
                _db.AddMessage(new ChatMessage { Role = "assistant", Content = finalReply, Language = lang });
                if (_settings.TtsEnabled) _tts.Speak(finalReply, lang);
            }
            SetStatus("ONLINE • READY", "Ready for next command.");
        }
        catch (OperationCanceledException)
        {
            AddSystemBubble("Task stopped by user.");
            SetStatus("STOPPED", "Emergency stop triggered.");
        }
        catch (Exception ex)
        {
            var safeErr = SafetyGuard.RedactSecrets(ex.Message);
            AddSystemBubble($"Error: {safeErr}");
            SetStatus("ERROR", safeErr);
        }
        finally
        {
            StopBtn.IsEnabled = false;
            SendBtn.IsEnabled = true;
            _activeCts?.Dispose();
            _activeCts = null;
        }
    }

    private void StartMicCapture()
    {
        try
        {
            _tts.Stop();
            _voice.StartRecording(enableVadAutoStop: true);
            MicBtn.Content = "⏹";
            MicBtn.SetResourceReference(BackgroundProperty, "DangerBrush");
            SetStatus("LISTENING", "Speak in Telugu or English...");
        }
        catch (Exception ex)
        {
            SetStatus("MIC ERROR", ex.Message);
            AddSystemBubble($"Microphone error: {ex.Message}");
        }
    }

    private async Task HandleVoiceAudioAsync(byte[] wavBytes)
    {
        MicBtn.Content = "🎤";
        MicBtn.SetResourceReference(BackgroundProperty, "SurfaceElevatedBrush");
        VoiceLevelText.Text = "";

        if (wavBytes.Length == 0)
        {
            SetStatus("ONLINE • READY", "No audio captured.");
            return;
        }

        var apiKey = _creds.LoadApiKey();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            AddSystemBubble("Add your Gemini API key in Settings to use Telugu/English voice transcription.");
            return;
        }

        try
        {
            SetStatus("TRANSCRIBING", "Transcribing voice with Gemini...");
            var transcript = await _gemini.TranscribeAudioAsync(apiKey, _settings.Model, wavBytes, _settings.Language);
            if (string.IsNullOrWhiteSpace(transcript))
            {
                SetStatus("ONLINE • READY", "Could not detect speech. Try again.");
                return;
            }
            InputBox.Text = transcript;
            await SendPromptAsync(transcript);
        }
        catch (Exception ex)
        {
            var safeErr = SafetyGuard.RedactSecrets(ex.Message);
            AddSystemBubble($"Voice transcription error: {safeErr}");
            SetStatus("ERROR", safeErr);
        }
    }

    private async void OnMicClicked(object sender, RoutedEventArgs e)
    {
        if (_voice.IsRecording)
        {
            var wav = _voice.StopRecording();
            await HandleVoiceAudioAsync(wav);
        }
        else
        {
            StartMicCapture();
        }
    }

    private async void OnSendClicked(object sender, RoutedEventArgs e) => await SendPromptAsync(InputBox.Text);

    private async void OnInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            await SendPromptAsync(InputBox.Text);
        }
        else if (e.Key == Key.Escape && _activeCts is not null)
        {
            OnEmergencyStop(sender, e);
        }
    }

    private void OnEmergencyStop(object sender, RoutedEventArgs e)
    {
        _activeCts?.Cancel();
        _tts.Stop();
        if (_voice.IsRecording) _voice.StopRecording();
        SetStatus("STOPPED", "Emergency STOP activated.");
    }

    private void OnStopSpeaking(object sender, RoutedEventArgs e)
    {
        _tts.Stop();
        SetStatus("ONLINE • READY", "Speech stopped.");
    }

    private void OnCaptureScreen(object sender, RoutedEventArgs e)
    {
        try
        {
            var frame = _screen.Capture(maxWidth: 1280, jpegQuality: 80);
            UpdatePreview(frame);
            AttachScreenCheck.IsChecked = true;
            SetStatus("SCREEN CAPTURED", $"Captured {frame.Width}×{frame.Height} screenshot.");
        }
        catch (Exception ex)
        {
            AddSystemBubble($"Screen capture failed: {ex.Message}");
        }
    }

    private void OnOpenSettings(object sender, RoutedEventArgs e)
    {
        var win = new SettingsWindow(_settings, _creds, _settingsService, _gemini, _tts) { Owner = this };
        if (win.ShowDialog() == true)
        {
            ApplySettingsToRuntime();
            SetStatus("ONLINE • READY", $"Settings saved • {_settings.Model}");
        }
    }

    private void OnClearChat(object sender, RoutedEventArgs e)
    {
        _db.ClearSession("default");
        LoadChatHistory();
        SetStatus("ONLINE • READY", "Chat history cleared.");
    }

    // Quick task buttons
    private async void OnQuickChrome(object sender, RoutedEventArgs e) => await SendPromptAsync("Open Chrome and search for Android Studio.");
    private async void OnQuickDownloads(object sender, RoutedEventArgs e) => await SendPromptAsync("నా Downloads folder ఓపెన్ చేసి PDF files చూపించు.");
    private async void OnQuickNotepad(object sender, RoutedEventArgs e) => await SendPromptAsync("Open Notepad and type Hello World.");
    private async void OnQuickVsCode(object sender, RoutedEventArgs e) => await SendPromptAsync("Open VS Code.");

    // Custom Titlebar window chrome
    private void OnTitleBarDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) OnMaximize(sender, e);
        else if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
