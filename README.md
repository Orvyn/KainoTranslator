# KainoTranslator 3.0

**English** · [Русский](README.ru.md) · [日本語](README.ja.md) · [Deutsch](README.de.md) · [Polski](README.pl.md)

KainoTranslator reads text from games and other Windows apps and displays the translation in a separate window or over the original text. The interface is available in English and Russian.

## Quick start

Windows 10 (1809+) / Windows 11 · x64 · [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/8.0)

1. Extract the entire Win64 archive. Run `KainoTranslator.exe` and double-click its tray icon to open settings.
2. In Translation, select the source language, target language and service. Install the Windows OCR component for the source language. Save your changes.
3. Run the game in windowed or borderless mode. Press `Ctrl+Shift+A` and drag around the text.

> **By default, selecting the main area starts translation and sends recognized text to Google. To change this, choose another service or disable automatic translation and save before selecting an area.**

| ⌨ | Default shortcuts |
| --- | --- |
| `Ctrl+Shift+O` | Open settings |
| `Ctrl+Shift+A` | Select the main area |
| `Ctrl+Shift+S` | Start or stop live translation |
| `Ctrl+Shift+D` | Translate a selection once |
| `Ctrl+Shift+R` | Read and translate the current area again |
| `F8` | Hold to show the original |
| `Space` | Dismiss a one-time translation |

In Hotkeys, assign a shortcut for history and a trigger for translation at the pointer. Neither is set by default. The last two actions each use a single key. The game also receives these keystrokes. Backspace clears a binding. You can disable dismissal by click or key in Appearance.

## Game profiles and capture

In Game, create a profile and use **Choose window** to link it to a process. Save and close settings for automatic profile switching. Live capture pauses while the linked window is inactive. Switching profiles does not start a stopped translation.

Select the main area, an optional speaker name area and up to seven extra areas. **Check text** shows a local OCR preview without sending the sample for translation. Profiles store areas, languages, appearance, game description, glossary and OCR corrections. Engine choices and credentials are shared.

## Text recognition

- **Windows OCR** — finds the text block nearest the pointer automatically. If the language is missing, check its optional Windows features.
- **Tesseract** — place the required [language files](https://github.com/tesseract-ocr/tessdata_fast) in `tessdata` beside the executable.
- **EasyOCR** — run `python -m pip install easyocr` and select that Python interpreter in Other. Models may download on first use. For both EasyOCR and Tesseract, set the pointer capture width and height in Game.

## Translation and glossary

Google works without a key by default. DeepL requires an API key, Yandex a key and folder ID, and Papago a client ID and secret. For OpenAI-compatible services, select a model. Use HTTPS for remote servers. A local endpoint can use `http://localhost:1234/v1`. Each new text block may incur a separate charge.

In Glossary, enter a unique source term per row. Leave the translation blank to keep the original spelling. Notes guide AI translations. With context enabled, the model can also use up to three previous lines. JSON export includes terms and notes only. Import creates a new profile.

## Appearance

Select the separate window in Appearance and enable Preview to try styles offline. The speaker name has its own color (`#FFD166` by default) and shares the dialogue outline or shadow.

Replacing text in place requires Windows OCR and a translation window that Windows can exclude from capture. The app falls back to a panel if necessary. If capture is black, switch out of exclusive fullscreen.

## History

Open history from the tray to review the last 50 results held in memory. Retry a translation without taking another screenshot. Close settings to save an exact OCR correction or add a glossary term. Clearing history also clears AI context.

## Updating

Exit the previous version from the tray and back up `%APPDATA%\KainoTranslator` securely. Older settings may contain plain text keys. Version 3.0 protects saved keys and the proxy list with Windows DPAPI for the current user. Older versions cannot read these protected values. Keep `settings.json` private.

## Building from source

Install the .NET 8 SDK on Windows. In the source archive, run `build.bat` to create the `publish` folder. Use `test.bat` for core tests and `test-ui.bat` for UI tests.

---

Russian guide and release notes · [START_RU.txt](START_RU.txt) · [HTML](KainoTranslator_3.0_Changelog_RU.html) · [Markdown](PATCHNOTES.md)
