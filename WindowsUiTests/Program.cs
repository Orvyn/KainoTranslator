using ScreenTranslator.Ocr;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using ScreenTranslator.SettingsUi;
using ScreenTranslator.Localization;
using ScreenTranslator.Models;
using ScreenTranslator.Translation;

internal static class Program
{
    static int checks;
    static void Check(bool success, string name)
    {
        if (!success) throw new InvalidOperationException(name);
        Console.WriteLine($"PASS {++checks} {name}");
    }

    [STAThread]
    static void Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        void Resources(string file) => app.Resources.MergedDictionaries.Add(new ResourceDictionary
            { Source = new Uri("/KainoTranslator;component/Themes/" + file + ".xaml", UriKind.Relative) });
        Resources("Controls");
        foreach (var language in new[]{ AppLanguage.Russian, AppLanguage.English })
        {
            Loc.Current = language;
            Resources(language == AppLanguage.Russian ? "Palette.Light" : "Palette.Dark");
            Run();
            app.Resources.MergedDictionaries.RemoveAt(1);
        }
        Console.WriteLine($"Passed {checks} WPF checks");
        app.Shutdown();
    }

    static void Run()
    {
        var profile = new GlossaryProfile { Name = "Test", Entries = [
            new(){SourceTerm="A",TargetTerm="А"},new(){SourceTerm="B",Notes="Knight"} ] };
        var settings = new AppSettings { GlossaryProfiles = [profile], ActiveGlossaryProfileId = profile.Id,
            PollingIntervalMs = 307, Overlay = new(){ FontSize = 26.5, MaxWidth = 4096, Position = OverlayPosition.OverCaptureArea } };
        var w = new SettingsWindow(settings);
        T Get<T>(string name) where T:class => w.FindName(name) as T ?? throw new Exception(name);
        void Settle() { w.UpdateLayout(); w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => {})); }
        void Tab(string name) { Get<TabItem>(name+"Tab").IsSelected = true; Settle(); }
        void Click(string name) => Get<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            w.Show(); Settle();
            var nav = Get<TabControl>("Navigation");
            Check(nav.Items.Count == 6, "all tabs");
            w.Width=610; Settle(); Check((string)nav.Tag=="compact","compact view");
            w.Width=850; Settle(); Check((string)nav.Tag=="full","expanded view");
            Check(w.CanUseSavedRoute(), "unchanged draft");
            var auto = Get<CheckBox>("AutoStartAfterRegionSelectCheck");
            auto.IsChecked = false;
            Check(!w.CanUseSavedRoute(), "unsaved autostart guard");
            auto.IsChecked = true;
            Check(w.CanUseSavedRoute(), "reverted edit");
            var speed = Get<ComboBox>("CheckSpeed");
            Check(speed.SelectedIndex == 3, "custom timing");
            speed.SelectedIndex = 0;
            Check(InputValues.Seconds(Get<TextBox>("PollingIntervalBox").Text, out var seconds) && seconds == .15, "fast timing");
            var service=Get<ComboBox>("TranslatorCombo");
            service.SelectedItem=service.Items.Cast<EnumOption<TranslatorKind>>().First(x=>x.Value==TranslatorKind.DeepL);
            Check(!w.CanUseSavedRoute(),"unsaved provider guard");
            var ocr=Get<ComboBox>("OcrEngineCombo");
            foreach (var choice in ocr.Items.Cast<EnumOption<OcrEngineKind>>().ToList())
            {
                ocr.SelectedItem = choice;
                Tab("Game");
                Check(Get<TextBox>("HoverWBox").IsVisible == (choice.Value!=OcrEngineKind.WindowsOcr) &&
                      Get<TextBox>("HoverHBox").IsVisible == (choice.Value!=OcrEngineKind.WindowsOcr),"manual dimensions " + choice.Value);
                Tab("Translation");
            }
            Tab("Appearance");
            var colors = Get<Border>("ColorCard");
            var ys = new[]{"TextColorBox","BgColorBox","SpeakerColorBox","BgOpacitySlider"}
                .Select(id=>Get<FrameworkElement>(id).TranslatePoint(new Point(),colors).Y).ToArray();
            Check(ys[0]<ys[1] && ys[1]<ys[2] && ys[2]<ys[3],"speaker is third color");
            Check(Get<TextBox>("MaxWidthBox").Text=="4096","preserve custom width");
            Check(InputValues.Number(Get<TextBox>("FontSizeBox").Text, out var size) && size==26.5,"decimal font size");
            Check(((EnumOption<OverlayPosition>)Get<ComboBox>("OverlayPositionCombo").SelectedItem).Value==OverlayPosition.OverCaptureArea,"overlay position");
            OverlaySettings? sample=null; w.PreviewChanged+=x=>sample=x;
            Get<ToggleButton>("PreviewToggle").IsChecked=true;
            Click("LookCaption");
            Check(sample?.FontSize==30 && sample.BackgroundTransparencyPercent==100,"preview preset");
            Get<TextBox>("SpeakerColorBox").Text="#81BDFF";
            Check(sample?.SpeakerColor=="#81BDFF","name color preview");
            Get<RadioButton>("DisplayModeReplaceRadio").IsChecked=true;
            Check(!Get<TextBox>("TextColorBox").IsVisible && Get<TextBox>("SpeakerColorBox").IsVisible && sample?.SpeakerColor=="#81BDFF","replacement accent");
            Click("ResetSpeaker"); Check(sample?.SpeakerColor=="#FFD166" && Get<TextBox>("SpeakerColorBox").Text=="#FFD166","reset shows default hex");
            Get<RadioButton>("DisplayModePanelRadio").IsChecked=true;
            Get<TextBox>("BgColorBox").Text="#FFFFFF";
            Get<RadioButton>("OutlineShadowRadio").IsChecked=true;
            Check(sample?.SpeakerColor=="#FFD166" && sample.OutlineMode==TextOutlineMode.Shadow,"fixed accent with shadow");
            Get<RadioButton>("OutlineOutlineRadio").IsChecked=true;
            Check(sample?.SpeakerColor=="#FFD166" && sample.OutlineMode==TextOutlineMode.Outline,"fixed accent with outline");
            Tab("Hotkeys");
            Check(w.CanSyncHover(settings.HoverTranslate),"tray can sync unchanged shortcut");
            Get<RadioButton>("HoverModeConfirmRadio").IsChecked=true;
            Check(!w.CanSyncHover(settings.HoverTranslate),"tray preserves new shortcut");
            Get<RadioButton>("HoverModeOffRadio").IsChecked=true;
            Check(Get<TextBox>("OriginalKeyBox").IsVisible && Get<TextBox>("DismissKeyBox").IsVisible,"single keys on hotkeys tab");
            Get<TextBox>("DismissKeyBox").Text="F8";
            Check(Get<TextBlock>("KeyWarning").IsVisible,"single key conflict");
            Click("ResetKeys");
            Get<TextBox>("HistoryHotkeyBox").Text="Ctrl+Shift+A";
            Check(Get<TextBlock>("KeyWarning").IsVisible,"history conflict");
            Click("ResetKeys");
            Check(sample==null,"preview stopped");
            Get<TextBox>("ToggleHotkeyBox").Text="Shift+Control+A";
            Check(Get<TextBlock>("KeyWarning").IsVisible,"shortcut conflict");
            Click("ResetKeys"); Check(!Get<TextBlock>("KeyWarning").IsVisible,"reset shortcuts");
            Tab("Glossary");
            var rows=Get<ItemsControl>("GlossaryItemsControl");
            Get<TextBox>("FilterBox").Text="knight";
            Check(rows.Items.Count==1,"note filter");
            Check(!Get<TextBlock>("SearchLabel").IsVisible && Get<Button>("ClearFilter").IsVisible,"inline search");
            w.Width=610; Settle();
            var scroll = Get<TabItem>("GlossaryTab").Content as ScrollViewer;
            Check(scroll != null && scroll.ScrollableWidth < 1, "narrow glossary");
            Click("ClearFilter"); Check(rows.Items.Count==2,"clear filter");
            Tab("Game");
            Get<TextBox>("GameTitle").Text="Draft";
            Check(Get<TextBox>("GlossaryProfileNameBox").Text=="Draft" && profile.Name=="Test","draft isolation");
            Tab("Other");
            Check(Get<GroupBox>("NetworkOptions").IsVisible, "network section visible");
        }
        finally { w.Close(); }
    }
}
