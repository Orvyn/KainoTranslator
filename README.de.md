# KainoTranslator 3.0

[English](README.md) · [Русский](README.ru.md) · [日本語](README.ja.md) · **Deutsch** · [Polski](README.pl.md)

KainoTranslator erkennt Text in Spielen und anderen Windows-Anwendungen und zeigt die Übersetzung in einem eigenen Fenster oder direkt über dem Original an. Die Oberfläche ist auf Englisch und Russisch verfügbar. Die folgenden Bezeichnungen stammen aus der englischen Oberfläche.

## Schnellstart

Windows 10 (1809+) / Windows 11 · x64 · [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/8.0)

1. Entpacken Sie das gesamte Win64-Archiv und starten Sie `KainoTranslator.exe`. Ein Doppelklick auf das Symbol im Infobereich öffnet die Einstellungen.
2. Wählen Sie unter „Translation“ Ausgangssprache, Zielsprache und Dienst. Installieren Sie die Windows-Texterkennung für die Ausgangssprache und speichern Sie die Einstellungen.
3. Starten Sie das Spiel im Fenstermodus mit oder ohne Rahmen. Drücken Sie `Ctrl+Shift+A` und ziehen Sie einen Rahmen um den Text.

> **Standardmäßig startet die Übersetzung nach der Auswahl des Hauptbereichs und sendet den erkannten Text an Google. Wählen Sie bei Bedarf vor der Auswahl einen anderen Dienst oder deaktivieren Sie den automatischen Übersetzungsstart. Speichern Sie die Änderungen.**

| ⌨ | Standardbelegung |
| --- | --- |
| `Ctrl+Shift+O` | Einstellungen öffnen |
| `Ctrl+Shift+A` | Hauptbereich auswählen |
| `Ctrl+Shift+S` | Laufende Übersetzung starten oder stoppen |
| `Ctrl+Shift+D` | Auswahl einmal übersetzen |
| `Ctrl+Shift+R` | Aktuellen Bereich erneut erkennen und übersetzen |
| `F8` | Gedrückt halten, um das Original zu sehen |
| `Space` | Einmalige Übersetzung schließen |

Unter „Hotkeys“ können Sie den Verlauf und die Übersetzung am Mauszeiger mit Tasten belegen. Beide sind anfangs unbelegt. Die letzten beiden Aktionen in der Tabelle verwenden jeweils eine einzelne Taste. Diese Eingaben erreichen auch das Spiel. Die Rücktaste löscht eine Belegung. Unter „Appearance“ lässt sich das Schließen per Klick oder Tastendruck abschalten.

## Spielprofile und Aufnahmebereiche

Erstellen Sie unter „Game“ ein Profil und verknüpfen Sie es über „Choose window“ mit dem Spielprozess. Speichern und schließen Sie die Einstellungen für den automatischen Profilwechsel. Die laufende Erfassung pausiert, wenn das Spielfenster den Fokus verliert. Ein Profilwechsel startet keine ausgeschaltete Übersetzung.

Neben dem Hauptbereich können Sie einen Bereich für den Sprechernamen und bis zu sieben weitere Bereiche auswählen. „Check text“ zeigt das lokale OCR-Ergebnis ohne Übermittlung an den Übersetzungsdienst. Das Profil speichert Bereiche, Sprachen, Darstellung, Spielbeschreibung, Glossar und OCR-Korrekturen. Die Auswahl der Engines und die Zugangsdaten gelten für alle Profile.

## Texterkennung

- **Windows OCR** — erkennt automatisch den Textblock, der dem Mauszeiger am nächsten liegt. Prüfen Sie bei fehlenden Sprachen die Sprachoptionen in Windows.
- **Tesseract** — legen Sie die [Sprachdateien](https://github.com/tesseract-ocr/tessdata_fast) im Ordner `tessdata` neben der Programmdatei ab.
- **EasyOCR** — führen Sie `python -m pip install easyocr` aus und wählen Sie unter „Other“ denselben Python-Interpreter. Beim ersten Start werden eventuell Modelle heruntergeladen. Für EasyOCR und Tesseract stellen Sie Breite und Höhe des Bereichs am Mauszeiger unter „Game“ ein.

## Übersetzung und Glossar

Google funktioniert standardmäßig ohne Schlüssel. DeepL benötigt einen API-Schlüssel, Yandex einen Schlüssel und eine Ordner-ID, Papago eine Client-ID und ein Client-Secret. Wählen Sie bei OpenAI-kompatiblen Diensten ein Modell. Externe Server erfordern HTTPS. Lokal ist etwa `http://localhost:1234/v1` möglich. Jeder neue Textblock kann zusätzliche Kosten verursachen.

Tragen Sie unter „Glossary“ jeden Ausgangsbegriff nur einmal ein. Ein leeres Übersetzungsfeld erhält die ursprüngliche Schreibweise. Notizen dienen der KI als Hinweise. Bei aktiviertem Verlauf erhält das Modell bis zu drei vorherige Dialogzeilen. Der JSON-Export enthält nur Begriffe und Notizen. Der Import erstellt ein neues Profil.

## Darstellung

Wählen Sie unter „Appearance“ das separate Fenster und aktivieren Sie die Vorschau, um die Darstellung offline zu prüfen. Die Farbe des Sprechernamens ist frei wählbar (Standard `#FFD166`). Kontur oder Schatten gelten für Name und Dialogtext.

Für die Anzeige über dem Original muss Windows das Übersetzungsfenster von der Aufnahme ausschließen können. Außerdem ist Windows OCR erforderlich. Bei Bedarf erscheint die Übersetzung in einem separaten Feld. Wechseln Sie bei schwarzem Bild in den Fenstermodus.

## Verlauf

Über das Symbol im Infobereich erreichen Sie die letzten 50 Ergebnisse im Arbeitsspeicher. Eine erneute Übersetzung verwendet den gespeicherten Ausgangstext. Schließen Sie die Einstellungen, um eine OCR-Korrektur für exakte Treffer zu speichern oder einen Begriff hinzuzufügen. Das Löschen des Verlaufs setzt auch den KI-Kontext zurück.

## Aktualisierung

Beenden Sie die alte Version über den Infobereich und sichern Sie `%APPDATA%\KainoTranslator` an einem geschützten Ort. Ältere Einstellungen können Schlüssel im Klartext enthalten. Version 3.0 schützt Schlüssel und Proxyliste mit Windows DPAPI für den aktuellen Benutzer. Ältere Versionen können diese geschützten Werte nicht lesen. Geben Sie `settings.json` nicht weiter.

## Aus dem Quellcode erstellen

Installieren Sie das .NET 8 SDK unter Windows. Führen Sie im entpackten Quellcode `build.bat` aus. Die Ausgabe liegt in `publish`. Verwenden Sie `test.bat` für die Kernfunktionen und `test-ui.bat` für die Oberfläche.

---

Anleitung und Versionshinweise auf Russisch · [START_RU.txt](START_RU.txt) · [HTML](KainoTranslator_3.0_Changelog_RU.html) · [Markdown](PATCHNOTES.md)
