
<div align="center">

<img src="assets/icon.png" alt="VoxType Logo" width="80" height="80" />

# 🎙️ VoxType `v1.1.0`

### Offline-First & Dual-Key Hybrid Bilingual Voice Typing for Windows

**Bangla 🇧🇩 + English 🇬🇧**

[![.NET](https://img.shields.io/badge/.NET-10.0%20LTS-20A875?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-1A201D?style=for-the-badge&logo=windows&logoColor=20A875)](https://www.microsoft.com/windows)
[![Speech Engine](https://img.shields.io/badge/Engine-Gemini%20ASR%20%2B%20Whisper.net-20A875?style=for-the-badge)](#-architecture--tech-stack)
[![Release](https://img.shields.io/badge/Release-v1.1.0-1A201D?style=for-the-badge)](https://github.com/plastid000/VoxType/releases)
[![License](https://img.shields.io/badge/License-MIT-20A875?style=for-the-badge)](LICENSE)

**Hold a hotkey, speak naturally in English or Bangla, release — and watch crisp text appear directly at your cursor in any Windows app.**

[Why VoxType](#-why-voxtype) •
[Interface Gallery](#-interface-gallery) •
[Shortcuts](#-default-shortcuts) •
[Architecture](#️-architecture--tech-stack) •
[Getting Started](#-getting-started) •
[Roadmap](#️-roadmap)

</div>

---

## ✨ Why VoxType?

Most voice-typing tools for Windows either require a paid cloud subscription, struggle heavily with Bengali conjuncts (**যুক্তবর্ণ**), or lock you inside a single browser tab.

**VoxType** is built from the ground up as a lightweight, native C# / WPF desktop utility that works **system-wide** across VS Code, Notepad, Chrome, Word, Discord, or virtually any text field.

### 🚀 What's New & Key Features (`v1.1.0`)

- **⚡ Instant Push-to-Talk (Hold-to-Talk):**
  Hold your hotkey to speak, release to transcribe and inject. Low-level keyboard hooks prevent accidental Start Menu popups while holding `Win`.

- **🌐 API-First Bilingual Engine with Automatic Local Fallback (`EN` + `BN`):**
  - **Fast Gemini ASR Priority:** Uses `gemini-3.5-transcribe` (dedicated low-latency speech model) as primary and `gemini-3.6-flash` (`thinkingBudget: 0`) as backup when online and Hybrid Mode is active.
  - **Dual Gemini API Key Routing:** Add **Key 1** (English / shared default) and an optional **Key 2** (dedicated Bangla quota) to double free-tier usage limits.
  - **100% Offline Fallback:** Automatically switches to local `Whisper.net` models (`ggml-en.bin` and `ggml-bn.bin`) whenever offline, unconfigured, or on API error.

- **🎛️ 8-Page "Acoustic Intelligence" Dashboard:**
  Dedicated dark green-monochrome workspace covering:
  - Home
  - Voice Studio
  - Language & AI
  - Microphone (live 24-segment LED meter)
  - Model Center (download, pause/resume & SHA-256 verification)
  - Master–Detail History
  - Settings
  - About

- **🧙 6-Step Setup Wizard & Non-Activating Floating Pill:**
  Guided first-run setup (re-runnable from Settings) with live microphone testing and API key setup, paired with a `WS_EX_NOACTIVATE` floating capsule that never steals window focus.

- **🔄 Automatic GitHub Release Updater:**
  Checks `plastid000/VoxType` on startup and displays a themed update dialog whenever a new release is available.

- **🔒 Privacy & DPAPI Key Protection:**
  Zero telemetry, zero accounts, local SQLite history, and Windows **DPAPI** (`ProtectedData`) encryption for saved API keys.

---

## 📸 Interface Gallery

<details open>
<summary><strong>Core Workspace & Live Audio</strong> — Home, Voice Studio, Language & AI, Microphone</summary>

<br>

| Home Dashboard | Voice Studio |
|:---:|:---:|
| ![Home Dashboard](assets/screenshots/home.png) | ![Voice Studio](assets/screenshots/voice_studio.png) |

| Language & AI Routing | 24-Segment Microphone Meter |
|:---:|:---:|
| ![Language & AI](assets/screenshots/language_ai.png) | ![Microphone](assets/screenshots/microphone.png) |

</details>

<details open>
<summary><strong>Models, History & System</strong> — Model Center, History, Settings, About</summary>

<br>

| Model Center | Master–Detail History |
|:---:|:---:|
| ![Model Center](assets/screenshots/language%20model%20center.png) | ![History](assets/screenshots/history.png) |

| Settings | About & Auto-Updater |
|:---:|:---:|
| ![Settings](assets/screenshots/settings.png) | ![About](assets/screenshots/about.png) |

</details>

---

## ⌨️ Default Shortcuts

| Action | Shortcut (Hold & Release) | Execution Pipeline |
|:---|:---:|:---|
| **Bangla / Banglish (`BN`)** | `Win` + `Right Alt` | Gemini Hybrid (Key 2 → Key 1) ➜ Offline `ggml-bn.bin` fallback |
| **English Dictation (`EN`)** | `Win` + `Right Ctrl` | Gemini Hybrid (Key 1) ➜ Offline `ggml-en.bin` fallback |

> **Note:** Powered by a low-level Windows keyboard hook (`WH_KEYBOARD_LL`) with Start Menu suppression, so holding `Win` never triggers the Start Menu.

---

## 🛠️ Architecture & Tech Stack

### Speech Processing Pipeline

```text
 [Win + RCtrl / RAlt]
          │
          ▼
  NAudio (16 kHz Mono PCM
     + Peak Normalization)
          │
          ▼
  ┌─────────────────────────────┐
  │       Hybrid Mode ON        │
  │                             │
  │ Key 1 → English             │
  │ Key 2 → Bangla              │
  └──────────────┬──────────────┘
                 │
                 ▼
       Gemini API (Online)
       ┌─────────────────────┐
       │ gemini-3.5-transcribe│
       │ gemini-3.6-flash     │
       └──────────┬──────────┘
                  │
          API Unavailable /
          Hybrid Mode OFF
                  │
                  ▼
          Local Whisper.net
          ┌─────────────────┐
          │ ggml-en.bin     │
          │ ggml-bn.bin     │
          └────────┬────────┘
                   │
                   ▼
          Win32 SendInput
                   │
                   ▼
           SQLite History
```

### Technology Stack

| Layer | Technology |
|:---|:---|
| **Framework & UI** | C# / .NET 10 LTS, WPF (XAML — Acoustic Intelligence Theme) |
| **Audio Capture** | NAudio (16 kHz Mono PCM + Peak Normalization + Live Level Events) |
| **Online Hybrid ASR** | Google Gemini REST API (`gemini-3.5-transcribe` & `gemini-3.6-flash`) |
| **Offline Speech Engine** | Whisper.net (whisper.cpp native bindings) |
| **Credential Security** | Windows DPAPI (`ProtectedData` — CurrentUser scope) |
| **Windows Integration** | Win32 `WH_KEYBOARD_LL` Hook, `SendInput` API & Registry Startup |
| **Local Storage & Updates** | JSON Settings, Microsoft.Data.Sqlite History & GitHub Releases API |

---

## 📦 Getting Started

### Prerequisites

- Windows 10 or Windows 11 (64-bit).
- .NET 10 SDK (only required if building from source; standalone `.exe` releases are self-contained).

### 1. Clone the Repository

```powershell
git clone https://github.com/plastid000/VoxType.git
cd VoxType
```

### 2. Offline Speech Models

Model binaries are excluded from Git to keep the repository lightweight.

You can download and verify them directly inside the app's **Model Center**, or place them manually inside `models_bin/`:

```text
VoxType/
└── models_bin/
    ├── ggml-en.bin   # English offline model (Whisper Medium EN Q5_0)
    └── ggml-bn.bin   # Bangla offline fallback model (BengaliAI / Whisper)
```

### 3. (Optional) Configure Dual Gemini API Keys

Open **Language & AI** (or the Setup Wizard) to save:

- **Primary Key 1:** English / Shared.
- **Secondary Key 2:** Dedicated Bangla quota (optional).

Keys are encrypted locally using Windows DPAPI.

Alternatively, set an environment variable:

```powershell
[Environment]::SetEnvironmentVariable(
    "GEMINI_API_KEY",
    "YOUR_GEMINI_API_KEY",
    "User"
)
```

### 4. Build & Run

```powershell
dotnet build
dotnet run
```

### 5. Publish Standalone Release `.exe`

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -o ".\publish"
```

To build the Windows installer (`VoxTypeSetup.exe`), compile `installer/VoxType.iss` using **Inno Setup**.

---

## 🗺️ Roadmap

- [x] Low-level Push-to-Talk global hotkeys (`Win + RCtrl` / `Win + RAlt`)
- [x] Offline English & Bangla dictation (Whisper.net + Peak Audio Normalization)
- [x] API-first Hybrid mode (`gemini-3.5-transcribe` + `gemini-3.6-flash`) with Dual API Key routing & automatic offline fallback
- [x] Non-activating Floating Voice Pill (`WS_EX_NOACTIVATE`) & System Tray mode
- [x] 8-Page Acoustic Intelligence Dashboard (Home, Voice Studio, Language & AI, Microphone, Model Center, History, Settings, About)
- [x] In-app model downloader (pause/resume + SHA-256 verify) & 24-segment microphone meter
- [x] 6-Step Setup Wizard & automatic GitHub Releases update checker
- [x] Windows Installer (`installer/VoxType.iss`) & GitHub Actions CI/CD release pipeline

---

## 🔐 Privacy & Security

### Offline Capable
Both English and Bangla work completely offline using local models inside `models_bin/`.

### Encrypted API Keys
Keys entered in the dashboard or wizard are encrypted via Windows DPAPI (`ProtectedData`) and never committed to source control.

### Local History Control
Dictation history is stored locally in SQLite and can be disabled or cleared anytime from Settings or History.

---

## 👨‍💻 Author & License

**Built with ❤️ by Hasan Rahat — MR Tech BD**

[GitHub Repository](https://github.com/plastid000/VoxType) · [Releases](https://github.com/plastid000/VoxType/releases)

This project is open-source and licensed under the **MIT License** — see the [LICENSE](LICENSE) file for details.

---

<div align="center">

**🎙️ VoxType — Your Voice. Your Language. Your Control.**

*Made with ❤️ for seamless bilingual voice typing.*

</div>
