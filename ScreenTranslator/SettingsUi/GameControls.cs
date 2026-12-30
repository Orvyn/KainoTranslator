using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ScreenTranslator.Models;
using ScreenTranslator.Capture;
using TextBox = System.Windows.Controls.TextBox;

namespace ScreenTranslator.SettingsUi;

public partial class SettingsWindow
{
    void SetupGameControls()
    {
        ProfileCaption.Text = L("Название профиля", "Profile name");
        SwitchGame.Content = L("Сменить ▾", "Switch ▾");
        NewGame.Content = L("+ Создать", "+ New");
        GameTitle.TextChanged += (_, _) =>
        {
            if (_editingGlossaryProfileId == _working.ActiveGlossaryProfileId && GlossaryProfileNameBox.Text != GameTitle.Text)
                GlossaryProfileNameBox.Text = GameTitle.Text;
        };
        GameCaption.Text = L("Где искать текст", "Where to look for text");
        ChooseGame.Content = L("Выбрать окно ▾", "Choose window ▾");
        DetectGame.Content = L("Выбирать этот профиль при переходе в игру", "Select this profile when the game gains focus");
        ProcessBox.TextChanged += (_, _) => { RefreshWindowName(); ClearShot(); };
        AreaCaption.Text = L("Что переводить", "What to translate");
        CheckArea.Content = L("Проверить текст", "Check text");
        NetworkHint.Text = L("Проверка текста выполняется на компьютере. Если включен запуск после выбора области, перевод начнется при сохранении.",
            "The check runs locally. If automatic start is enabled, saving the new area starts translation.");
        InspectDetails.Header = L("Подробности распознавания", "Recognition details");
        ExtraOptions.Header = L("Имя персонажа и другие области", "Speaker name and additional areas");
        ExtraHelp.Text = L("Если имя находится над репликой, выделите его отдельно. Можно добавить еще до семи областей, например для подсказок.",
            "Select the name separately if it appears above the line. Add up to seven more areas for hints or other text.");
        NameZone.Content = L("Выделить имя", "Select name");
        ExtraZone.Content = L("+ Еще область", "+ Add area");
        ClearZones.Content = L("Оставить основную", "Keep main only");
        NoNames.Content = L("Не выделять имя говорящего", "Disable speaker detection");
        NoNames.Checked += (_, _) => UpdateZones();
        NoNames.Unchecked += (_, _) => UpdateZones();
        AdvancedGame.Header = L("Дополнительные настройки", "Advanced settings");
        LocalTitle.Text = L("Только для этого профиля", "This profile only");
        ProcessHelp.Text = L("Если игры нет в списке, укажите имя ее файла, например game.exe.", "If the game is missing, type its executable name, e.g. game.exe.");
        LimitLabel.Text = L("Сколько фрагментов переводить за раз", "Maximum text blocks per capture");
        LimitHelp.Text = L("Увеличьте, если пропадают пункты списка. Каждый фрагмент может расходовать квоту переводчика.",
            "Increase if some items are missing. Each block may use your translation quota.");
        MinFontLabel.Text = L("Минимальный размер шрифта при наложении", "Smallest font for text replacement");
        MinFontHelp.Text = L("Если текст не помещается даже при таком размере, он появится в отдельной панели.",
            "If the text still does not fit, it will appear in a separate panel.");
        ResetLocal.Content = L("По умолчанию", "Defaults");
        CommonTitle.Text = L("Для всех профилей", "All profiles");
        OriginalKeyLabel.Text = L("Удерживать для показа оригинала", "Hold to show original");
        KeyHelp.Text = L("Нажмите на поле и выберите клавишу без Ctrl, Alt, Shift или Win. Учтите, что назначенная клавиша также будет срабатывать в игре. Чтобы убрать назначение, нажмите Backspace.", "Click a field and press a single key without modifiers. The game also receives the keypress. Press Backspace to clear the binding.");
        foreach (var field in new[] { OriginalKeyBox, DismissKeyBox }) field.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is Key.Tab or Key.Escape) return;
            e.Handled = true;
            if (IsModifierKey(key) || Keyboard.Modifiers != ModifierKeys.None) return;
            if (key is Key.None or Key.DeadCharProcessed or Key.ImeProcessed) return;
            field.Text = key is Key.Back or Key.Delete ? "" : key.ToString();
        };
        HoverWLabel.Text = L("Ширина области у курсора, пикс.", "Area around cursor · width in pixels");
        HoverWHelp.Text = L("Увеличьте, если при наведении обрезаются длинные строки.", "Increase if the ends of long lines are missing.");
        HoverHLabel.Text = L("Высота области у курсора, пикс.", "Area around cursor · height in pixels");
        HoverHHelp.Text = L("Уменьшите, если в перевод попадают соседние строки.", "Reduce if adjacent lines appear in the translation.");
        RefreshMsLabel.Text = L("Повторная проверка неподвижного кадра, мс", "Recheck unchanged image after (ms)");
        RefreshMsHelp.Text = L("1000 мс — одна секунда. Меньший интервал помогает замечать мелкие изменения, но повышает нагрузку.",
            "1000 ms is one second. Shorter intervals help detect small changes but increase CPU use.");
        ResetCommon.Content = L("По умолчанию", "Defaults");
        LinkSlider(LimitSlider, LimitBox);
        LinkSlider(MinFontSlider, MinFontBox);
        LinkSlider(HoverWSlider, HoverWBox);
        LinkSlider(HoverHSlider, HoverHBox);
        LinkSlider(RefreshMsSlider, RefreshMsBox);
    }

    static void LinkSlider(Slider slider, TextBox input)
    {
        bool fromInput = false;
        void Sync()
        {
            if (!InputValues.Number(input.Text, out var n)) return;
            fromInput = true;
            try { slider.Value = Math.Clamp(n, slider.Minimum, slider.Maximum); }
            finally { fromInput = false; }
        }
        input.TextChanged += (_, _) => Sync();
        slider.ValueChanged += (_, _) =>
        {
            if (!fromInput) input.Text = ((int)Math.Round(slider.Value)).ToString();
        };
        Sync();
    }

    void ResetGameOptions(object sender, RoutedEventArgs e)
    {
        if (sender == ResetLocal)
        {
            LimitBox.Text = new GameOptions().BlockLimit.ToString();
            MinFontBox.Text = new OverlaySettings().MinReplaceFont.ToString();
            return;
        }
        var defaults = new AppSettings();

        RefreshMsBox.Text = defaults.RefreshMs.ToString();
        if (ManualHoverSize.Visibility == Visibility.Visible)
        {
            HoverWBox.Text = defaults.HoverTranslate.BoxWidth.ToString();
            HoverHBox.Text = defaults.HoverTranslate.BoxHeight.ToString();
        }
    }

    void ClearShot()
    {
        Shot.Source = null;
        Readout.Text = InspectResult.Text = "";

        Readout.Visibility = InspectDetails.Visibility = Visibility.Collapsed;
    }

    void CreateGame(object sender, RoutedEventArgs e)
    {
        var before = _editingGlossaryProfileId;
        OnAddGlossaryProfileClick(sender, e);
        if (before == _editingGlossaryProfileId) return;
        GameTitle.Focus(); GameTitle.SelectAll();
    }

    void RefreshWindowName()
    {
        var process = ProcessBox.Text.Trim();
        bool linked = process.Length > 0;
        WindowName.Text = linked ? process : L("Рабочий стол", "Desktop");
        WindowName.ToolTip = WindowName.Text;
        DetectGame.Visibility = linked ? Visibility.Visible : Visibility.Collapsed;
        if (!linked) DetectGame.IsChecked = false;
        GameHint.Text = linked
            ? L("Когда игра неактивна, постоянный перевод приостанавливается.", "Live translation pauses when the game loses focus.")
            : L("Можно выделить текст в любом окне. Чтобы переводить только игру, выберите ее из списка.", "Select text anywhere, or choose a running game to limit translation to it.");
    }

    void ChooseWindow(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = ChooseGame, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Add(string label, string name, string? tooltip = null)
        {
            var item = new MenuItem { Header = label.Replace("_", "__"), ToolTip = tooltip,
                IsChecked = name.Length == 0 ? ProcessBox.Text.Trim() == "" : GameWindow.Match(ProcessBox.Text.Trim(), name[..^4]) };
            item.Click += (_, _) =>
            {
                if (item.IsChecked) return;
                var g = _working.Profile.Game;
                if (_working.Region.HasRegion || g.Speaker != null || g.Extras.Count > 0)
                {
                    if (System.Windows.MessageBox.Show(this, L("Для другого окна нужно выделить текст заново. Сбросить области этого профиля?",
                        "Changing the window requires selecting text again. Clear this profile’s areas?"), Title, MessageBoxButton.YesNo,
                        MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    g.Speaker = null; g.Extras.Clear(); SyncRegion(new CaptureRegionSettings());
                }
                ProcessBox.Text = name;
            };
            menu.Items.Add(item);
        }
        Add(L("Рабочий стол", "Desktop"), "");
        menu.Items.Add(new Separator());
        var windows = new SortedDictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var proc in Process.GetProcesses())
                using (proc)
                {
                    try
                    {
                        if (proc.Id == Environment.ProcessId || proc.MainWindowHandle == IntPtr.Zero) continue;
                        var title = proc.MainWindowTitle.Trim();
                        if (title.Length != 0) windows.TryAdd(proc.ProcessName + ".exe", title);
                    }
                    catch (Exception) { /* The process may have exited or may be inaccessible. */ }
                }
        }
        catch (Exception) { /* Keep desktop and manual entry available. */ }
        if (windows.Count == 0) menu.Items.Add(new MenuItem { IsEnabled = false, Header = L("Сначала запустите игру", "Start your game first") });
        foreach (var (name, title) in windows.OrderBy(p => p.Value))
            Add((title.Length > 42 ? title[..41] + "…" : title) + "  ·  " + name, name, title);
        menu.IsOpen = true;
    }
}
