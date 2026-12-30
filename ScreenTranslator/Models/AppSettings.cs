using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScreenTranslator.Ocr;
using ScreenTranslator.Translation;

namespace ScreenTranslator.Models;

public sealed class CaptureRegionSettings
{
    internal CaptureRegionSettings Copy() => (CaptureRegionSettings)MemberwiseClone();
    // Stored in *virtual-screen physical pixels* (DPI-independent), so it stays correct
    // no matter which monitor/scale factor the region was picked on.
    public bool Relative { get; set; }
    public int BaseWidth { get; set; }
    public int BaseHeight { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; } = 800;
    public int Height { get; set; } = 160;
    public bool HasRegion { get; set; } = false;
}

public enum OverlayPosition
{
    OverCaptureArea,
    AboveCaptureArea,
    BelowCaptureArea,
    FixedBottomCenterOfScreen,
    FixedTopCenterOfScreen
}

public enum TextOutlineMode
{
    None,
    Outline,
    Shadow
}

public enum OverlayDisplayMode
{
    // The classic translation panel (a box with the translated text).
    Panel,
    // The source text is blurred out on screen and the translation is drawn in its place.
    // Needs an OCR engine that reports line positions (Windows OCR); otherwise the panel is used.
    ReplaceText
}

public sealed class OverlaySettings
{
    internal OverlaySettings Copy() => (OverlaySettings)MemberwiseClone();
    public OverlayDisplayMode DisplayMode { get; set; } = OverlayDisplayMode.Panel;

    public double MinReplaceFont { get; set; } = 12;
    public double FontSize { get; set; } = 26;
    public string FontFamily { get; set; } = "Segoe UI";
    public const string DefaultSpeakerColor = "#FFD166";
    private string _speakerColor = DefaultSpeakerColor;
    public string SpeakerColor
    {
        get => _speakerColor;
        // RC6/RC7 stored an empty string for automatic color selection.
        set => _speakerColor = string.IsNullOrWhiteSpace(value) ? DefaultSpeakerColor : value.Trim();
    }
    public string TextColor { get; set; } = "#FFFFFF";        // plain RGB, always fully opaque
    public string OutlineColor { get; set; } = "#000000";     // used for both Outline and Shadow modes
    public TextOutlineMode OutlineMode { get; set; } = TextOutlineMode.None;

    public string BackgroundColorRgb { get; set; } = "#000000";
    // 0 = fully solid background, 100 = fully see-through. (Not "opacity" - deliberately the
    // opposite direction, to match how people actually use the word "прозрачность".)
    public int BackgroundTransparencyPercent { get; set; } = 20;

    public OverlayPosition Position { get; set; } = OverlayPosition.FixedTopCenterOfScreen;
    public int MaxWidth { get; set; } = 1200;
    public bool ClickThrough { get; set; } = true;

    public bool AutoHideEnabled { get; set; } = false;
    public int AutoHideSeconds { get; set; } = 5;

    // Whether a left click or Space press anywhere dismisses the one-off/hover-translate overlay
    // early (see LeftClickWatcher / DismissKeyWatcher in App.HoverTranslate/ShowOneTimeOverlay).
    // On by default, matching the behavior before this was made optional; some people click or
    // hit Space often enough during normal play that an unwanted dismissal is more annoying than
    // useful, so this lets them fall back to auto-hide/the next translate replacing it instead.
    public bool DismissOnClickOrSpace { get; set; } = true;
}

public sealed class HotkeyBinding
{
    // Stored as e.g. "Ctrl+Shift+A" - parsed by HotkeyManager.
    public string Combo { get; set; } = "";
    public HotkeyBinding() { }
    public HotkeyBinding(string combo) => Combo = combo;
}

public enum HoverTranslateMode
{
    // Translates the area around the cursor immediately when the trigger fires.
    Immediate,
    // The trigger shows a visible clickable cursor first (like region selection) and translates
    // wherever the next click lands - for games that hide/replace the mouse cursor, where there's
    // otherwise no way to see where a translate would even happen.
    ConfirmClick
}

public sealed class HoverTranslateSettings
{
    // Empty means instant translate is off - there's no separate enabled flag; clearing this
    // (Backspace in Settings, or unchecking the tray item) is what turns it off.
    // One field covers all three kinds of trigger: a keyboard key stored as its
    // System.Windows.Input.Key name (e.g. "LeftShift"), a mouse button stored as
    // "Mouse:<button>" (e.g. "Mouse:Right", "Mouse:XButton1" - see HoverMouseButton), or a
    // modifier+key combo (e.g. "Ctrl+Shift+F"). Empty by default: Shift/Ctrl/Alt/mouse buttons
    // all double as in-game actions in many games, so this shouldn't just turn itself on with
    // a default nobody chose.
    public string TriggerKey { get; set; } = "";
    public HoverTranslateMode Mode { get; set; } = HoverTranslateMode.Immediate;
    // Manual dimensions only define the proposed rectangle for engines without line bounds.
    public System.Drawing.Rectangle CaptureArea(System.Drawing.Rectangle monitor, System.Drawing.Point cursor, bool automatic)
    {
        if (monitor.Width <= 0 || monitor.Height <= 0) return System.Drawing.Rectangle.Empty;
        int w = automatic ? monitor.Width : Math.Clamp(BoxWidth, 1, monitor.Width);
        int h = automatic ? Math.Min(monitor.Height, Math.Max(140, monitor.Height / 3))
                          : Math.Clamp(BoxHeight, 1, monitor.Height);
        return new(Math.Clamp(cursor.X - w / 2, monitor.Left, monitor.Right - w),
                   Math.Clamp(cursor.Y - h / 2, monitor.Top, monitor.Bottom - h), w, h);
    }
    public int BoxWidth { get; set; } = 520;
    public int BoxHeight { get; set; } = 140;
}

public sealed class HotkeySettings
{
    public HotkeyBinding SelectRegion { get; set; } = new("Ctrl+Shift+A");
    public HotkeyBinding ToggleTranslation { get; set; } = new("Ctrl+Shift+S");
    public HotkeyBinding History { get; set; } = new();
    public HotkeyBinding OpenSettings { get; set; } = new("Ctrl+Shift+O");
    // One-off: pick any area once, translate it once, without touching the main capture area
    // or the continuous translation loop.
    public HotkeyBinding OneTimeTranslate { get; set; } = new("Ctrl+Shift+D");
    // Re-runs OCR+translation on the current capture area right now, ignoring the "already
    // showing this text" cache - for when the translator returned something garbled and the
    // source text is still on screen.
    public HotkeyBinding Retranslate { get; set; } = new("Ctrl+Shift+R");
    // Legacy: instant translate briefly had a separate combo field next to its single-key
    // trigger; both now live in HoverTranslate.TriggerKey. Kept only so settings.json files saved
    // in that window still load - folded into TriggerKey by MigrateHoverCombo() on Load(), then
    // nulled so it's no longer written back. Ignore this in new code.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HotkeyBinding? HoverTranslateCombo { get; set; }
}

public sealed class ApiKeySettings
{
    public string DeepLApiKey { get; set; } = "";
    public bool DeepLUseProEndpoint { get; set; } = false;

    public string GoogleApiKey { get; set; } = ""; // Cloud Translation v2 API key (leave blank to use the free unofficial endpoint)

    public string YandexApiKey { get; set; } = "";
    public string YandexFolderId { get; set; } = "";

    public string PapagoClientId { get; set; } = "";
    public string PapagoClientSecret { get; set; } = "";

    // For any provider implementing the OpenAI chat-completions API - see
    // Translation/OpenAiCompatiblePresets.cs for the known providers' base URLs and
    // Translation/OpenAiCompatibleTranslator.cs for exactly what gets sent.
    // "Gemini" | "DeepSeek" | "OpenAI" | "Custom" - see OpenAiCompatiblePresets.
    public string OpenAiCompatibleProvider { get; set; } = OpenAiCompatiblePresets.Gemini;
    public string OpenAiCompatibleBaseUrl { get; set; } = ""; // only meaningful/used when Provider == Custom
    public string OpenAiCompatibleModel { get; set; } = "";
    public string OpenAiCompatibleApiKey { get; set; } = "";
}

/// <summary>Options that only apply when translating through the AI (OpenAI-compatible) service.</summary>
public sealed class AiTranslationSettings
{
    /// <summary>Free-form description of what is being translated (game, genre, tone).</summary>
    public string GameContext { get; set; } = "";
    public bool UseGlossary { get; set; } = true;
    public bool UseDialogueHistory { get; set; } = true;
}

public sealed class AppSettings
{
    public OcrEngineKind OcrEngine { get; set; } = OcrEngineKind.WindowsOcr; // recommended default
    public string SourceLanguageKey { get; set; } = "en";

    public TranslatorKind Translator { get; set; } = TranslatorKind.Google;
    public string TargetLanguageKey { get; set; } = "ru";

    public int PollingIntervalMs { get; set; } = 300;
    public bool SkipOcrWhenFrameUnchanged { get; set; } = true; // big perf/latency win for static subtitles
    public bool AutoStartTranslationAfterRegionSelect { get; set; } = true;

    public CaptureRegionSettings Region { get; set; } = new();
    public OverlaySettings Overlay { get; set; } = new();
    public HotkeySettings Hotkeys { get; set; } = new();
    public HoverTranslateSettings HoverTranslate { get; set; } = new();
    public ApiKeySettings ApiKeys { get; set; } = new();
    public AiTranslationSettings Ai { get; set; } = new();

    public List<string> ProxyList { get; set; } = new(); // "http://user:pass@host:port" or "host:port"
    public bool RotateProxyPerRequest { get; set; } = true;

    public string TesseractDataPath { get; set; } = @".\tessdata";
    public string EasyOcrPythonExePath { get; set; } = "python";
    public string EasyOcrWorkerScriptPath { get; set; } = @".\Python\easyocr_worker.py";
    public bool EasyOcrUseGpu { get; set; } = false;

    public bool RunAtWindowsStartup { get; set; } = false;
    public bool ShowWelcomeOnStartup { get; set; } = true;
    public string UiLanguage { get; set; } = "ru"; // "ru" or "en"

    // "System" (follows Windows' light/dark setting live), "Light", or "Dark" - see
    // Themes.ThemeManager, which reads/applies this.
    public string UiTheme { get; set; } = "System";

    public List<GlossaryProfile> GlossaryProfiles { get; set; } = new();
    public string ActiveGlossaryProfileId { get; set; } = "";
    // Legacy pre-profiles field, kept only so settings.json files saved before profiles existed
    // still load - migrated into a profile by MigrateLegacyGlossary() on Load() and left empty
    // afterwards. Ignore this in new code; use GlossaryProfiles/ActiveGlossaryProfileId instead.
    public List<GlossaryEntry> Glossary { get; set; } = new();

    /// <summary>The glossary entries currently in effect for translation - the active profile's,
    /// or the first profile's if the stored active id doesn't match anything (e.g. that profile
    /// was deleted elsewhere).</summary>
    [JsonIgnore]
    public List<GlossaryEntry> ActiveGlossaryEntries =>
        (GlossaryProfiles.FirstOrDefault(p => p.Id == ActiveGlossaryProfileId) ?? GlossaryProfiles.FirstOrDefault())
        ?.Entries ?? new List<GlossaryEntry>();

    [JsonIgnore]
    internal static string? TestPath { get; set; }
    public static string SettingsPath => TestPath ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "KainoTranslator", "settings.json");

    [JsonIgnore] public GlossaryProfile Profile => GlossaryProfiles.FirstOrDefault(x => x.Id == ActiveGlossaryProfileId) ?? GlossaryProfiles.First();
    public string DismissKey { get; set; } = "Space";
    public string OriginalKey { get; set; } = "F8";
    public int RefreshMs { get; set; } = 1800;
    public Dictionary<string, EndpointProfile> Providers { get; set; } = new();
    public string? ProtectedCredentials { get; set; }
    public static bool MigrationPending { get; private set; }
    public static string? Warning { get; private set; }
    public static event Action<string>? WriteFailed;
    private static bool _locked;
    private const System.Security.Cryptography.DataProtectionScope Scope = System.Security.Cryptography.DataProtectionScope.CurrentUser;

    private void Normalize()
    {
        Region ??= new(); Ai ??= new(); ApiKeys ??= new(); Overlay ??= new();
        Region.HasRegion &= Region.Width > 0 && Region.Height > 0;
        if (!Enum.IsDefined(Overlay.Position)) Overlay.Position = OverlayPosition.FixedTopCenterOfScreen;
        Overlay.FontFamily ??= "Segoe UI";
        Overlay.AutoHideSeconds = Math.Clamp(Overlay.AutoHideSeconds, 1, 120);
        TesseractDataPath = string.IsNullOrWhiteSpace(TesseractDataPath) ? @"./tessdata" : TesseractDataPath;
        EasyOcrWorkerScriptPath = string.IsNullOrWhiteSpace(EasyOcrWorkerScriptPath) ? "./Python/easyocr_worker.py" : EasyOcrWorkerScriptPath;
        if (OcrEngine == OcrEngineKind.Tesseract) _ = Path.GetFullPath(TesseractDataPath, AppContext.BaseDirectory);
        if (OcrEngine == OcrEngineKind.EasyOcr) _ = Path.GetFullPath(EasyOcrWorkerScriptPath, AppContext.BaseDirectory);
        HoverTranslate ??= new(); HoverTranslate.TriggerKey ??= "";
        Hotkeys ??= new(); Hotkeys.SelectRegion ??= new(); Hotkeys.ToggleTranslation ??= new();
        Hotkeys.History ??= new(); DismissKey ??= "Space"; OriginalKey ??= "F8";
        Hotkeys.OpenSettings ??= new(); Hotkeys.OneTimeTranslate ??= new(); Hotkeys.Retranslate ??= new();
        ProxyList ??= new(); Providers ??= new(); GlossaryProfiles ??= new(); Glossary ??= new();
        GlossaryProfiles.RemoveAll(p => p is null);
        MigrateLegacyGlossary(); EnsureGlossaryProfile(); MigrateHoverCombo();
        foreach (var p in GlossaryProfiles)
        {
            p.Name ??= ""; p.Game ??= new(); p.Game.Extras ??= new(); p.Game.Corrections ??= new();
            p.Game.Extras.RemoveAll(x => x is null);
            p.Entries ??= new(); p.Entries.RemoveAll(e => e == null || string.IsNullOrWhiteSpace(e.SourceTerm));
            foreach (var e in p.Entries) { e.TargetTerm ??= ""; e.Notes ??= ""; }
        }
        var ids = new HashSet<string>();
        foreach (var p in GlossaryProfiles)
        {
            if (string.IsNullOrWhiteSpace(p.Id) || !ids.Add(p.Id)) { p.Id = Guid.NewGuid().ToString("N"); ids.Add(p.Id); }
            p.Game.ProcessName ??= "";
            p.Game.Context ??= "";
            p.Game.Corrections = p.Game.Corrections.Where(x => !string.IsNullOrWhiteSpace(x.Value)).ToDictionary(x => x.Key, x => x.Value);
            p.Game.Extras = p.Game.Extras.Take(7).ToList();
            p.Game.BlockLimit = Math.Clamp(p.Game.BlockLimit, 1, 100);
        }
        EnsureGlossaryProfile();
        foreach (var style in GlossaryProfiles.Select(p => p.Game.Style).Append(Overlay).OfType<OverlaySettings>())
        {
            if (!Enum.IsDefined(style.Position)) style.Position = OverlayPosition.FixedTopCenterOfScreen;
            style.FontSize = Math.Clamp(style.FontSize, 8, 96);
            style.MinReplaceFont = Math.Clamp(style.MinReplaceFont, 8, 36);
            style.MaxWidth = Math.Clamp(style.MaxWidth, 150, 32768);
            style.AutoHideSeconds = Math.Clamp(style.AutoHideSeconds, 1, 120);
            style.BackgroundTransparencyPercent = Math.Clamp(style.BackgroundTransparencyPercent, 0, 100);
            style.FontFamily ??= "Segoe UI"; style.TextColor ??= "#FFFFFF"; style.BackgroundColorRgb ??= "#000000";
        }
        PollingIntervalMs = Math.Clamp(PollingIntervalMs, 100, 5000);
        RefreshMs = Math.Clamp(RefreshMs, 300, 10000);
        if (!Enum.IsDefined(Translator) || !Enum.IsDefined(OcrEngine) ||
            LanguageCatalog.TryByKey(SourceLanguageKey) == null || LanguageCatalog.TryByKey(TargetLanguageKey) == null)
            throw new InvalidDataException("Проверьте языки и движок.");
    }
    private static AppSettings Read(string path)
    {
        var json = File.ReadAllText(path);
        var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? throw new InvalidDataException();
        if (s.ProtectedCredentials is { Length: > 0 } encrypted)
        {
            var bytes = System.Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(encrypted), null, Scope);
            var bundle = JsonSerializer.Deserialize<Credentials>(bytes, JsonOptions) ?? throw new InvalidDataException();
            s.ApiKeys = bundle.Keys; s.ProxyList = bundle.Proxies; s.Providers = bundle.Providers;
            s.ProtectedCredentials = null;
        }
        s.Normalize();
        // 2.0 switched only the dictionary. Each imported dictionary needs its own
        // snapshot of the shared region, language pair, context and visual settings.
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.TryGetProperty(nameof(GlossaryProfiles), out var profiles) &&
            profiles.ValueKind == JsonValueKind.Array && profiles.GetArrayLength() > 0 &&
            profiles.EnumerateArray().All(p => p.ValueKind == JsonValueKind.Object &&
                !p.TryGetProperty(nameof(GlossaryProfile.Game), out _)))
        {
            foreach (var profile in s.GlossaryProfiles)
                profile.Game.Store(s);
        }
        return s;
    }
    private record Credentials(ApiKeySettings Keys, List<string> Proxies, Dictionary<string, EndpointProfile> Providers);

    public static AppSettings Load()
    {
        _locked = false; Warning = null; MigrationPending = false;
        if (File.Exists(SettingsPath) || File.Exists(SettingsPath + ".bak"))
        {
            try
            {
                var result = Read(SettingsPath);
                using var doc = JsonDocument.Parse(File.ReadAllText(SettingsPath));
                MigrationPending = !doc.RootElement.TryGetProperty(nameof(ProtectedCredentials), out var field) || field.ValueKind != JsonValueKind.String;
                return result;
            }
            catch
            {
                _locked = true;
                Warning = "Не удалось прочитать настройки. Запись отключена, исходный файл сохранен. Проверьте settings.json и резервную копию .bak.";
                try
                {
                    var backup = Read(SettingsPath + ".bak");
                    string tmp = SettingsPath + ".restore-" + Guid.NewGuid().ToString("N");
                    try
                    {
                        File.Copy(SettingsPath + ".bak", tmp);
                        if (File.Exists(SettingsPath)) File.Replace(tmp, SettingsPath, SettingsPath + ".bad-" + Guid.NewGuid().ToString("N"));
                        else File.Move(tmp, SettingsPath);
                    }
                    finally { try { File.Delete(tmp); } catch { } }
                    Warning = "Настройки восстановлены из резервной копии.";
                    MigrationPending = true;
                    _locked = false;
                    return backup;
                }
                catch { }
            }
        }
        var fresh = new AppSettings(); fresh.Normalize(); return fresh;
    }

    /// <summary>One-time upgrade path: settings.json files saved before glossary profiles existed
    /// have their terms in the flat Glossary list instead. Folds that into a single profile the
    /// first time such a file loads; harmless no-op on every load after that.</summary>
    private void MigrateLegacyGlossary()
    {
        if (GlossaryProfiles.Count > 0 || Glossary.Count == 0) return;

        var profile = new GlossaryProfile { Name = "Глоссарий", Entries = Glossary };
        GlossaryProfiles.Add(profile);
        ActiveGlossaryProfileId = profile.Id;
        Glossary = new();
    }

    /// <summary>One-time upgrade path: a combo that used to live in its own field moves into the
    /// single trigger field - unless a key/mouse trigger is already set, which wins (one trigger
    /// only now).</summary>
    private void MigrateHoverCombo()
    {
        var legacy = Hotkeys.HoverTranslateCombo?.Combo;
        if (string.IsNullOrWhiteSpace(HoverTranslate.TriggerKey) && !string.IsNullOrWhiteSpace(legacy))
            HoverTranslate.TriggerKey = legacy;
        Hotkeys.HoverTranslateCombo = null;
    }

    /// <summary>The Settings UI and the translation pipeline both assume at least one profile
    /// always exists - guards against a freshly-created AppSettings (first run, or a corrupt
    /// settings.json that fell back to defaults) having none.</summary>
    private void EnsureGlossaryProfile()
    {
        if (GlossaryProfiles.Count == 0)
            GlossaryProfiles.Add(new GlossaryProfile { Name = "Профиль 1" });
        if (!GlossaryProfiles.Any(p => p.Id == ActiveGlossaryProfileId))
            ActiveGlossaryProfileId = GlossaryProfiles[0].Id;
    }

    /// <summary>Deep-copies these settings (used by the Settings window so cancelling doesn't mutate live settings).</summary>
    public AppSettings Clone()
    {
        var json = JsonSerializer.Serialize(this, JsonOptions);
        var clone = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)!;
        clone.EnsureGlossaryProfile(); // defensive - normally already satisfied by the time Load() handed this instance out
        return clone;
    }

    public bool Save()
    {
        var tmp = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (_locked) throw new InvalidOperationException(Warning);
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var disk = Clone();
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Credentials(ApiKeys, ProxyList, Providers), JsonOptions);
            disk.ProtectedCredentials = Convert.ToBase64String(System.Security.Cryptography.ProtectedData.Protect(bytes, null, Scope));
            disk.ApiKeys = new ApiKeySettings(); disk.Providers = new(); disk.ProxyList = new();
            File.WriteAllText(tmp, JsonSerializer.Serialize(disk, JsonOptions));
            var check = Read(tmp);
            if (!bytes.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(new Credentials(check.ApiKeys, check.ProxyList, check.Providers), JsonOptions)))
                throw new InvalidDataException("Ошибка проверки сохранения.");
            if (File.Exists(SettingsPath) && File.ReadAllText(SettingsPath).Contains("\"ProtectedCredentials\": \""))
                File.Replace(tmp, SettingsPath, SettingsPath + ".bak");
            else
            {
                File.Move(tmp, SettingsPath, true);
                File.Copy(SettingsPath, SettingsPath + ".bak", true);
            }
            return true;
        }
        catch (Exception ex) { WriteFailed?.Invoke(ex.Message); return false; }
        finally { try { File.Delete(tmp); } catch { } }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
}
