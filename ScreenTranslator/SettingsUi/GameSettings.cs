using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;
using MessageBox = System.Windows.MessageBox;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using ScreenTranslator.Models;
using ScreenTranslator.Translation;
using ScreenTranslator.Localization;
using ScreenTranslator.Capture;
using ScreenTranslator.Ocr;
using System.IO;
using System.Drawing.Imaging;
using System.Diagnostics;
using RectPx = System.Drawing.Rectangle;
namespace ScreenTranslator.SettingsUi;
public partial class SettingsWindow
{
    static string L(string ru, string en) => Loc.Current == AppLanguage.English ? en : ru;
    readonly CancellationTokenSource _inspection = new();
    string _endpoint = "";
    string EndpointKey()
    {
        var provider = (OpenAiCompatibleProviderCombo.SelectedItem as EnumOption<string>)?.Value ?? "";
        try { return provider + "|" + Policy.Endpoint(OpenAiCompatiblePresets.ResolveBaseUrl(provider, OpenAiCompatibleUrlBox.Text)); }
        catch { return ""; }
    }
    void RememberEndpoint()
    {
        if (_endpoint != "") _working.Providers[_endpoint] = new(OpenAiCompatibleModelCombo.Text, OpenAiCompatibleKeyBox.Text);
    }
    void SwitchEndpoint()
    {
        if (_isLoading || !IsLoaded) return;
        var id = EndpointKey();
        if (id == _endpoint && id != "") return;
        RememberEndpoint(); _models?.Cancel(); _endpoint = id;
        _working.Providers.TryGetValue(id, out var saved);
        OpenAiCompatibleModelCombo.ItemsSource = null;
        OpenAiCompatibleModelCombo.Text = saved?.Model ?? "";
        OpenAiCompatibleKeyBox.Text = saved?.Key ?? "";
        TestTranslatorResultText.Text = "";
    }
    void CheckPack()
    {
        UpdateOcrHint();
        if (OcrEngineCombo.SelectedItem is EnumOption<OcrEngineKind> { Value: OcrEngineKind.WindowsOcr } &&
            SourceLanguageCombo.SelectedItem is LanguageInfo lang && lang.WindowsOcrTag is { } tag &&
            !WindowsOcrEngine.IsLanguageAvailable(tag))
            OcrEngineHint.Text = L("Нужен компонент распознавания Windows для языка ", "Windows OCR language component required for ") + tag;
    }

    async void CheckConnection(object sender, RoutedEventArgs e)
    {
        var generation = _checks.Token;
        ConnectionButton.IsEnabled = false;
        try
        {
            var url = (TranslatorCombo.SelectedItem as EnumOption<TranslatorKind>)?.Value switch
            {
                TranslatorKind.OpenAiCompatible => Policy.Endpoint(OpenAiCompatiblePresets.ResolveBaseUrl(
                    ((EnumOption<string>)OpenAiCompatibleProviderCombo.SelectedItem).Value, OpenAiCompatibleUrlBox.Text)),
                TranslatorKind.DeepL => DeepLProCheck.IsChecked == true ? "https://api.deepl.com" : "https://api-free.deepl.com",
                TranslatorKind.Papago => "https://papago.apigw.ntruss.com",
                TranslatorKind.Yandex => "https://translate.api.cloud.yandex.net",
                _ => string.IsNullOrWhiteSpace(GoogleKeyBox.Text) ? "https://translate.googleapis.com" : "https://translation.googleapis.com"
            };
            using var manager = new ProxyManager(Policy.Local(url) ? Array.Empty<string>() : ProxyListBox.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), RotateProxyCheck.IsChecked == true);
            using var req = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Head, url);
            using var res = await manager.GetClient().SendAsync(req, generation);
            if (generation.IsCancellationRequested) return;
            ConnectionStatus.Text = L("Сервер ответил · HTTP ", "Server reached · HTTP ") + (int)res.StatusCode;
        }
        catch (Exception) { if (!generation.IsCancellationRequested) ConnectionStatus.Text = L("Нет связи", "Connection failed"); }
        finally { ConnectionButton.IsEnabled = true; }
    }
    void SetupGame()
    {
        ConnectionButton.Content = L("Проверить связь", "Check connection");
        SourceLanguageCombo.SelectionChanged += (_, _) => CheckPack();
        CheckPack();
        GameTab.Header = L("Игра", "Game");
        NotesLabel.Text = L("Пол, речь, обращения", "Gender, voice, address");
        SetupGameControls();
        HoverWBox.Text = _working.HoverTranslate.BoxWidth.ToString(); HoverHBox.Text = _working.HoverTranslate.BoxHeight.ToString();
        DismissKeyBox.Text = _working.DismissKey; OriginalKeyBox.Text = _working.OriginalKey; RefreshMsBox.Text = _working.RefreshMs.ToString();
        MinFontBox.TextChanged += OnOverlayPreviewControlChanged;
        LoadGame(_working.Profile);
    }
    public void SyncRegion(CaptureRegionSettings region)
    {
        _working.Region = region;
        _working.Profile.Game.Main = region; UpdateZones();
    }
    public bool CanSyncHover(HoverTranslateSettings saved)
    {
        if (!SaveButton.IsEnabled || _changingBinding) return false;
        if (HoverModeOffRadio.IsChecked == true) return string.IsNullOrEmpty(saved.TriggerKey);
        return HoverTriggerKeyBox.Text == saved.TriggerKey &&
            (HoverModeConfirmRadio.IsChecked == true) == (saved.Mode == HoverTranslateMode.ConfirmClick);
    }
    public void SyncHover(HoverTranslateSettings h)
    {
        HoverTriggerKeyBox.Text = h.TriggerKey;
        if (h.TriggerKey == "") HoverModeOffRadio.IsChecked = true;
        else if (h.Mode == HoverTranslateMode.ConfirmClick) HoverModeConfirmRadio.IsChecked = true;
        else HoverModeImmediateRadio.IsChecked = true;
    }
    void StoreGame()
    {
        var profile = _working.GlossaryProfiles.FirstOrDefault(x => x.Id == _editingGlossaryProfileId);
        if (profile == null) return;
        var g = profile.Game;
        g.ProcessName = ProcessBox.Text.Trim(); g.NoSpeaker = NoNames.IsChecked == true;
        g.AutoDetect = DetectGame.IsChecked == true;
        if (int.TryParse(LimitBox.Text, out var count)) g.BlockLimit = Math.Clamp(count, 1, 100);
        g.Store(_working);
    }
    void LoadGame(GlossaryProfile p)
    {
        var g = p.Game;
        if (!_isLoading)
        {
            g.Activate(_working);
            SourceLanguageCombo.SelectedItem = LanguageCatalog.TryByKey(_working.SourceLanguageKey);
            TargetLanguageCombo.SelectedItem = LanguageCatalog.TryByKey(_working.TargetLanguageKey);
            AiContextBox.Text = g.Context;
            var o = _working.Overlay;
            DisplayModePanelRadio.IsChecked = o.DisplayMode == OverlayDisplayMode.Panel;
            DisplayModeReplaceRadio.IsChecked = o.DisplayMode == OverlayDisplayMode.ReplaceText;
            OverlayPositionCombo.SelectedItem = OverlayPositionCombo.Items.Cast<EnumOption<OverlayPosition>>().FirstOrDefault(x => x.Value == o.Position);
            FontSizeBox.Text = o.FontSize.ToString(); MaxWidthBox.Text = o.MaxWidth.ToString();
            SpeakerColorBox.Text = o.SpeakerColor; TextColorBox.Text = o.TextColor; BgColorBox.Text = o.BackgroundColorRgb; BgOpacitySlider.Value = o.BackgroundTransparencyPercent;
            OutlineNoneRadio.IsChecked = o.OutlineMode == TextOutlineMode.None; OutlineOutlineRadio.IsChecked = o.OutlineMode == TextOutlineMode.Outline; OutlineShadowRadio.IsChecked = o.OutlineMode == TextOutlineMode.Shadow;
            ClickThroughCheck.IsChecked = o.ClickThrough; AutoHideCheck.IsChecked = o.AutoHideEnabled; AutoHideSecondsBox.Text = o.AutoHideSeconds.ToString();
            DismissOnClickOrSpaceCheck.IsChecked = o.DismissOnClickOrSpace;
        }
        GameTitle.Text = p.Name; ProcessBox.Text = g.ProcessName; NoNames.IsChecked = g.NoSpeaker;
        DetectGame.IsChecked = g.AutoDetect; LimitBox.Text = g.BlockLimit.ToString(); MinFontBox.Text = ((int)_working.Overlay.MinReplaceFont).ToString();
        RefreshWindowName(); UpdateZones();
    }
    void ValidateGame()
    {
        int Read(TextBox box, int min, int max)
        {
            if (!int.TryParse(box.Text, out var x) || x < min || x > max) { GameTab.IsSelected = true;
                box.Focus(); box.SelectAll(); box.BringIntoView();
                throw new InvalidOperationException(L("Введите целое число от ", "Enter a whole number from ") + min + L(" до ", " to ") + max); }
            return x;
        }
        _working.Overlay.MinReplaceFont = Read(MinFontBox, 8, 36);
        _working.RefreshMs = Read(RefreshMsBox, 300, 10000);
        if (_working.OcrEngine != OcrEngineKind.WindowsOcr)
        {
            _working.HoverTranslate.BoxWidth = Read(HoverWBox, 60, 8192);
            _working.HoverTranslate.BoxHeight = Read(HoverHBox, 40, 4320);
        }
        Read(LimitBox, 1, 100);
        if (!double.IsFinite(_working.Overlay.FontSize) || _working.Overlay.FontSize < 8 || _working.Overlay.FontSize > 96 || _working.Overlay.MaxWidth < 150)
            throw new InvalidOperationException("Font 8–96, width ≥150");
        _working.OriginalKey = OriginalKeyBox.Text.Trim();
        _working.DismissKey = DismissKeyBox.Text.Trim();
        foreach (var single in new[] { _working.OriginalKey, _working.DismissKey })
            if (single != "" && (!Enum.TryParse<System.Windows.Input.Key>(single, true, out var key) || !Enum.IsDefined(key) || key == System.Windows.Input.Key.None))
                throw new InvalidOperationException(L("Выберите отдельную клавишу", "Select a single key"));
        var keys = new[] { SelectRegionHotkeyBox.Text, ToggleHotkeyBox.Text, OneTimeHotkeyBox.Text, RetranslateHotkeyBox.Text, OpenSettingsHotkeyBox.Text, HistoryHotkeyBox.Text, _working.DismissKey, _working.HoverTranslate.TriggerKey, _working.OriginalKey };
        if (keys.Where(x => !string.IsNullOrWhiteSpace(x)).GroupBy(EditorRules.Shortcut, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
        { HotkeysTab.IsSelected = true; KeyWarning.BringIntoView(); throw new InvalidOperationException(L("Горячие клавиши совпадают", "Duplicate hotkeys")); }
        try { Policy.Check(_working.Translator, _working.SourceLanguageKey, _working.TargetLanguageKey); }
        catch { TranslationTab.IsSelected = true; TargetLanguageCombo.BringIntoView(); throw; }
        ValidateProfile();
        if (string.IsNullOrWhiteSpace(ProcessBox.Text) && (_working.Region.Relative || _working.Profile.Game.Speaker?.Relative == true || _working.Profile.Game.Extras.Any(r => r.Relative)))
            throw new InvalidOperationException(L("Задайте процесс игры или заново выберите области рабочего стола.", "Set the game process or reselect desktop areas."));
        if (DetectGame.IsChecked == true && string.IsNullOrWhiteSpace(ProcessBox.Text))
            throw new InvalidOperationException(L("Укажите процесс игры", "Enter a game process"));
        if (_working.Translator == TranslatorKind.OpenAiCompatible && EndpointKey() == "") throw new InvalidOperationException("HTTPS / localhost");
    }
    void UpdateZones()
    {
        var g = _working.Profile.Game;
        bool ready = _working.Region.HasRegion;
        ZoneList.Text = ready ? L("Область выбрана. Проверьте, как читается текст.", "Area selected. Check the recognized text.")
            : L("Выделите мышью место, где появляется текст игры.", "Drag over the part of the game where text appears.");
        if (g.Speaker?.HasRegion == true && NoNames.IsChecked != true) ZoneList.Text += L(" Имя выделено отдельно.", " Separate name area selected.");
        if (g.Extras.Count > 0) ZoneList.Text += L(" Доп. областей — ", " Extra areas — ") + g.Extras.Count;
        MainZone.Content = ready ? L("Изменить область", "Change area") : L("Выделить область", "Select area");
        CheckArea.IsEnabled = ready;
        ClearZones.IsEnabled = g.Speaker != null || g.Extras.Count > 0;
        ExtraZone.IsEnabled = g.Extras.Count < 7;
        NameZone.IsEnabled = NoNames.IsChecked != true;
        ClearShot();
    }
    public string DraftProfile => _editingGlossaryProfileId;
    public RectPx PreviewArea()
    {
        if (!_working.Region.HasRegion) return RectPx.Empty;
        try { return GameWindow.Resolve(_working.Region, ClientBounds()); } catch { return RectPx.Empty; }
    }
    RectPx ClientBounds()
    {
        var name = ProcessBox.Text.Trim();
        if (name.Length == 0) return RectPx.Empty;
        var candidates = Process.GetProcessesByName(EditorRules.ProcessId(name));
        try
        {
            foreach (var proc in candidates)
                try { var rect = GameWindow.Bounds(proc.MainWindowHandle); if (rect.Width > 0 && rect.Height > 0) return rect; }
                catch (InvalidOperationException) { }
        }
        finally { foreach (var proc in candidates) proc.Dispose(); }
        throw new InvalidOperationException(L("Откройте игру в оконном режиме", "Open the game in windowed mode"));
    }
    readonly HashSet<string> _newMainAreas = new();
    public event Action<bool>? CapturePause;
    void PickZone(object sender, RoutedEventArgs e)
    {
        var tag = (string)((Button)sender).Tag; var g = _working.Profile.Game;
        try
        {
            if (tag == "clear") { g.Speaker = null; g.Extras.Clear(); UpdateZones(); return; }
            var client = ClientBounds();
            var prior = tag == "main" ? _working.Region : tag == "speaker" ? g.Speaker : null;
            var bounds = prior?.HasRegion == true ? GameWindow.Resolve(prior, client) : RectPx.Empty;
            var picker = new RegionSelectorWindow(bounds.Width > 0 && bounds.Height > 0 ? bounds : null);
            CapturePause?.Invoke(true); Hide(); try { picker.ShowDialog(); } finally { Show(); Activate(); CapturePause?.Invoke(false); }
            if (picker.SelectedRegion is not { } area) return;
            var r = GameWindow.Store(area, client);
            if (!r.HasRegion) throw new InvalidOperationException(L("Выберите область внутри игры", "Select inside the game"));
            if (tag == "main") { SyncRegion(r); _newMainAreas.Add(_editingGlossaryProfileId); }
            else if (tag == "speaker") g.Speaker = r;
            else if (g.Extras.Count < 7) g.Extras.Add(r); else throw new InvalidOperationException("Max. 8");
            UpdateZones();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message); }
    }
    public Func<string>? CurrentStats;
    async void InspectArea(object sender, RoutedEventArgs e)
    {
        ClearShot(); CheckArea.IsEnabled = false;
        try
        {
            // The local check does not need valid API keys, hotkeys or translation options.
            if (SourceLanguageCombo.SelectedItem is not LanguageInfo lang ||
                OcrEngineCombo.SelectedItem is not EnumOption<OcrEngineKind> kind)
                throw new InvalidOperationException(L("Выберите язык распознавания.", "Choose an OCR language."));
            if (!_working.Region.HasRegion) throw new InvalidOperationException(L("Выберите область", "Select a region"));
            var rect = GameWindow.Resolve(_working.Region, ClientBounds());
            if (rect.Width <= 0 || rect.Height <= 0) throw new InvalidOperationException(L("Выделите область внутри окна игры.", "Select an area inside the game window."));
            var s = _working.Clone();
            s.SourceLanguageKey = lang.Key; s.OcrEngine = kind.Value;
            s.Profile.Game.NoSpeaker = NoNames.IsChecked == true;
            if (int.TryParse(LimitBox.Text, out int limit)) s.Profile.Game.BlockLimit = Math.Clamp(limit, 1, 100);
            s.TesseractDataPath = string.IsNullOrWhiteSpace(TesseractPathBox.Text) ? "./tessdata" : TesseractPathBox.Text.Trim();
            s.EasyOcrPythonExePath = EasyOcrPythonBox.Text.Trim();
            s.EasyOcrUseGpu = EasyOcrGpuCheck.IsChecked == true;
            using var engine = new TranslationEngine(s);
            CapturePause?.Invoke(true); Hide();
            try
            {
                await Task.Delay(250, _inspection.Token);
                using var bmp = ScreenCapture.CaptureRegion(rect);
                var details = await engine.Diagnose(rect, _inspection.Token, bmp);
                using (var draw = System.Drawing.Graphics.FromImage(bmp))
                using (var pen = new System.Drawing.Pen(System.Drawing.Color.DeepSkyBlue, 2))
                    foreach (var box in engine.Boxes)
                    { var local = box; local.Offset(-rect.X, -rect.Y); draw.DrawRectangle(pen, local); }
                using var ms = new MemoryStream(); bmp.Save(ms, ImageFormat.Png); ms.Position = 0;
                var img = new BitmapImage(); img.BeginInit(); img.CacheOption = BitmapCacheOption.OnLoad; img.StreamSource = ms; img.EndInit(); img.Freeze(); Shot.Source = img;
                Readout.Text = string.IsNullOrWhiteSpace(engine.InspectionText)
                    ? L("Текст не найден. Проверьте язык и границы области.", "No text found. Check the language and area.")
                    : engine.InspectionText;
                Readout.Visibility = InspectDetails.Visibility = Visibility.Visible;
                InspectResult.Text = details + "\n" + CurrentStats?.Invoke();
            }
            finally { if (!_inspection.IsCancellationRequested) { Show(); Activate(); CapturePause?.Invoke(false); } }
        }
        catch (Exception ex) { Readout.Text = ex.Message; Readout.Visibility = Visibility.Visible; }
        finally { CheckArea.IsEnabled = _working.Region.HasRegion; }
    }
}
