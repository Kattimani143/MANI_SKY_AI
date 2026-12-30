# MANI SKY AI — Windows Desktop AI Agent (C# .NET 8 WPF)

A native **C# .NET 8 WPF** Windows 10/11 desktop AI agent powered by the **Gemini HTTPS REST API** (streaming SSE responses, multimodal vision, Telugu & English voice assistant, SQLite history, Windows Credential Manager, Win32 mouse/keyboard/window control, and Inno Setup installer).

**No Python. No Electron. No browser wrapper.**

---

## Direct Download (Windows 10 / 11 x64)

1. Open **[GitHub Releases](https://github.com/Kattimani143/MANI_SKY_AI/releases/latest)**
2. Download **`MANI_SKY_AI_Setup.exe`** (self-contained — **no Python or .NET runtime required**)
3. Run the installer (creates **Desktop** + **Start Menu** shortcuts and clean uninstaller).
   *(If Windows SmartScreen shows "Windows protected your PC", click **More info → Run anyway**.)*
4. Launch **MANI SKY AI**, click **`⚙ Settings`**, paste your **Gemini API key** from <https://aistudio.google.com/apikey>, click **Test → Save Settings**.

---

## Key Features

- **Futuristic Dark WPF UI** (`MainWindow.xaml`): animated 3D-style glowing AI Orb with orbiting rings, custom titlebar (minimize/maximize/close), Telugu+English font rendering (`Segoe UI` / `Nirmala UI`), live task status, screen monitor preview, quick action buttons, emergency **`■ STOP`**, and **`Stop Speaking`** button.
- **Gemini HTTPS REST + SSE Streaming** (`GeminiRestClient.cs`):
  - Fast token-by-token streaming replies via `:streamGenerateContent?alt=sse`.
  - Automatic **Telugu / English / Tanglish** language matching (or explicit override).
  - Multi-turn conversation memory stored locally in **SQLite** (`%LOCALAPPDATA%\ManiSkyAI\history.db`).
  - Retry with backoff on HTTP `429` / `5xx` and strict API key redaction in all logs/errors.
- **Secure API Key Storage** (`CredentialManagerService.cs`): saved in native **Windows Credential Manager** (`advapi32.dll` `CredWriteW`/`CredReadW`/`CredDeleteW`).
- **Real Windows Control** (`Win32Native.cs`, `WindowsControlService.cs`, `BrowserAutomationService.cs`):
  - DPI-aware mouse move, left/right/double click, scroll, drag & drop.
  - True Unicode keyboard typing (`KEYEVENTF_UNICODE` — supports **Telugu script** natively!), hotkeys, copy, paste, select all.
  - Open/close apps, switch/minimize/maximize windows.
  - Chrome/Edge launch, URL navigation, and Google search.
  - File operations: create folder/file, rename, move, copy, recursive search (e.g., `Downloads` `*.pdf`), read `.txt`/`.md`/`.json`/`.csv`/`.log`/`.xml`/`.docx`/`.pdf`.
- **Voice Assistant** (`VoiceService.cs`, `TtsService.cs`):
  - `NAudio` 16kHz WAV microphone recording with RMS Voice Activity Detection (VAD).
  - **Gemini multimodal audio transcription** for accurate **Telugu** and **English** voice input.
  - Windows `SpeechSynthesizer` voice replies with voice selection, speed slider, and Stop Speaking.
  - Optional offline `"Hey Mani"` wake word via `System.Speech.Recognition`.
- **Autonomous Execution & Safety** (`AutonomousAgent.cs`, `SafetyGuard.cs`):
  - Multi-step Plan → Capture → Decide → Safety Confirm → Execute → Log → Report loop.
  - Mandatory confirmation dialog before deleting files, sending messages/emails, payments/purchases, or elevated admin actions.
  - Permission toggles in Settings for Mouse/Keyboard, File ops, and App/Browser control.
- **3 Live Themes**: Cyber Cyan, Emerald Matrix, Royal Violet.
- **Windows Startup Toggle**: `HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run`.

---

## Project Structure

```
MANI_SKY_AI.sln
├── installer/MANI_SKY_AI.iss
├── .github/workflows/build-mani-sky-ai.yml
├── src/
│   ├── ManiSkyAI.Core/       # Models, Database, AI, Services, Interfaces (net8.0)
│   └── ManiSkyAI/            # WPF Desktop App (net8.0-windows)
│       ├── MainWindow.xaml / .cs
│       ├── SettingsWindow.xaml / .cs
│       ├── ConfirmDialog.xaml / .cs
│       ├── Models/  Services/  AI/  Automation/  Voice/  Database/  Assets/
└── tests/
    └── ManiSkyAI.Tests/      # xUnit automated tests
```

---

## Build From Source (Windows)

```powershell
dotnet restore MANI_SKY_AI.sln
dotnet test tests/ManiSkyAI.Tests/ManiSkyAI.Tests.csproj -c Release
dotnet publish src/ManiSkyAI/ManiSkyAI.csproj -c Release -r win-x64 --self-contained true -o publish
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\MANI_SKY_AI.iss
```
Output installer: `dist_installer\MANI_SKY_AI_Setup.exe`

---

## Verification Scope

- Core logic (`ActionParser`, `SafetyGuard`, `ChatDatabase` SQLite, `FileService` + `.docx`, `GeminiRestClient` SSE streaming + vision JSON + error redaction, `ThemePalette`) is verified by automated xUnit tests on both Linux and `windows-latest` CI.
- Full WPF compilation, self-contained `win-x64` publish, and Inno Setup `MANI_SKY_AI_Setup.exe` packaging are verified on GitHub Actions `windows-latest`.
- Interactive desktop features (real Gemini API calls with your key, live mouse/keyboard actions against desktop apps, microphone audio capture, and Windows SmartScreen install) should be verified on your physical Windows 10/11 PC after installation.
