using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ScreenTranslator.Models;
using ScreenTranslator.Ocr;
using TextBox = System.Windows.Controls.TextBox;

namespace ScreenTranslator.SettingsUi;

public partial class SettingsWindow
{
    readonly Stack<(int Index, GlossaryEntryViewModel Row)> _deletedTerms = new();

    void SetupSimpleControls()
    {
        foreach (TabItem tab in Navigation.Items)
        {
            var title = tab.Header?.ToString() ?? "";
            if (title.Length > 0 && !char.IsLetter(title[0]) && title.Contains(' '))
                tab.Header = title[(title.IndexOf(' ') + 1)..];
        }
        HotkeysTab.Header = L("Клавиши", "Hotkeys");
        AreaLabel.Text = L("Выделить область", "Select area");
        void LayoutHeader()
        {
            bool compact = ActualWidth < 740;
            Navigation.Tag = compact ? "compact" : "full";
            AreaLabel.Visibility = RunLabel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        }
        SizeChanged += (_, _) => LayoutHeader();
        Loaded += (_, _) => LayoutHeader();
        SourceLanguageHeaderText.Text = L("Язык на экране", "On-screen language");
        TargetLanguageHeaderText.Text = L("Переводить на", "Translate into");
        CloudNotice.Text = L("Выбранный сервис получит распознанный текст. Тест отправляет пробную фразу и может расходовать квоту.",
            "The selected service receives recognized text. Testing sends a sample and may use your quota.");
        TestTranslatorButton.Content = L("Проверить перевод", "Test translation");
        GoogleOptions.Header = L("Ключ Google Cloud (по желанию)", "Google Cloud key (optional)");

        GoogleHeaderText.Visibility = Visibility.Collapsed;
        GoogleHintText.Text = L("Без ключа используется бесплатный сервис с ограничениями. С ключом действуют условия вашего тарифа.",
            "Without a key the free service has limits. With a key your plan applies.");
        AiOptions.Header = L("Описание игры, глоссарий и история", "Game description, glossary and history");
        BehaviorHeaderText.Text = L("Запуск и скорость перевода", "Startup and translation speed");
        TimingOptions.Header = L("Точный интервал и проверка связи", "Custom interval and connection test");
        SkipUnchangedText.Text = L("Реже распознавать текст, если изображение не меняется", "Read unchanged frames less often");
        OcrEngineHeaderText.Text = L("Как читать текст на экране", "Text recognition");
        OcrSetup.Content = L("Открыть настройки распознавания", "Open recognition settings");
        void OcrLink()
        {
            var automatic = OcrEngineCombo.SelectedItem is EnumOption<OcrEngineKind> { Value: OcrEngineKind.WindowsOcr };
            ManualHoverSize.Visibility = OcrSetup.Visibility = automatic ? Visibility.Collapsed : Visibility.Visible;
        }
        OcrEngineCombo.SelectionChanged += (_, _) => OcrLink();
        OcrLink();
        SetupSpeed();

        HotkeysHintText.Text = L("Нажмите на поле и зажмите Ctrl, Alt, Shift или Win вместе с другой клавишей. Backspace убирает сочетание.",
            "Click a field, then press Ctrl, Alt, Shift or Win together with another key. Backspace clears the shortcut.");
        HotkeyOnceLabel.Text = L("Разовый перевод другой области", "Translate another area once");
        ResetKeys.Content = L("По умолчанию", "Defaults");
        HistoryLabel.Text = L("Открыть историю переводов", "Open translation history");
        DismissLabel.Text = L("Закрыть разовый перевод", "Dismiss one-time translation");
        KeyWarning.Foreground = System.Windows.Media.Brushes.IndianRed;
        foreach (var box in KeyBoxes()) box.TextChanged += (_, _) => ShowKeyConflict();
        HoverModeOffRadio.Checked += (_, _) => ShowKeyConflict();
        HoverModeOffRadio.Unchecked += (_, _) => ShowKeyConflict();
        ShowKeyConflict();
        HoverSectionHintText.Text = L("Назначьте клавишу, сочетание или кнопку мыши, кроме левой. Windows OCR сам находит текст под курсором. В Tesseract и EasyOCR подтвердите рамку клавишей Enter или выделите область мышью.",
            "Choose a key, shortcut or mouse button other than left-click to translate near the cursor. Windows OCR finds the text automatically. With Tesseract or EasyOCR, press Enter to confirm or drag to select an area.");
        DisplayModePanelRadio.Content = L("Показывать перевод в отдельном окне", "Show translation in a separate window");
        DisplayModeReplaceRadio.Content = L("Заменять текст на экране", "Replace on-screen text");
        LooksTitle.Text = L("Готовое оформление", "Quick styles");
        LookClassic.Content = L("Классическое", "Classic");
        LookCaption.Content = L("Субтитры", "Subtitles");
        LookLarge.Content = L("Крупный текст", "Large text");
        LooksHint.Text = L("Стиль меняет шрифт, цвета, контур и расположение. Включите предпросмотр, чтобы увидеть результат.",
            "Styles change text size, colors, outline and placement. Turn on Preview to try them.");
        SpeakerColorLabel.Text = L("Цвет имени", "Name color");
        SpeakerHelp.Text = L("Контур и тень применяются и к имени, и к тексту.", "Outline and shadow apply to both the name and the text.");
        ResetSpeaker.Content = L("По умолчанию", "Defaults");
        ChooseSpeaker.Content = ChooseTextColor.Content = ChooseBackground.Content = L("Выбрать", "Choose");
        SpeakerColorPreview.ToolTip = TextColorPreview.ToolTip;
        SpeakerColorBox.LostKeyboardFocus += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(SpeakerColorBox.Text))
                SpeakerColorBox.Text = OverlaySettings.DefaultSpeakerColor;
        };
        RefreshSpeakerColor();
        ClickThroughText.Text = L("Пропускать щелчки мыши в игру", "Pass mouse clicks through to the game");
        DismissOnClickOrSpaceText.Text = L("Закрывать разовый перевод щелчком или клавишей из раздела «Клавиши»", "Dismiss with a click or the key set in Hotkeys");
        ReadabilityHintText.Visibility = Visibility.Collapsed;
        LinkSlider(MaxWidthSlider, MaxWidthBox);
        LinkSlider(FontSizeSlider, FontSizeBox);
        void Delay() => HideDelay.Visibility = AutoHideCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        AutoHideCheck.Checked += (_, _) => Delay();
        AutoHideCheck.Unchecked += (_, _) => Delay();
        Delay();

        ProfileInfo.Text = L("Профиль игры", "Game profile");
        GlossaryProfileSwitchButton.Content = L("Сменить ▾", "Switch ▾");
        GlossaryHintText.Text = L("Например, Rean → Рин. Оставьте перевод пустым, чтобы сохранить оригинал. Заметки помогают ИИ выбрать обращение.",
            "For example, リィン → Rean. Leave the translation empty to keep the original. Notes help AI with forms of address.");
        GlossaryTargetColumnLabel.Text = L("Перевод", "Translation");
        NotesLabel.Text = L("Заметка для ИИ", "Note for AI");
        SearchLabel.Text = L("Поиск по всем полям", "Search all fields");
        ClearFilter.Content = "×";
        ClearFilter.ToolTip = L("Очистить поиск", "Clear search");
        System.Windows.Automation.AutomationProperties.SetName(ClearFilter, (string)ClearFilter.ToolTip);
        UndoEntry.Content = L("Отменить удаление", "Undo deletion");
        FilterBox.TextChanged += (_, _) =>
        {
            var query = FilterBox.Text.Trim();
            var view = CollectionViewSource.GetDefaultView(_glossaryRows);
            view.Filter = query.Length == 0 ? null : item => item is GlossaryEntryViewModel row &&
                InputValues.Matches(query, row.SourceTerm, row.TargetTerm, row.Notes);
            ShowTermCount();
        };
        ShowTermCount();
        ImportGlossaryButton.Content = L("Импорт в новый профиль", "Import as new profile");
        ExportGlossaryButton.Content = L("Экспорт всех терминов", "Export all terms");

        TesseractOptions.Header = L("Tesseract · языковые файлы", "Tesseract · language files");
        EasyOptions.Header = L("EasyOCR · Python и видеокарта", "EasyOCR · Python and GPU");
        NetworkOptions.Header = L("Сеть и прокси", "Network and proxies");
        TesseractHeaderText.Visibility = EasyOcrHeaderText.Visibility = ProxyHeaderText.Visibility = Visibility.Collapsed;
        TesseractOptionsBrowse.Content = EasyOptionsBrowse.Content = L("Обзор…", "Browse…");
        ProxyHintText.Text = L("Оставьте поле пустым для прямого подключения. Каждый адрес укажите на новой строке, например http://host:8080.",
            "Leave blank for a direct connection. Enter one address per line, for example http://host:8080.");
    }

    void SetupSpeed()
    {
        double[] seconds = [.15, .3, 1];
        CheckSpeed.ItemsSource = new[] { L("Быстро", "Fast"), L("Сбалансированно", "Balanced"),
            L("Экономно", "Low CPU"), L("Свой интервал", "Custom interval") };
        bool syncing = false;
        void Sync()
        {
            syncing = true;
            var index = InputValues.Seconds(PollingIntervalBox.Text, out var value) ? Array.IndexOf(seconds, value) : -1;
            CheckSpeed.SelectedIndex = index < 0 ? 3 : index;
            SpeedHint.Text = index switch
            {
                0 => L("Проверка каждые 0,15 с. Для быстрых реплик, нагрузка выше.", "Every 0.15 s. For quick lines, higher CPU use."),
                1 => L("Проверка каждые 0,3 с. Подходит для большинства игр.", "Every 0.3 s. Suitable for most games."),
                2 => L("Проверка раз в секунду. Подходит для книг и меню.", "Once a second. Best for books and menus."),
                _ => L("Укажите интервал от 0,1 до 5 секунд.", "Choose an interval from 0.1 to 5 seconds.")
            };
            syncing = false;
        }
        PollingIntervalBox.LostKeyboardFocus += (_, _) =>
        {
            if (EditorRules.TryInterval(PollingIntervalBox.Text, out int ms)) PollingIntervalBox.Text = (ms / 1000d).ToString("0.###");
        };
        CheckSpeed.SelectionChanged += (_, _) =>
        {
            if (syncing || CheckSpeed.SelectedIndex < 0) return;
            if (CheckSpeed.SelectedIndex == 3)
            {

                SpeedHint.Text = L("Укажите интервал от 0,1 до 5 секунд.", "Enter 0.1 to 5 seconds.");
                PollingIntervalBox.Focus(); PollingIntervalBox.SelectAll();
            }
            else { PollingIntervalBox.Text = seconds[CheckSpeed.SelectedIndex].ToString(); Sync(); }
        };
        PollingIntervalBox.TextChanged += (_, _) => Sync();
        Sync();
    }

    void OpenOcrSettings(object sender, RoutedEventArgs e)
    {
        var section = OcrEngineCombo.SelectedItem is EnumOption<OcrEngineKind> { Value: OcrEngineKind.Tesseract } ? TesseractOptions : EasyOptions;
        OtherTab.IsSelected = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => section.BringIntoView()));
    }

    TextBox[] KeyBoxes() => [SelectRegionHotkeyBox, ToggleHotkeyBox, OneTimeHotkeyBox, RetranslateHotkeyBox, OpenSettingsHotkeyBox, HistoryHotkeyBox, DismissKeyBox, HoverTriggerKeyBox, OriginalKeyBox];
    void ShowKeyConflict()
    {
        var clash = KeyBoxes().Where(b => b != HoverTriggerKeyBox || HoverModeOffRadio.IsChecked != true)
            .Select(b => b.Text.Trim()).Where(s => s.Length > 0).GroupBy(EditorRules.Shortcut, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        KeyWarning.Visibility = clash == null ? Visibility.Collapsed : Visibility.Visible;
        KeyWarning.Text = clash == null ? "" : L("Клавиши совпадают — ", "Duplicate shortcut — ") + clash.Key;
    }
    void ResetKeysClick(object sender, RoutedEventArgs e)
    {
        var defaults = new HotkeySettings();
        SelectRegionHotkeyBox.Text = defaults.SelectRegion.Combo;
        ToggleHotkeyBox.Text = defaults.ToggleTranslation.Combo;
        OneTimeHotkeyBox.Text = defaults.OneTimeTranslate.Combo;
        RetranslateHotkeyBox.Text = defaults.Retranslate.Combo;
        OpenSettingsHotkeyBox.Text = defaults.OpenSettings.Combo;
        HistoryHotkeyBox.Text = defaults.History.Combo;
        var app = new AppSettings();
        OriginalKeyBox.Text = app.OriginalKey;
        DismissKeyBox.Text = app.DismissKey;
    }

    void ChooseColor(object sender, RoutedEventArgs e) => PickColorInto(sender == ChooseSpeaker ? SpeakerColorBox : sender == ChooseTextColor ? TextColorBox : BgColorBox);
    void OnPickSpeakerColorClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => PickColorInto(SpeakerColorBox);
    void ResetSpeakerClick(object sender, RoutedEventArgs e) => SpeakerColorBox.Text = OverlaySettings.DefaultSpeakerColor;
    void RefreshSpeakerColor()
    {
        var value = SpeakerColorBox.Text.Trim();
        UpdateColorPreview(SpeakerColorPreview, value.Length == 0 ? OverlaySettings.DefaultSpeakerColor : value);
        ResetSpeaker.IsEnabled = !string.Equals(value, OverlaySettings.DefaultSpeakerColor, StringComparison.OrdinalIgnoreCase);
    }
    void OnSpeakerColorChanged(object sender, TextChangedEventArgs e)
    {
        RefreshSpeakerColor();
        UpdateOverlayPreview();
    }
    void UseLook(object sender, RoutedEventArgs e)
    {
        var tag = ((FrameworkElement)sender).Tag as string;
        bool subtitles = tag == "1", large = tag == "2";
        FontSizeBox.Text = large ? "38" : subtitles ? "30" : "26";
        MaxWidthBox.Text = large ? "1440" : "1200";
        TextColorBox.Text = "#FFFFFF"; BgColorBox.Text = "#000000";
        BgOpacitySlider.Value = subtitles ? 100 : large ? 5 : 20;
        OutlineOutlineRadio.IsChecked = subtitles;
        OutlineNoneRadio.IsChecked = !subtitles;
        var pos = subtitles ? OverlayPosition.FixedBottomCenterOfScreen : OverlayPosition.FixedTopCenterOfScreen;
        OverlayPositionCombo.SelectedItem = OverlayPositionCombo.Items.Cast<EnumOption<OverlayPosition>>().First(x => x.Value == pos);
        UpdateOverlayPreview();
    }

    InvalidOperationException InvalidAppearance(TextBox input, string message)
    {
        AppearanceTab.IsSelected = true;
        if (input != SpeakerColorBox && input != AutoHideSecondsBox && DisplayModeReplaceRadio.IsChecked == true)
        {
            FrameworkElement card = input == TextColorBox || input == BgColorBox ? ExactColors : PositionCard;
            card.Visibility = Visibility.Visible; card.IsEnabled = true; card.Opacity = 1;
        }
        input.Focus(); input.BringIntoView(); input.SelectAll();
        return new InvalidOperationException(message);
    }
    string ReadColor(TextBox box, string label)
    {
        try { return ValidateColor(box.Text, label); }
        catch (Exception ex) { throw InvalidAppearance(box, ex.Message); }
    }

    void ShowTermCount()
    {
        ResultCount.Text = _glossaryRows.Count == 0 ? L("Добавьте первую строку или импортируйте глоссарий.", "Add a row or import a glossary.")
            : L("Показано ", "Showing ") + GlossaryItemsControl.Items.Count + L(" из ", " of ") + _glossaryRows.Count;
        ClearFilter.Visibility = FilterBox.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        SearchLabel.Visibility = FilterBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        UndoEntry.Visibility = _deletedTerms.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    void ClearFilterClick(object sender, RoutedEventArgs e) { FilterBox.Clear(); FilterBox.Focus(); }
    void UndoEntryClick(object sender, RoutedEventArgs e)
    {
        if (!_deletedTerms.TryPop(out var entry)) return;
        FilterBox.Clear();
        _glossaryRows.Insert(Math.Clamp(entry.Index, 0, _glossaryRows.Count), entry.Row);
        ShowTermCount();
    }
}
