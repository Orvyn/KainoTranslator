using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Drawing;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Application = System.Windows.Application;
using ScreenTranslator.Capture;
using ScreenTranslator.Hotkeys;
using ScreenTranslator.Localization;
using ScreenTranslator.Models;
using ScreenTranslator.Onboarding;
using ScreenTranslator.Overlay;
using ScreenTranslator.SettingsUi;
using ScreenTranslator.Themes;

namespace ScreenTranslator;

public partial class App : Application
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out System.Drawing.Point lpPoint);

    private const string AppDisplayName = "KainoTranslator";
    public const string AppVersion = "3.0";

    private AppSettings _settings = null!;
    private TranslationEngine _engine = null!;
    private HotkeyManager _hotkeys = null!;
    private IDisposable? _hoverTriggerHook; // BareKeyHook or BareMouseButtonHook, whichever HoverTranslate.TriggerKey resolves to
    private LeftClickWatcher? _leftClickWatcher;
    private DismissKeyWatcher? _dismissKeyWatcher;
    private System.Windows.Forms.ToolStripMenuItem? _hoverTrayMenuItem;
    private bool _suppressHoverTrayToggle;
    // Remembered so unchecking then rechecking the tray item restores it instead of forcing a
    // re-pick. Defaults to Ctrl+F: a modifier+key combo, so it goes through RegisterHotKey like
    // every other hotkey and isn't affected by the anti-cheat input-hook blocking that a bare
    // key/mouse-button trigger can run into in some games (see Settings.HoverSectionHint).
    private string _lastHoverTriggerKey = "Ctrl+F";
    private OverlayWindow _overlay = null!;
    private static Mutex? s_singleInstance; // kept for the life of the process, so it isn't collected
    private ReplaceOverlayWindow _replaceOverlay = null!; // the "replace text" display mode - see Overlay/ReplaceOverlayWindow
    private System.Windows.Forms.NotifyIcon _trayIcon = null!;
    private SettingsWindow? _settingsWindow;
    private HistoryWindow? _historyWindow;
    private readonly ObservableCollection<TranslationHistoryItem> _history = new();
    private const int MaxHistoryItems = 50;
    private bool _shownStillRunningBalloon;
    private DispatcherTimer? _autoHideTimer;
    private CancellationTokenSource? _oneTimeCts;

    private CancellationToken ResetOneTimeCts()
    {
        var previous = _oneTimeCts;
        _oneTimeCts = new CancellationTokenSource();
        if (previous != null)
        {
            previous.Cancel();
            previous.Dispose();
        }
        return _oneTimeCts.Token;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);



        // Two copies at once (say, the new build started while the old one still sits in the tray)
        // would both read the screen, both translate it and both draw an overlay over the other's -
        // which looks like flicker and doubles the requests to the translator.
        s_singleInstance = new Mutex(true, @"Local\KainoTranslator.SingleInstance", out var firstInstance);
        if (firstInstance)
        {
            _settings = AppSettings.Load();
            Loc.Current = _settings.UiLanguage == "en" ? AppLanguage.English : AppLanguage.Russian;
        }
        if (!firstInstance)
        {
            System.Windows.MessageBox.Show(Loc.S("App.AlreadyRunning"), AppDisplayName);
            Shutdown();
            return;
        }

        ThemeManager.Apply(ParseThemeMode(_settings.UiTheme));

        _quick = new(); _quickReplace = new();
        _overlay = new OverlayWindow();
        _overlay.ApplyStyle(_settings.Overlay);
        _overlay.Hide();
        _replaceOverlay = new ReplaceOverlayWindow();

        _engine = new TranslationEngine(_settings);
        _engine.TextUpdated += OnTextUpdated;
        _engine.Archived += (order, original, value) => RecordHistory(value, original, order);
        _engine.ReplacementUpdated += OnReplacementUpdated;
        _engine.ErrorOccurred += OnEngineError;
        _engine.RunningStateChanged += isRunning => Dispatcher.Invoke(() =>
        {
            _settingsWindow?.SetRunningState(isRunning);
            UpdateTrayRunningState();
        });

        _hotkeys = new HotkeyManager();
        SetupTrayIcon();
        ShowBalloon(AppDisplayName, Loc.S("Balloon.Started"));
        new System.Windows.Interop.WindowInteropHelper(_replaceOverlay).EnsureHandle();
        new System.Windows.Interop.WindowInteropHelper(_overlay).EnsureHandle();
        _engine.AllowReplacement = _replaceOverlay.CaptureExcluded;
        if (_settings.Overlay.DisplayMode == OverlayDisplayMode.ReplaceText && !_engine.ReplaceModeActive)
            ShowBalloon(AppDisplayName, Loc.S("Balloon.ReplaceUnavailable"));
        RegisterHotkeys();
        ApplyHoverTranslateSetting();

        AppSettings.WriteFailed += message => System.Windows.MessageBox.Show(message, AppDisplayName);
        if (AppSettings.Warning != null) System.Windows.MessageBox.Show(AppSettings.Warning, AppDisplayName);
        if (AppSettings.MigrationPending) _settings.Save();
        _monitor.Tick += MonitorTick; _monitor.Start();

        if (_settings.ShowWelcomeOnStartup)
            ShowWelcomeWindow();
    }

    private void ShowWelcomeWindow()
    {
        var welcome = new WelcomeWindow(_settings.Hotkeys);
        welcome.OpenSettingsRequested += () => Dispatcher.Invoke(OpenSettings);
        welcome.Closed += (_, _) =>
        {
            if (welcome.DontShowAgain)
            {
                _settings.ShowWelcomeOnStartup = false;
                _settingsWindow?.SyncWelcome();
                _settings.Save();
            }
        };
        welcome.Show();
    }

    bool _bindingFocus;
    bool AllowAction() => !_selecting && !_switching && !_bindingFocus && (_settingsWindow?.CanUseSavedRoute() ?? true);
    private void RegisterHotkeys()
    {
        _hotkeys.UnregisterAll();
        if (_bindingFocus) return;
        TryRegisterHotkey(_settings.Hotkeys.SelectRegion.Combo, OnSelectRegionHotkey, "Balloon.HotkeyConflict.SelectRegion");
        TryRegisterHotkey(_settings.Hotkeys.ToggleTranslation.Combo, OnToggleHotkey, "Balloon.HotkeyConflict.Toggle");
        TryRegisterHotkey(_settings.Hotkeys.History.Combo, () => Dispatcher.Invoke(() =>
        {
            if (!_selecting && !_switching && !_bindingFocus) OpenHistory();
        }), "Balloon.HotkeyConflict.History");
        TryRegisterHotkey(_settings.Hotkeys.OpenSettings.Combo, OnOpenSettingsHotkey, "Balloon.HotkeyConflict.Settings");
        TryRegisterHotkey(_settings.Hotkeys.OneTimeTranslate.Combo, OnOneTimeTranslateHotkey, "Balloon.HotkeyConflict.OneTime");
        TryRegisterHotkey(_settings.Hotkeys.Retranslate.Combo, OnRetranslateHotkey, "Balloon.HotkeyConflict.Retranslate");
        if (IsHoverComboTrigger(_settings.HoverTranslate.TriggerKey))
            TryRegisterHotkey(_settings.HoverTranslate.TriggerKey, OnHoverTriggerComboHotkey, "Balloon.HotkeyConflict.HoverCombo");
    }

    /// <summary>Registers one hotkey, unless the combo is empty - cleared via Backspace in
    /// Settings means "no hotkey for this action", not a conflict to warn about.</summary>
    private void TryRegisterHotkey(string combo, Action handler, string conflictLocKey)
    {
        if (string.IsNullOrWhiteSpace(combo)) return;
        if (!_hotkeys.Register(combo, handler))
            ShowBalloon(Loc.S("Balloon.HotkeyConflictTitle"), string.Format(Loc.S(conflictLocKey), combo));
    }

    private void OnSelectRegionHotkey() => Dispatcher.Invoke(SelectRegion);

    private void SelectRegion()
    {
        if (!AllowAction()) return;
        _settingsWindow?.EndPreview();
        if (_settingsWindow != null && _settingsWindow.DraftProfile != _settings.ActiveGlossaryProfileId)
        { ShowBalloon(AppDisplayName, "Сохраните профиль / Save profile first"); return; }
        var wasRunning = _engine.IsRunning;
        _engine.Stop(); _oneTimeCts?.Cancel(); DismissOneTimeOverlay();
        var active = GameWindow.Active();
        var client = GameWindow.Match(_settings.Profile.Game.ProcessName, active.Name) ? active.Bounds : Rectangle.Empty;
        if (!string.IsNullOrWhiteSpace(_settings.Profile.Game.ProcessName) && client.IsEmpty)
        {
            if (_settingsWindow != null)
            {
                if (wasRunning) _engine.Start();
                _settingsWindow.PickBoundArea();
            }
            else
            {
                ShowBalloon(AppDisplayName, "Перейдите в игру перед выделением / Focus the game before selecting");
                if (wasRunning) _engine.Start();
            }
            return;
        }

        Rectangle? prevRegion = _settings.Region.HasRegion
            ? GameWindow.Resolve(_settings.Region, client)
            : null;
        var selector = new RegionSelectorWindow(prevRegion);
        if (_selecting) return; _selecting = true; try { selector.ShowDialog(); } finally { _selecting = false; }

        if (selector.SelectedRegion is { } region)
        {
            var zone = GameWindow.Store(region, client);
            if (!zone.HasRegion) { if (wasRunning) _engine.Start(); return; }
            _settings.Region = zone;
            _settings.Profile.Game.Main = zone;
            _settingsWindow?.SyncSavedRegion(zone);
            _engine.ClearContext();
            if (_settings.Save())
                ShowBalloon(Loc.S("Balloon.RegionSetTitle"), string.Format(Loc.S("Balloon.RegionSetText"), region.Width, region.Height, region.X, region.Y));

            if (_settings.AutoStartTranslationAfterRegionSelect) wasRunning = true;
        }

        if (wasRunning) _engine.Start();
    }

    private void OnToggleHotkey() => Dispatcher.Invoke(ToggleTranslation);

    /// <summary>Shared by the hotkey, the tray menu, and the header button - warns instead of silently failing if no area is selected yet.</summary>
    private void ToggleTranslation()
    {
        if (_selecting || _bindingFocus || _switching) return;
        if (!_engine.IsRunning && !AllowAction()) return;
        var leavingPreview = _previewActive;
        _settingsWindow?.EndPreview(); _oneTimeCts?.Cancel(); DismissOneTimeOverlay();
        if (leavingPreview && _engine.IsRunning) return;
        if (!_engine.IsRunning && !_settings.Region.HasRegion)
        {
            System.Windows.MessageBox.Show(
                Loc.S("Warning.NoRegionText"),
                AppDisplayName, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _engine.Toggle();
    }

    private void OnOpenSettingsHotkey() => Dispatcher.Invoke(OpenSettings);

    private void OnOneTimeTranslateHotkey() => Dispatcher.Invoke(OneTimeTranslate);

    /// <summary>
    /// Lets the user pick any area on screen, translates it once, and shows the result in the
    /// same overlay window temporarily - without touching the main capture area or the
    /// continuous translation loop (which keeps running in the background if it was on).
    /// </summary>
    private async void OneTimeTranslate()
    {
        if (!AllowAction()) return;
        _settingsWindow?.EndPreview();
        _oneTimeCts?.Cancel(); DismissOneTimeOverlay();
        var selector = new RegionSelectorWindow();
        if (_selecting) return; _selecting = true; try { selector.ShowDialog(); } finally { _selecting = false; }
        if (selector.SelectedRegion is not { } region) return;

        var ct = ResetOneTimeCts();

        try
        {
            if (_engine.ReplaceModeActive)
            {
                var replacement = await _engine.TranslateOnceReplaceAsync(region, ct);
                if (ct.IsCancellationRequested) { replacement?.Dispose(); return; }

                if (replacement is null)
                {
                    ShowBalloon(AppDisplayName, Loc.S("Balloon.OneTimeNoText"));
                    return;
                }

                ShowOneTimeReplacement(replacement);
                return;
            }

            var translated = await _engine.TranslateOnceAsync(region, ct);
            if (ct.IsCancellationRequested) return;

            if (string.IsNullOrWhiteSpace(translated))
            {
                ShowBalloon(AppDisplayName, Loc.S("Balloon.OneTimeNoText"));
                return;
            }

            ShowOneTimeOverlay(region, translated);
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) ShowBalloon(AppDisplayName, string.Format(Loc.S("Balloon.OneTimeError"), ex.Message));
        }
    }

    private void OnRetranslateHotkey() => Dispatcher.Invoke(RetranslateCurrent);
    private void OnHoverTriggerComboHotkey() => Dispatcher.BeginInvoke(new Action(TriggerInstantTranslate));

    /// <summary>
    /// Forces a fresh OCR+translate of the main capture area, ignoring the "already showing this
    /// text" cache - for when the source text is still on screen but the translation itself came
    /// out garbled and needs a second attempt. Updates the same overlay the continuous loop uses
    /// (not the one-off overlay), since this is meant to correct what's already showing there.
    /// </summary>
    private async void RetranslateCurrent()
    {
        if (!AllowAction()) return;
        _settingsWindow?.EndPreview(); DismissOneTimeOverlay();
        if (!_settings.Region.HasRegion)
        {
            ShowBalloon(AppDisplayName, Loc.S("Warning.NoRegionText"));
            return;
        }

        var ct = ResetOneTimeCts();

        try
        {
            await _engine.RetranslateCurrentAsync(ct);
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) ShowBalloon(AppDisplayName, string.Format(Loc.S("Balloon.RetranslateError"), ex.Message));
        }
    }

    /// <summary>(Re)creates or tears down the instant-translate trigger hook to match the current
    /// setting - call after startup and whenever Settings are saved, same as RegisterHotkeys().
    /// There's no separate on/off flag: an empty TriggerKey (cleared via Backspace in Settings)
    /// means instant translate is off, same as any other cleared hotkey. A modifier+key combo
    /// trigger isn't handled here - it goes through RegisterHotkeys() like the other combos.</summary>
    private void ApplyHoverTranslateSetting()
    {
        _hoverTriggerHook?.Dispose();
        _hoverTriggerHook = null;
        if (_bindingFocus) return;

        var trigger = _settings.HoverTranslate.TriggerKey;
        if (string.IsNullOrWhiteSpace(trigger)) return;
        if (IsHoverComboTrigger(trigger)) return;

        if (TryParseHoverMouseButton(trigger, out var button))
        {
            var mouseHook = new BareMouseButtonHook(button);
            mouseHook.Tapped += () => Dispatcher.BeginInvoke(new Action(TriggerInstantTranslate));
            mouseHook.Start();
            _hoverTriggerHook = mouseHook;
            return;
        }

        if (!Enum.TryParse<System.Windows.Input.Key>(trigger, true, out var key) || !Enum.IsDefined(key) || key == System.Windows.Input.Key.None)
        {
            ShowBalloon(AppDisplayName, Loc.S("Balloon.HoverKeyInvalid"));
            return;
        }

        var keyHook = new BareKeyHook(key);
        keyHook.Tapped += () => Dispatcher.BeginInvoke(new Action(TriggerInstantTranslate));
        keyHook.Start();
        _hoverTriggerHook = keyHook;
    }

    private static bool IsHoverComboTrigger(string trigger) => trigger.Contains('+');

    private static ThemeMode ParseThemeMode(string value) => value switch
    {
        "Light" => ThemeMode.Light,
        "Dark" => ThemeMode.Dark,
        _ => ThemeMode.System,
    };

    private static bool TryParseHoverMouseButton(string trigger, out HoverMouseButton button)
    {
        button = default;
        if (!trigger.StartsWith("Mouse:", StringComparison.OrdinalIgnoreCase)) return false;
        return Enum.TryParse(trigger["Mouse:".Length..], true, out button) && Enum.IsDefined(button);
    }

    /// <summary>
    /// Entry point for every instant-translate trigger (bare key, bare mouse button, or combo
    /// hotkey) - branches on the configured mode instead of translating directly,
    /// since "confirm click" needs to show a point-picker first.
    /// </summary>
    private void TriggerInstantTranslate()
    {
        if (!AllowAction()) return;
        _settingsWindow?.EndPreview();
        _oneTimeCts?.Cancel();
        DismissOneTimeOverlay();
        if (_settings.HoverTranslate.Mode == HoverTranslateMode.ConfirmClick)
        {
            var picker = new ClickPointSelectorWindow();
            _selecting = true; try { picker.ShowDialog(); } finally { _selecting = false; }
            if (picker.SelectedPoint is not { } dip) return;

            // The picker already converted to physical pixels for us (same convention as
            // RegionSelectorWindow), so this is a direct System.Drawing.Point, not a DIP->device
            // conversion here.
            HoverTranslate(new System.Drawing.Point((int)Math.Round(dip.X), (int)Math.Round(dip.Y)));
        }
        else
        {
            HoverTranslate(null);
        }
    }

    /// <summary>
    /// Locate the hovered block in a monitor-wide strip, or confirm a manual rectangle
    /// when the selected engine cannot report text positions.
    /// </summary>
    private async void HoverTranslate(System.Drawing.Point? at)
    {
        System.Drawing.Point cursor;
        if (at is { } given) cursor = given;
        else { GetCursorPos(out var p); cursor = p; }

        var screenBounds = System.Windows.Forms.Screen.FromPoint(cursor).Bounds;

        var automatic = _engine.SupportsBlockDetection;
        var region = _settings.HoverTranslate.CaptureArea(screenBounds, cursor, automatic);
        if (region.IsEmpty) return;
        var ct = ResetOneTimeCts();

        try
        {
            if (!automatic)
            {
                var service = _settings.Translator == Translation.TranslatorKind.OpenAiCompatible
                    ? _settings.ApiKeys.OpenAiCompatibleProvider : _settings.Translator.ToString();
                var picker = new RegionSelectorWindow(region, service);
                _selecting = true;
                try { picker.ShowDialog(); } finally { _selecting = false; }
                if (ct.IsCancellationRequested || picker.SelectedRegion is not { } chosen) return;
                await Task.Delay(100, ct);
                var value = await _engine.TranslateOnceAsync(chosen, ct);
                if (!ct.IsCancellationRequested && !string.IsNullOrWhiteSpace(value)) ShowOneTimeOverlay(chosen, value);
                return;
            }
            if (_engine.ReplaceModeActive)
            {
                var replacement = await _engine.TranslateBlockAtReplaceAsync(region, cursor, ct);
                if (ct.IsCancellationRequested) { replacement?.Dispose(); return; }
                if (replacement is null) return; // stay silent on hover misses, same as below

                ShowOneTimeReplacement(replacement);
                return;
            }

            var (translated, sourceBounds) = await _engine.TranslateBlockAtAsync(region, cursor, ct);
            if (ct.IsCancellationRequested) return;
            if (string.IsNullOrWhiteSpace(translated)) return; // stay silent on hover misses - a balloon for every empty hover would be noisy

            ShowOneTimeOverlay(sourceBounds ?? new Rectangle(cursor, new System.Drawing.Size(1, 1)), translated);
        }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested) ShowBalloon(AppDisplayName, string.Format(Loc.S("Balloon.OneTimeError"), ex.Message));
        }
    }

    /// <summary>
    /// Shows a translation from either OneTimeTranslate() or HoverTranslate(). Two things set
    /// this apart from the continuous-mode overlay in OnTextUpdated():
    ///  - Position is picked dynamically (above vs. below the source text) based on which half of
    ///    the screen it's on, so the translation doesn't land directly on top of the original -
    ///    overlapping it would mean the *next* capture in the same spot picks up a mix of the old
    ///    translation and the new source text.
    ///  - A left-click or Space press anywhere dismisses it immediately (see LeftClickWatcher /
    ///    DismissKeyWatcher), in addition to the auto-hide timer, so re-translating the next line
    ///    of dialogue right after either doesn't fight with a stale translation still on screen.
    ///    Optional - Overlay.DismissOnClickOrSpace turns it off for people who click/hit Space
    ///    often enough during play that this would fire unwanted. Auto-hide itself follows the
    ///    same "Поведение окна" setting as continuous mode (Overlay.AutoHideEnabled/Seconds); if
    ///    both settings are off, the overlay only goes away when replaced by the next translate.
    /// </summary>
    private void ShowOneTimeOverlay(Rectangle region, string translated)
    {
        _quickReplace.Hide();
        BeginQuick();
        RecordHistory(translated, _engine.ManualOriginal);
        _quick.ApplyStyle(_settings.Overlay);
        _quick.FormatSpeaker = _engine.ManualSpeaker;
        _quick.SetText(translated); if (_originalHeld) SyncOpacity();
        _quick.Show();

        var screenBounds = System.Windows.Forms.Screen.FromRectangle(region).Bounds;
        var regionCenterY = region.Top + region.Height / 2;
        var screenCenterY = screenBounds.Top + screenBounds.Height / 2;
        var position = regionCenterY > screenCenterY ? OverlayPosition.AboveCaptureArea : OverlayPosition.BelowCaptureArea;
        _quick.PositionRelativeTo(region, position);

        RestartQuickTimer();
        StartDismissWatchers();
    }

    /// <summary>Replace-text counterpart of <see cref="ShowOneTimeOverlay"/>: the translation is drawn
    /// over the source text itself, so there's no above/below placement to pick. Closes the same way
    /// (auto-hide, left click, Space).</summary>
    private void ShowOneTimeReplacement(ReplacementFrame frame)
    {
        _quick.Hide(); BeginQuick();
        var text = string.Join("\n", frame.Blocks.Select(b => SubtitleTextProcessor.Combine(b.Speaker, b.Text)));
        RecordHistory(text, _engine.ManualOriginal);
        try
        {
            new System.Windows.Interop.WindowInteropHelper(_quickReplace).EnsureHandle();
            if (!_quickReplace.CaptureExcluded || !_quickReplace.Present(frame, _settings.Overlay))
            { ShowOneTimeOverlay(new Rectangle(frame.Origin, frame.Image.Size), text); return; }
        }
        finally { frame.Dispose(); }

        RestartQuickTimer();
        StartDismissWatchers();
    }

    private void StartDismissWatchers()
    {
        if (!_settings.Overlay.DismissOnClickOrSpace) return;
        _leftClickWatcher ??= CreateLeftClickWatcher();
        _leftClickWatcher.Start();
        _dismissKeyWatcher ??= CreateDismissKeyWatcher();
        if (Enum.TryParse<System.Windows.Input.Key>(_settings.DismissKey, true, out var key) && Enum.IsDefined(key))
            _dismissKeyWatcher.Start(key);
    }

    private LeftClickWatcher CreateLeftClickWatcher()
    {
        var watcher = new LeftClickWatcher();
        watcher.Clicked += () => Dispatcher.BeginInvoke(new Action(DismissOneTimeOverlay));
        return watcher;
    }

    private DismissKeyWatcher CreateDismissKeyWatcher()
    {
        var watcher = new DismissKeyWatcher();
        watcher.Pressed += () => { if (!_bindingFocus) Dispatcher.BeginInvoke(new Action(DismissOneTimeOverlay)); };
        return watcher;
    }

    private OverlayWindow _quick = null!;
    private ReplaceOverlayWindow _quickReplace = null!;
    private readonly DispatcherTimer _quickTimer = new();
    private bool _quickVisible, _originalHeld, _selecting, _switching;
    private void BeginQuick() { _quickVisible = true; SyncOpacity(); }
    private void SyncOpacity()
    {
        foreach (Window w in new Window[] { _overlay, _replaceOverlay, _quick, _quickReplace })
        {
            w.BeginAnimation(OpacityPropertyForWindow, null);
            w.Opacity = _originalHeld || (_quickVisible && (w == _overlay || w == _replaceOverlay)) ? 0 : 1;
        }
    }
    private static readonly DependencyProperty OpacityPropertyForWindow = Window.OpacityProperty;
    private void RestartQuickTimer()
    {
        _quickTimer.Stop(); _quickTimer.Tick -= QuickTick; _quickTimer.Tick += QuickTick;
        if (_settings.Overlay.AutoHideEnabled)
        {
            _quickTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(_settings.Overlay.AutoHideSeconds, 1, 120)); _quickTimer.Start();
        }
    }
    private void QuickTick(object? sender, EventArgs e) => DismissOneTimeOverlay();
    private void DismissOneTimeOverlay()
    {
        _quickTimer.Stop(); _quick.Hide(); _quickReplace.Hide(); _quickVisible = false; SyncOpacity();
        _leftClickWatcher?.Stop(); _dismissKeyWatcher?.Stop();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    readonly DispatcherTimer _monitor = new() { Interval = TimeSpan.FromMilliseconds(65) };
    long _checkGame;
    async void MonitorTick(object? sender, EventArgs e)
    {
        bool held = !_bindingFocus && Enum.TryParse<System.Windows.Input.Key>(_settings.OriginalKey, true, out var key) && Enum.IsDefined(key) &&
            (GetAsyncKeyState(System.Windows.Input.KeyInterop.VirtualKeyFromKey(key)) & 0x8000) != 0;
        if (held != _originalHeld) { _originalHeld = held; SyncOpacity(); }
        if (Environment.TickCount64 < _checkGame || _switching || _selecting || _previewActive || _settingsWindow != null) return;
        _checkGame = Environment.TickCount64 + 500;
        if (!_settings.GlossaryProfiles.Any(p => p.Game.AutoDetect)) return;
        var active = GameWindow.Active();
        var profile = _settings.GlossaryProfiles.FirstOrDefault(p => p.Game.AutoDetect && GameWindow.Match(p.Game.ProcessName, active.Name));
        if (profile != null && profile.Id != _settings.ActiveGlossaryProfileId) await SwitchProfile(profile.Id);
    }
    async Task SwitchProfile(string id)
    {
        if (_switching || _selecting || _settingsWindow != null) { ShowBalloon(AppDisplayName, "Сначала закройте настройки / Close settings first"); return; }
        _switching = true;
        try
        {
            var next = _settings.Clone();
            next.Profile.Game.Store(next);
            next.ActiveGlossaryProfileId = id;
            next.Profile.Game.Activate(next);
            if (!next.Save()) return;
            _oneTimeCts?.Cancel(); DismissOneTimeOverlay(); _history.Clear();
            _settings = next; _overlay.ApplyStyle(next.Overlay);
            await _engine.ApplySettingsAsync(next); RebuildTrayMenu();
        }
        finally { _switching = false; }
    }

    private bool _previewActive;
    private bool _resumeAfterPreview;
    private OverlayWindow? _previewPanel;
    private ReplaceOverlayWindow? _previewReplacement;

    private void ShowPreview(OverlaySettings? style)
    {
        if (style is null)
        {
            if (!_previewActive) return;
            _previewActive = false;
            _previewPanel?.Close();
            _previewReplacement?.Close();
            _previewPanel = null;
            _previewReplacement = null;
            var resume = _resumeAfterPreview;
            _resumeAfterPreview = false;
            if (resume && !Dispatcher.HasShutdownStarted) _engine.Start();
            return;
        }

        if (!_previewActive)
        {
            _resumeAfterPreview = _engine.IsRunning;
            _oneTimeCts?.Cancel();
            _engine.Stop();
            _previewActive = true;
            _autoHideTimer?.Stop();
            _overlay.Hide();
            _replaceOverlay.Hide();
            DismissOneTimeOverlay();
        }

        var speaker = Loc.S("Settings.OverlayPreviewSpeaker");
        var text = Loc.S("Settings.OverlayPreviewSample");
        var r = _settings.Region;
        var area = _settingsWindow?.PreviewArea() ?? new Rectangle(r.X, r.Y, r.Width, r.Height);
        var screen = area.Width > 0 && area.Height > 0 && System.Windows.Forms.Screen.AllScreens.Any(m => m.Bounds.IntersectsWith(area))
            ? System.Windows.Forms.Screen.FromRectangle(area)
            : null;
        var bounds = (screen ?? System.Windows.Forms.Screen.FromHandle(
            new System.Windows.Interop.WindowInteropHelper(_settingsWindow!).Handle)).WorkingArea;
        if (screen is null)
            area = new Rectangle(bounds.Left + bounds.Width / 4, bounds.Top + bounds.Height / 5,
                                 bounds.Width / 2, bounds.Height / 8);

        if (style.DisplayMode == OverlayDisplayMode.Panel)
        {
            _previewReplacement?.Hide();
            _previewPanel ??= new OverlayWindow();
            _previewPanel.ApplyStyle(style);
            _previewPanel.SetText(SubtitleTextProcessor.Combine(speaker, text));
            _previewPanel.Show();
            _previewPanel.PositionRelativeTo(area, style.Position);
            return;
        }

        _previewPanel?.Hide();
        _previewReplacement ??= new ReplaceOverlayWindow();
        // Exercise the real replacement layout without capturing or sending any pixels.
        var scale = System.Windows.Media.VisualTreeHelper.GetDpi(_settingsWindow!).DpiScaleX;
        int w = Math.Max(100, Math.Min((int)(650 * scale), bounds.Width - 24));
        int h = Math.Max(80, Math.Min((int)(124 * scale), bounds.Height - 24));
        var origin = new System.Drawing.Point(
            Math.Clamp(area.Left + (area.Width - w) / 2, bounds.Left, Math.Max(bounds.Left, bounds.Right - w)),
            Math.Clamp(area.Top + (area.Height - h) / 2, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - h)));
        var block = new ReplacementBlock(new Rectangle(16, 16, w - 32, h - 32),
            speaker, text, 31 * scale, 2, BlockAlignment.Center);
        using var sample = new ReplacementFrame(new Bitmap(w, h), origin, new[] { block });
        using (var graphics = Graphics.FromImage(sample.Image))
            graphics.Clear(Color.FromArgb(22, 36, 57));
        if (!_previewReplacement.Present(sample, style))
        {
            _previewPanel ??= new OverlayWindow();
            _previewPanel.ApplyStyle(style);
            _previewPanel.SetText(SubtitleTextProcessor.Combine(speaker, text));
            _previewPanel.Show(); _previewPanel.PositionRelativeTo(area, style.Position);
        }
    }

    private void OpenSettings()
    {
        if (_selecting || _switching) return;
        if (_settingsWindow != null && !_settingsWindow.IsVisible) return;
        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, _engine.IsRunning);
        _settingsWindow.CurrentStats = () => _engine.Metrics;
        _settingsWindow.EditingShortcut += active =>
        {
            if (_bindingFocus == active || Dispatcher.HasShutdownStarted) return;
            _bindingFocus = active;
            RegisterHotkeys();
            ApplyHoverTranslateSetting();
        };
        _settingsWindow.CapturePause += PauseForSelection;
        _settingsWindow.PreviewChanged += ShowPreview;
        _settingsWindow.RequestSelectRegion += () =>
        {
            if (_settingsWindow != null && _settingsWindow.DraftProfile != _settings.ActiveGlossaryProfileId)
            { ShowBalloon(AppDisplayName, "Сохраните профиль / Save profile first"); return; }
            SelectRegion();
        };
        _settingsWindow.RequestToggleTranslation += () => Dispatcher.Invoke(ToggleTranslation);
        _settingsWindow.SettingsSaved += async (updated, autoStart) =>
        {
            var restartAfterSave = _previewActive && _resumeAfterPreview;
            _resumeAfterPreview = false;
            _settingsWindow?.EndPreview();
            _oneTimeCts?.Cancel(); DismissOneTimeOverlay();
            if (_settings.ActiveGlossaryProfileId != updated.ActiveGlossaryProfileId) _history.Clear();
            _settings = updated;
            Loc.Current = _settings.UiLanguage == "en" ? AppLanguage.English : AppLanguage.Russian;
            ThemeManager.Apply(ParseThemeMode(_settings.UiTheme));
            _overlay.ApplyStyle(_settings.Overlay);
            if (!_settings.Overlay.DismissOnClickOrSpace)
            {
                // Take effect immediately rather than waiting for the current one-off overlay (if
                // any) to be dismissed some other way first.
                _leftClickWatcher?.Stop();
                _dismissKeyWatcher?.Stop();
            }
            RegisterHotkeys();
            ApplyHoverTranslateSetting();
            if (!string.IsNullOrWhiteSpace(_settings.HoverTranslate.TriggerKey))
                _lastHoverTriggerKey = _settings.HoverTranslate.TriggerKey;
            if (_hoverTrayMenuItem is not null)
            {
                _suppressHoverTrayToggle = true;
                _hoverTrayMenuItem.Checked = !string.IsNullOrWhiteSpace(_settings.HoverTranslate.TriggerKey);
                _suppressHoverTrayToggle = false;
            }
            await _engine.ApplySettingsAsync(_settings);
            if (restartAfterSave || autoStart)
            {
                if (_previewActive) _resumeAfterPreview = true;
                else if (!Dispatcher.HasShutdownStarted) _engine.Start();
            }
            RebuildTrayMenu();

            if (_settings.Overlay.DisplayMode == OverlayDisplayMode.ReplaceText && !_engine.ReplaceModeActive)
                ShowBalloon(AppDisplayName, Loc.S("Balloon.ReplaceUnavailable"));
            else if (_settings.Overlay.DisplayMode == OverlayDisplayMode.Panel)
                _replaceOverlay.Hide();
        };
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            if (!_shownStillRunningBalloon)
            {
                _shownStillRunningBalloon = true;
                ShowBalloon(AppDisplayName, Loc.S("Balloon.StillRunning"));
            }
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void OnTextUpdated(string translated)
    {
        if (_previewActive) return;
        Dispatcher.Invoke(() =>
        {

            if (string.IsNullOrWhiteSpace(translated))
            {
                _overlay.Hide();
                _autoHideTimer?.Stop();
                return;
            }

            RecordHistory(translated);
            _overlay.FormatSpeaker = _engine.HasSpeaker;
            _overlay.SetText(translated);
            var region = _engine.LastArea;
            _overlay.Show();
            var pos = _settings.Overlay.Position;
            if (!_overlay.CaptureExcluded)
            {
                var screen = System.Windows.Forms.Screen.FromRectangle(region).Bounds;
                pos = region.Top - screen.Top > screen.Bottom - region.Bottom ? OverlayPosition.AboveCaptureArea : OverlayPosition.BelowCaptureArea;
            }
            _overlay.PositionRelativeTo(region, pos);
            if (_quickVisible || _originalHeld) SyncOpacity();
            RestartAutoHideTimer();
        });
    }

    /// <summary>Continuous mode in the replace-text display: draws the translated blocks over the source
    /// text, or takes them down when the frame is null.</summary>
    private void OnReplacementUpdated(ReplacementFrame? frame)
    {
        if (_previewActive) { frame?.Dispose(); return; }
        Dispatcher.Invoke(() =>
        {

            if (frame is null)
            {
                _replaceOverlay.Hide();
                if (_engine.ReplaceModeActive) _overlay.Hide();
                _autoHideTimer?.Stop();
                return;
            }

            try
            {
                _overlay.Hide();
                var combined = string.Join("\n", frame.Blocks.Select(b => SubtitleTextProcessor.Combine(b.Speaker, b.Text)));
                RecordHistory(combined);
                if (!_replaceOverlay.Present(frame, _settings.Overlay)) { OnTextUpdated(combined); return; }
                if (_quickVisible || _originalHeld) SyncOpacity();
            }
            finally
            {
                frame.Dispose();
            }

            // No auto-hide here: the overlay sits on the source text and the engine takes it down
            // itself when that text goes away. An auto-hide timeout would just make it vanish while
            // the original is still on screen (and nothing would ever bring it back).
            _autoHideTimer?.Stop();
        });
    }

    /// <summary>(Re)starts the auto-hide countdown if enabled in settings; a fresh line of text always resets the timer.</summary>
    private void RestartAutoHideTimer()
    {
        _autoHideTimer?.Stop();
        var seconds = _settings.Overlay.AutoHideEnabled ? _settings.Overlay.AutoHideSeconds : (int?)null;
        if (seconds is null or <= 0) return;

        _autoHideTimer ??= new DispatcherTimer();
        _autoHideTimer.Interval = TimeSpan.FromSeconds(seconds.Value);
        _autoHideTimer.Tick -= OnAutoHideTick;
        _autoHideTimer.Tick += OnAutoHideTick;
        _autoHideTimer.Start();
    }

    private void OnAutoHideTick(object? sender, EventArgs e)
    {
        _autoHideTimer?.Stop();
        _overlay.Hide();
        _replaceOverlay.Hide();
    }

    private string? _lastErrorMessage;
    private DateTime _lastErrorAt;

    // The same error tends to repeat on every poll (a translator rate-limiting us, say). Windows
    // queues balloon notifications and keeps showing them one after another - even after the app
    // is closed - so an identical message is only shown once a minute.
    private void OnEngineError(string message) => Dispatcher.Invoke(() =>
    {
        var now = DateTime.UtcNow;
        if (message == _lastErrorMessage && now - _lastErrorAt < TimeSpan.FromSeconds(60)) return;
        _lastErrorMessage = message;
        _lastErrorAt = now;
        ShowBalloon(AppDisplayName, message);
    });

    private static System.Drawing.Icon GetAppIcon()
    {
        try
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            using var module = process.MainModule;
            var exePath = module?.FileName;
            if (exePath != null)
            {
                var extracted = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (extracted != null) return extracted;
            }
        }
        catch { /* fall back below */ }
        return System.Drawing.SystemIcons.Application;
    }

    bool _restartCapture;
    void PauseForSelection(bool pause)
    {
        _selecting = pause;
        if (pause) { _restartCapture = _engine.IsRunning; _oneTimeCts?.Cancel(); _engine.Stop(); DismissOneTimeOverlay(); }
        else if (_restartCapture) { _restartCapture = false; _engine.Start(); }
    }
    private void RecordHistory(string text, string? original = null, long order = 0)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var trimmed = text.Trim();
        if (order == 0) order = original == null ? _engine.Order : DateTime.UtcNow.Ticks;
        original ??= _engine.Original;
        if (_history.Count > 0 && _history[0].Original == original && string.Equals(_history[0].TranslatedText, trimmed, StringComparison.Ordinal))
            return;
        var stamp = new DateTime(order, DateTimeKind.Utc).ToLocalTime();
        if (_history.Any(x => x.Timestamp == stamp && x.Original == original)) return;
        var index = _history.TakeWhile(x => x.Timestamp > stamp).Count();
        _history.Insert(index, new TranslationHistoryItem(stamp, trimmed, original));
        while (_history.Count > MaxHistoryItems)
            _history.RemoveAt(_history.Count - 1);
    }

    private void OpenHistory()
    {
        if (_historyWindow is { IsVisible: true })
        {
            _historyWindow.Activate();
            return;
        }
        _historyWindow = new HistoryWindow(_history, () => { _history.Clear(); _engine.ClearContext(); }, async (item, action, source, target) =>
        {
            if (!_history.Contains(item)) throw new InvalidOperationException("Запись больше не доступна / History item expired");
            if (action == "repeat")
            {
                if (!AllowAction()) return;
                var value = await _engine.Repeat(source, ResetOneTimeCts()); RecordHistory(value, source); return;
            }
            if (_settingsWindow != null || _switching || _selecting) throw new InvalidOperationException("Закройте настройки и дождитесь завершения операции / Close settings and wait for the operation to finish");
            var next = _settings.Clone();
            if (action == "fix")
            {
                var oldRows = item.Original.ReplaceLineEndings("\n").Split('\n');
                var newRows = source.ReplaceLineEndings("\n").Split('\n');
                if (oldRows.Length != newRows.Length)
                    throw new InvalidOperationException("Сохраните число строк / Keep the same line count");
                var corrections = next.Profile.Game.Corrections;
                foreach (var k in corrections.Keys.Where(k => corrections[k] == item.Original).ToArray()) corrections[k] = source;
                corrections[item.Original] = source;
            }
            else
            {
                var entry = GlossaryProcessor.FindSpeakerEntry(source, next.ActiveGlossaryEntries);
                if (entry == null) next.ActiveGlossaryEntries.Add(new() { SourceTerm = source, TargetTerm = target });
                else entry.TargetTerm = target;
            }
            if (next.Save())
            {
                _switching = true;
                try { _oneTimeCts?.Cancel(); DismissOneTimeOverlay(); _settings = next; await _engine.ApplySettingsAsync(next); }
                finally { _switching = false; }
            }
        });
        _historyWindow.Closed += (_, _) => _historyWindow = null;
        _historyWindow.Show();
        _historyWindow.Activate();
    }

    private static string WithHotkey(string label, string? combo) =>
        string.IsNullOrWhiteSpace(combo) ? label : $"{label} ({combo})";

    private void SetupTrayIcon()
    {
        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Icon = GetAppIcon(),
            Visible = true,
            Text = Loc.S("Tray.StatusPaused")
        };
        _trayIcon.DoubleClick += (_, _) => OpenSettings();
        _trayIcon.BalloonTipClicked += (_, _) => OpenSettings();
        RebuildTrayMenu();
    }

    private void UpdateTrayRunningState()
    {
        if (_trayIcon is null) return;
        var text = _engine.IsRunning ? Loc.S("Tray.StatusActive") : Loc.S("Tray.StatusPaused");
        _trayIcon.Text = text.Length <= 63 ? text : text[..63];
        RebuildTrayMenu();
    }

    private void RebuildTrayMenu()
    {
        if (_trayIcon is null) return;

        var oldMenu = _trayIcon.ContextMenuStrip;
        var menu = new System.Windows.Forms.ContextMenuStrip();

        menu.Items.Add(WithHotkey(Loc.S("Tray.SelectRegion"), _settings.Hotkeys.SelectRegion.Combo), null, (_, _) => SelectRegion());

        var toggleItem = new System.Windows.Forms.ToolStripMenuItem(
            WithHotkey(Loc.S("Tray.ToggleTranslation"), _settings.Hotkeys.ToggleTranslation.Combo),
            null,
            (_, _) => ToggleTranslation())
        {
            Checked = _engine.IsRunning
        };
        menu.Items.Add(toggleItem);

        menu.Items.Add(WithHotkey(Loc.S("Tray.TranslateOnce"), _settings.Hotkeys.OneTimeTranslate.Combo), null, (_, _) => OneTimeTranslate());

        var hoverItem = new System.Windows.Forms.ToolStripMenuItem(Loc.S("Tray.HoverTranslate"))
        {
            CheckOnClick = true,
            Checked = !string.IsNullOrWhiteSpace(_settings.HoverTranslate.TriggerKey)
        };
        hoverItem.CheckedChanged += (_, _) =>
        {
            if (_suppressHoverTrayToggle) return;
            if (_switching || _selecting || _settingsWindow?.CanSyncHover(_settings.HoverTranslate) == false)
            {
                _suppressHoverTrayToggle = true;
                try { hoverItem.Checked = !string.IsNullOrWhiteSpace(_settings.HoverTranslate.TriggerKey); }
                finally { _suppressHoverTrayToggle = false; }
                ShowBalloon(AppDisplayName, "Завершите выбор области или сохраните назначение клавиши / Finish selection or save the shortcut first");
                return;
            }
            var triggerBefore = _settings.HoverTranslate.TriggerKey;
            if (hoverItem.Checked)
            {
                _settings.HoverTranslate.TriggerKey = string.IsNullOrWhiteSpace(_settings.HoverTranslate.TriggerKey)
                    ? _lastHoverTriggerKey
                    : _settings.HoverTranslate.TriggerKey;
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(_settings.HoverTranslate.TriggerKey))
                    _lastHoverTriggerKey = _settings.HoverTranslate.TriggerKey;
                _settings.HoverTranslate.TriggerKey = "";
            }
            if (!_settings.Save())
            {
                _settings.HoverTranslate.TriggerKey = triggerBefore;
                _suppressHoverTrayToggle = true;
                try { hoverItem.Checked = !string.IsNullOrWhiteSpace(triggerBefore); }
                finally { _suppressHoverTrayToggle = false; }
                return;
            }
            _settingsWindow?.SyncHover(_settings.HoverTranslate);
            if (IsHoverComboTrigger(triggerBefore) || IsHoverComboTrigger(_settings.HoverTranslate.TriggerKey))
                RegisterHotkeys();
            ApplyHoverTranslateSetting();
        };
        _hoverTrayMenuItem = hoverItem;
        menu.Items.Add(hoverItem);

        if (_settings.GlossaryProfiles.Count > 0)
        {
            var glossaryMenu = new System.Windows.Forms.ToolStripMenuItem(Loc.S("Tray.GlossaryProfile"));
            foreach (var profile in _settings.GlossaryProfiles)
            {
                var captured = profile;
                var pItem = new System.Windows.Forms.ToolStripMenuItem(captured.Name)
                {
                    Checked = captured.Id == _settings.ActiveGlossaryProfileId
                };
                pItem.Click += async (_, _) =>
                {
                    if (_settings.ActiveGlossaryProfileId == captured.Id) return;
                    await SwitchProfile(captured.Id);
                };
                glossaryMenu.DropDownItems.Add(pItem);
            }
            menu.Items.Add(glossaryMenu);
        }

        menu.Items.Add(WithHotkey(Loc.S("Tray.History"), _settings.Hotkeys.History.Combo), null, (_, _) => OpenHistory());
        menu.Items.Add(WithHotkey(Loc.S("Tray.Settings"), _settings.Hotkeys.OpenSettings.Combo), null, (_, _) => OpenSettings());
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(Loc.S("Tray.Help"), null, (_, _) => ShowWelcomeWindow());
        menu.Items.Add(Loc.S("Tray.About"), null, (_, _) => ShowAboutDialog());
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(Loc.S("Tray.Exit"), null, (_, _) => { _resumeAfterPreview = false; Shutdown(); });

        _trayIcon.ContextMenuStrip = menu;
        oldMenu?.Dispose();
    }

    private void ShowAboutDialog()
    {
        var about = new Onboarding.AboutWindow();
        about.ShowDialog();
    }

    private void ShowBalloon(string title, string text)
    {
        if (_trayIcon == null) return;
        _trayIcon.BalloonTipTitle = title;
        _trayIcon.BalloonTipText = text.Length > 240 ? text[..240] : text;
        _trayIcon.ShowBalloonTip(4000);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeys?.Dispose();
        _hoverTriggerHook?.Dispose();
        _leftClickWatcher?.Dispose();
        _dismissKeyWatcher?.Dispose();
        ThemeManager.Unsubscribe();
        _engine?.Dispose();
        _monitor.Stop(); _oneTimeCts?.Cancel();
        if (_trayIcon != null) { _trayIcon.Visible = false; _trayIcon.Dispose(); }
        base.OnExit(e);
    }
}
