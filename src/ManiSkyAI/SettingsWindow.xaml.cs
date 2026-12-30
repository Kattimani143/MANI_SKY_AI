using System.Windows;
using System.Windows.Input;
using ManiSkyAI.Core.AI;
using ManiSkyAI.Core.Models;
using ManiSkyAI.Services;
using ManiSkyAI.Voice;

namespace ManiSkyAI;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly CredentialManagerService _creds;
    private readonly SettingsService _settingsService;
    private readonly GeminiRestClient _gemini;
    private bool _keyVisible;

    public SettingsWindow(
        AppSettings settings,
        CredentialManagerService creds,
        SettingsService settingsService,
        GeminiRestClient gemini,
        TtsService tts)
    {
        InitializeComponent();
        _settings = settings;
        _creds = creds;
        _settingsService = settingsService;
        _gemini = gemini;

        // Populate combos
        foreach (var m in AppSettings.SupportedModels)
            ModelCombo.Items.Add(m);
        ModelCombo.Text = settings.Model;

        LanguageCombo.ItemsSource = Enum.GetValues<LanguagePreference>();
        LanguageCombo.SelectedItem = settings.Language;

        ThemeCombo.ItemsSource = Enum.GetValues<AppTheme>();
        ThemeCombo.SelectedItem = settings.Theme;

        VoiceCombo.Items.Add("(Auto - match language)");
        foreach (var v in tts.GetInstalledVoices())
            VoiceCombo.Items.Add(v);
        VoiceCombo.SelectedItem = string.IsNullOrWhiteSpace(settings.VoiceName)
            ? "(Auto - match language)"
            : settings.VoiceName;
        if (VoiceCombo.SelectedIndex < 0) VoiceCombo.SelectedIndex = 0;

        ApiKeyBox.Password = creds.LoadApiKey();
        MaxStepsBox.Text = settings.MaxAutonomousSteps.ToString();
        SpeedSlider.Value = settings.SpeechRate;
        SpeedValText.Text = settings.SpeechRate.ToString();
        TtsCheck.IsChecked = settings.TtsEnabled;
        WakeCheck.IsChecked = settings.WakeWordEnabled;
        MouseKbCheck.IsChecked = settings.AllowMouseKeyboardControl;
        FilesCheck.IsChecked = settings.AllowFileControl;
        AppsCheck.IsChecked = settings.AllowAppAndBrowserControl;
        ConfirmCheck.IsChecked = settings.RequireConfirmForRiskyActions;
        PreviewCheck.IsChecked = settings.ShowScreenPreview;
        StartupCheck.IsChecked = settings.LaunchAtStartup;
    }

    private string CurrentApiKey =>
        _keyVisible ? ApiKeyVisibleBox.Text.Trim() : ApiKeyBox.Password.Trim();

    private void OnDragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void OnToggleKey(object sender, RoutedEventArgs e)
    {
        if (!_keyVisible)
        {
            ApiKeyVisibleBox.Text = ApiKeyBox.Password;
            ApiKeyBox.Visibility = Visibility.Collapsed;
            ApiKeyVisibleBox.Visibility = Visibility.Visible;
            ToggleKeyBtn.Content = "Hide";
            _keyVisible = true;
        }
        else
        {
            ApiKeyBox.Password = ApiKeyVisibleBox.Text;
            ApiKeyVisibleBox.Visibility = Visibility.Collapsed;
            ApiKeyBox.Visibility = Visibility.Visible;
            ToggleKeyBtn.Content = "Show";
            _keyVisible = false;
        }
    }

    private void OnSpeedChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (SpeedValText is not null)
            SpeedValText.Text = ((int)Math.Round(e.NewValue)).ToString();
    }

    private async void OnTestKey(object sender, RoutedEventArgs e)
    {
        var key = CurrentApiKey;
        var model = string.IsNullOrWhiteSpace(ModelCombo.Text) ? AppSettings.SupportedModels[0] : ModelCombo.Text.Trim();
        if (string.IsNullOrEmpty(key))
        {
            TestResultText.Text = "Please paste a Gemini API key first.";
            TestResultText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarningBrush");
            return;
        }

        TestKeyBtn.IsEnabled = false;
        TestResultText.Text = "Testing Gemini HTTPS REST connection...";
        TestResultText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "WarningBrush");

        try
        {
            var reply = await _gemini.TestConnectionAsync(key, model);
            TestResultText.Text = $"Success ({model}): {reply}";
            TestResultText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SuccessBrush");
        }
        catch (Exception ex)
        {
            TestResultText.Text = ex.Message;
            TestResultText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "DangerBrush");
        }
        finally
        {
            TestKeyBtn.IsEnabled = true;
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        _creds.SaveApiKey(CurrentApiKey);

        _settings.Model = string.IsNullOrWhiteSpace(ModelCombo.Text) ? AppSettings.SupportedModels[0] : ModelCombo.Text.Trim();
        if (LanguageCombo.SelectedItem is LanguagePreference lang) _settings.Language = lang;
        if (ThemeCombo.SelectedItem is AppTheme theme) _settings.Theme = theme;

        var selectedVoice = VoiceCombo.SelectedItem?.ToString() ?? "";
        _settings.VoiceName = selectedVoice.StartsWith("(Auto", StringComparison.Ordinal) ? "" : selectedVoice;

        _settings.SpeechRate = (int)Math.Round(SpeedSlider.Value);
        _settings.MaxAutonomousSteps = int.TryParse(MaxStepsBox.Text, out var ms) ? Math.Clamp(ms, 1, 50) : 20;
        _settings.TtsEnabled = TtsCheck.IsChecked == true;
        _settings.WakeWordEnabled = WakeCheck.IsChecked == true;
        _settings.AllowMouseKeyboardControl = MouseKbCheck.IsChecked == true;
        _settings.AllowFileControl = FilesCheck.IsChecked == true;
        _settings.AllowAppAndBrowserControl = AppsCheck.IsChecked == true;
        _settings.RequireConfirmForRiskyActions = ConfirmCheck.IsChecked == true;
        _settings.ShowScreenPreview = PreviewCheck.IsChecked == true;
        _settings.LaunchAtStartup = StartupCheck.IsChecked == true;

        _settingsService.Save(_settings);
        ThemeService.Apply(_settings.Theme);

        DialogResult = true;
        Close();
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
