using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ScreenTranslator.Models;
using ScreenTranslator.Ocr;
using ScreenTranslator.Translation;
using TextBox = System.Windows.Controls.TextBox;

namespace ScreenTranslator.SettingsUi;
public partial class SettingsWindow
{
    private CancellationTokenSource _checks = new();
    private object?[] _savedRoute = [];
    private bool _changingBinding;
    public event Action<bool>? EditingShortcut;

    // Compare the fields used for sending and capturing, without serializing credentials.
    static string RegionKey(CaptureRegionSettings? r) => r?.HasRegion == true
        ? $"{r.X},{r.Y},{r.Width},{r.Height},{r.Relative},{r.BaseWidth},{r.BaseHeight}" : "";
    public void SyncWelcome() => _working.ShowWelcomeOnStartup = false;
    public void PickBoundArea()
    {
        GameTab.IsSelected = true;
        PickZone(MainZone, new RoutedEventArgs());
    }
    public void SyncSavedRegion(CaptureRegionSettings zone)
    {
        _newMainAreas.Remove(_editingGlossaryProfileId);
        SyncRegion(zone.Copy());
        _savedRoute = Route();
    }
    object?[] Route() =>
    [
        _editingGlossaryProfileId, ProcessBox.Text.Trim(), RegionKey(_working.Region),
        RegionKey(_working.Profile.Game.Speaker), string.Join(";", _working.Profile.Game.Extras.Select(RegionKey)), NoNames.IsChecked,
        SourceLanguageCombo.SelectedItem, TargetLanguageCombo.SelectedItem,
        TranslatorCombo.SelectedItem, OcrEngineCombo.SelectedItem, OpenAiCompatibleProviderCombo.SelectedItem,
        OpenAiCompatibleUrlBox.Text, OpenAiCompatibleModelCombo.Text, OpenAiCompatibleKeyBox.Text,
        GoogleKeyBox.Text, DeepLKeyBox.Text, DeepLProCheck.IsChecked,
        PapagoIdBox.Text, PapagoSecretBox.Text, YandexKeyBox.Text, YandexFolderBox.Text,
        ProxyListBox.Text, RotateProxyCheck.IsChecked, AutoStartAfterRegionSelectCheck.IsChecked,
        AiContextBox.Text, AiUseHistoryCheck.IsChecked, AiUseGlossaryCheck.IsChecked,
        ManualHoverSize.Visibility == Visibility.Visible ? HoverWBox.Text : null,
        ManualHoverSize.Visibility == Visibility.Visible ? HoverHBox.Text : null, LimitBox.Text, TesseractPathBox.Text, EasyOcrPythonBox.Text, EasyOcrGpuCheck.IsChecked
    ];

    public bool CanUseSavedRoute()
    {
        if (_changingBinding || !IsVisible || !SaveButton.IsEnabled) return false;
        if (_savedRoute.SequenceEqual(Route())) return true;
        Warn(L("Сначала сохраните изменения перевода или закройте настройки.",
               "Save your translation changes first or close settings."));
        return false;
    }

    void Warn(string message)
    {
        _statusClearTimer?.Stop();
        StatusText.Foreground = System.Windows.Media.Brushes.IndianRed;
        StatusText.Text = message;
    }

    void InvalidateChecks()
    {
        var previous = _checks;
        _checks = new();
        previous.Cancel(); previous.Dispose();
        TestTranslatorResultText.Visibility = Visibility.Collapsed;
        ConnectionStatus.Text = "";
    }

    void HookEditor()
    {
        _savedRoute = Route();
        foreach (var field in new[] { TranslatorCombo, SourceLanguageCombo, TargetLanguageCombo, OpenAiCompatibleProviderCombo })
            field.SelectionChanged += (_, _) => InvalidateChecks();
        foreach (var field in new[] { OpenAiCompatibleUrlBox, ProxyListBox, PapagoIdBox, YandexFolderBox })
            field.TextChanged += (_, _) => InvalidateChecks();
        OpenAiCompatibleModelCombo.AddHandler(TextBox.TextChangedEvent, new TextChangedEventHandler((_, _) => InvalidateChecks()), true);
        OpenAiCompatibleModelCombo.SelectionChanged += (_, _) => InvalidateChecks();
        foreach (var field in new[] { GoogleKeyBox, DeepLKeyBox, PapagoSecretBox, YandexKeyBox, OpenAiCompatibleKeyBox })
            field.ValueChanged += InvalidateChecks;
        foreach (var field in new[] { DeepLProCheck, RotateProxyCheck })
        {
            field.Checked += (_, _) => InvalidateChecks();
            field.Unchecked += (_, _) => InvalidateChecks();
        }
        foreach (var box in KeyBoxes())
        {
            box.GotKeyboardFocus += (_, _) => SetEditing(true);
            box.LostKeyboardFocus += (_, _) => SetEditing(false);
        }
        Closed += (_, _) =>
        {
            SetEditing(false);
            _statusClearTimer?.Stop();
            _checks.Cancel(); _checks.Dispose();
        };
    }

    void SetEditing(bool active)
    {
        if (_changingBinding == active) return;
        _changingBinding = active;
        EditingShortcut?.Invoke(active);
    }

    bool ValidRows()
    {
        int pos = EditorRules.BadTerm(_glossaryRows.Select(r => new GlossaryEntry
            { SourceTerm = r.SourceTerm, TargetTerm = r.TargetTerm, Notes = r.Notes }));
        if (pos == 0) return true;
        GlossaryTab.IsSelected = true;
        FilterBox.Clear();
        Warn(L($"Строка {pos}. Введите оригинал без повторов.", $"Row {pos}. Enter a unique source term."));
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() =>
        {
            if (GlossaryItemsControl.ItemContainerGenerator.ContainerFromIndex(pos-1) is FrameworkElement row)
            { row.BringIntoView(); row.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); }
        }));
        return false;
    }

    void ValidateProfile()
    {
        string name = GlossaryProfileNameBox.Text.Trim();
        if (name.Length == 0 || _working.GlossaryProfiles.Any(p => p.Id != _editingGlossaryProfileId &&
                string.Equals(p.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)))
        {
            GameTab.IsSelected = true; GameTitle.Focus(); GameTitle.SelectAll();
            throw new InvalidOperationException(L("Введите уникальное название профиля.", "Enter a unique profile name."));
        }
        if (DetectGame.IsChecked == true && _working.GlossaryProfiles.Any(p => p.Id != _editingGlossaryProfileId &&
            p.Game.AutoDetect && EditorRules.SameGame(p.Game.ProcessName, ProcessBox.Text)))
        {
            GameTab.IsSelected = true; DetectGame.Focus();
            throw new InvalidOperationException(L("Для этой игры уже включен автовыбор другого профиля.", "Another profile already uses auto-selection for this game."));
        }
    }

    string UniqueName(string original)
    {
        var name = string.IsNullOrWhiteSpace(original) ? NextDefaultGlossaryProfileName() : original.Trim();
        var candidate = name; int n = 2;
        while (_working.GlossaryProfiles.Any(p => string.Equals(candidate, p.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
            candidate = $"{name} ({n++})";
        return candidate;
    }
}
