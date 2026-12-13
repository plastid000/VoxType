<div align="center">

<img src="assets/logo/png/voxtype-logo-dark-bg.png" alt="VoxType: hold a hotkey, speak, release. Bangla and English voice typing for Windows." width="70%">

<br>

[![Release](https://img.shields.io/badge/release-v1.1.0-39FF88?style=flat-square&labelColor=0D110F)](https://github.com/plastid000/VoxType/releases)
[![Platform](https://img.shields.io/badge/Windows-10%20%7C%2011-39FF88?style=flat-square&labelColor=0D110F)](#-start-speaking)
[![.NET](https://img.shields.io/badge/.NET-10%20LTS-39FF88?style=flat-square&labelColor=0D110F)](https://dotnet.microsoft.com/)
[![License](https://img.shields.io/badge/license-MIT-39FF88?style=flat-square&labelColor=0D110F)](LICENSE)

### [⬇ Download the latest release](https://github.com/plastid000/VoxType/releases/latest)

[Two keys](#-two-keys-two-languages) · [Signal path](#-the-signal-path) · [Tour](#-tour) · [Start](#-start-speaking) · [Privacy](#-where-your-voice-goes)

</div>

<br>

> **Your phone lets you talk instead of type. Your laptop should too.**
>
> VoxType is a native Windows utility that writes what you say **at your cursor, in virtually any text field**: VS Code, Word, Chrome, Notepad, Discord. No browser tab to stay in, no account, no subscription.

<br>

## 🎹 Two keys, two languages

No language menu to open. **Your right hand picks the language.**

<table>
<tr>
<td width="50%" align="center">

### English

<kbd>Win</kbd> + <kbd>Right Ctrl</kbd>

*"Schedule the review for Thursday."*

</td>
<td width="50%" align="center">

### বাংলা

<kbd>Win</kbd> + <kbd>Right Alt</kbd>

*"বৃহস্পতিবার রিভিউটা রাখুন।"*

</td>
</tr>
</table>

<div align="center">

**Hold** to talk &nbsp;→&nbsp; **Speak** naturally &nbsp;→&nbsp; **Release** to type

</div>

Holding <kbd>Win</kbd> won't pop open the Start Menu; a low-level keyboard hook takes care of that.

<br>

## 📡 The signal path

**Online when it can be. Offline when it has to be.** In Hybrid Mode, VoxType tries Gemini first and falls back to a local Whisper model if you're offline, have no API key, or the request fails.

```mermaid
flowchart LR
    A([🎙️ Your voice]) --> B[16 kHz capture<br>+ normalization]
    B --> C{Hybrid Mode on<br>and API reachable?}
    C -- yes --> D[☁️ Gemini]
    C -- no --> E[💻 Local Whisper]
    D -. on error .-> E
    D --> F([⌨️ Text at your cursor])
    E --> F

    classDef key fill:#39FF88,stroke:#39FF88,color:#06291A
    classDef box fill:#161B19,stroke:#39FF88,color:#E8ECEA
    class A,F key
    class B,C,D,E box
```

| | ☁️ Online | 💻 Offline |
|:--|:--|:--|
| **Engine** | `gemini-3.5-transcribe`, backed up by `gemini-3.6-flash` | Whisper.net (whisper.cpp) |
| **English** | API Key 1 | `ggml-en.bin` |
| **Bangla** | API Key 2, then Key 1 | `ggml-bn.bin` |
| **Needs** | Internet + your own Gemini key | A one-time model download |

<br>

## 🧭 What's inside

| | |
|:--|:--|
| **💊 Floating pill** | A small status capsule that never steals focus from the app you're typing in |
| **🧙 Setup wizard** | Six guided steps with a live mic test and API key setup |
| **📦 Model Center** | Download, pause, resume, and SHA-256 verify offline models |
| **🎚️ Mic meter** | Live 24-segment level display |
| **🗂️ History** | Searchable master-detail view, stored locally in SQLite |
| **🔄 Updater** | Checks GitHub Releases at startup and tells you when there's a new version |

<br>

## 🖼 Tour

<table>
<tr>
<td width="50%"><img src="assets/screenshots/home.png" alt="Home dashboard"><br><sub><b>Home</b>: your workspace at a glance</sub></td>
<td width="50%"><img src="assets/screenshots/voice_studio.png" alt="Voice Studio"><br><sub><b>Voice Studio</b></sub></td>
</tr>
<tr>
<td><img src="assets/screenshots/language_ai.png" alt="Language and AI settings"><br><sub><b>Language & AI</b>: keys and routing</sub></td>
<td><img src="assets/screenshots/microphone.png" alt="Microphone meter"><br><sub><b>Microphone</b>: check your input level</sub></td>
</tr>
</table>

<details>
<summary><b>More screens</b>: Model Center, History, Settings, About</summary>
<br>
<table>
<tr>
<td width="50%"><img src="assets/screenshots/language%20model%20center.png" alt="Model Center"><br><sub><b>Model Center</b></sub></td>
<td width="50%"><img src="assets/screenshots/history.png" alt="Dictation history"><br><sub><b>History</b></sub></td>
</tr>
<tr>
<td><img src="assets/screenshots/settings.png" alt="Settings"><br><sub><b>Settings</b></sub></td>
<td><img src="assets/screenshots/about.png" alt="About and updates"><br><sub><b>About</b></sub></td>
</tr>
</table>
</details>

<br>

## 🚀 Start speaking

### Just want to use it?

1. Download the latest build from **[Releases](https://github.com/plastid000/VoxType/releases/latest)**. Standalone builds are self-contained, so you don't need to install .NET.
2. Follow the setup wizard.
3. Click into any text field, hold <kbd>Win</kbd> + <kbd>Right Ctrl</kbd>, and talk.

### Offline models

Get them from **Model Center** inside the app, or place them manually:

```text
VoxType/
└── models_bin/
    ├── ggml-en.bin   # English: Whisper Medium EN, Q5_0
    └── ggml-bn.bin   # Bangla: BengaliAI / Whisper
```

### Gemini API keys (optional)

Add them under **Language & AI** or in the setup wizard. They're encrypted on your PC with Windows DPAPI.

- **Key 1**: English, and the shared default
- **Key 2**: optional, used for Bangla. Gemini limits are applied per Google Cloud project, so a second key adds quota only if it comes from a different project.

<details>
<summary>Use an environment variable instead</summary>
<br>

```powershell
[Environment]::SetEnvironmentVariable("GEMINI_API_KEY", "YOUR_GEMINI_API_KEY", "User")
```

Environment variables are stored as plain text. Use the in-app fields if you want the key encrypted.

</details>

<details>
<summary><b>Build from source</b> (requires the .NET 10 SDK)</summary>
<br>

```powershell
git clone https://github.com/plastid000/VoxType.git
cd VoxType
dotnet build
dotnet run
```

Publish a standalone `.exe`:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -o ".\publish"
```

To build the installer (`VoxTypeSetup.exe`), compile `installer/VoxType.iss` with **Inno Setup**.

</details>

<br>

## 🔐 Where your voice goes

| Situation | What happens |
|:--|:--|
| **Offline, or Hybrid Mode off** | Audio is transcribed on your PC and isn't sent anywhere |
| **Hybrid Mode on and online** | Audio is sent to Google's Gemini API under your own key, subject to Google's terms |
| **Dictation history** | Kept locally in SQLite; you can disable or clear it |
| **API keys saved in the app** | Encrypted with Windows DPAPI for your user account |
| **Telemetry and accounts** | None |

VoxType also contacts GitHub to check for updates.

<br>

## 🛠 Built with

| Layer | Technology |
|:--|:--|
| UI | C# / .NET 10 LTS, WPF |
| Audio | NAudio, 16 kHz mono PCM with peak normalization |
| Speech | Gemini REST API, Whisper.net |
| Windows | `WH_KEYBOARD_LL` hook, `SendInput`, DPAPI, registry startup |
| Data | JSON settings, Microsoft.Data.Sqlite |
| Delivery | Inno Setup, GitHub Actions, GitHub Releases |

<br>

---

<div align="center">

<img src="assets/logo/png/voxtype-logo-dark-bg.png" alt="VoxType icon" width="25%">

**Your voice. Your language. Your control.**

Built by **Hasan Rahat**, <a href="https:facebook.com/TECH.MR.BD">MR Tech BD<br></a>
[Repository](https://github.com/plastid000/VoxType) · [Releases](https://github.com/plastid000/VoxType/releases) · [MIT License](LICENSE)

</div>
