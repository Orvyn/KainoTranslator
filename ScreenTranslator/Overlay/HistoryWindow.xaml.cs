using System;
using System.Collections.ObjectModel;
using System.Windows;
using ScreenTranslator.Localization;

namespace ScreenTranslator.Overlay;

public sealed record TranslationHistoryItem(DateTime Timestamp, string TranslatedText, string Original)
{
    bool En => Loc.Current == AppLanguage.English;
    public string CopyTip => En ? "Copy" : "Копировать";
    public string Repeat => En ? "Retry" : "Заново";
    public string Fix => En ? "Correct OCR" : "Исправить OCR";
    public string Add => En ? "Glossary" : "В глоссарий";
    public string TimeText => Timestamp.ToString("HH:mm:ss");
}

public partial class HistoryWindow : Window
{
    private readonly ObservableCollection<TranslationHistoryItem> _items;
    private readonly Action _onClear;

    readonly Func<TranslationHistoryItem, string, string, string, Task> run;
    public HistoryWindow(ObservableCollection<TranslationHistoryItem> items, Action onClear, Func<TranslationHistoryItem, string, string, string, Task> action)
    {
        run = action; _items = items;
        _onClear = onClear;
        InitializeComponent();
        SourceInitialized += (_, _) => Themes.ThemeManager.ApplyWindowTitleBar(this);

        Title = "KainoTranslator — " + Loc.S("History.Title");
        HeaderText.Text = Loc.S("History.Title");
        ClearButton.Content = Loc.S("History.Clear");
        EmptyText.Text = Loc.S("History.Empty");

        HistoryList.ItemsSource = _items;
        _items.CollectionChanged += Changed;
        Closed += (_, _) => _items.CollectionChanged -= Changed;
        ClearButton.Content = Loc.Current == AppLanguage.English ? "Clear history and context" : "Очистить историю и контекст";
        UpdateEmptyState();
    }

    void Changed(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs args) => UpdateEmptyState();

    async void HistoryAction(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { DataContext: TranslationHistoryItem item, Tag: string action } button) return;
        var en = Loc.Current == AppLanguage.English;
        string original = item.Original, target = item.TranslatedText;
        if (action != "repeat")
        {
            var dialog = new Window
            {
                Owner = this,
                Width = 480,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = Background,
                Foreground = Foreground,
                Title = action == "fix" ? item.Fix : item.Add
            };
            var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(16) };
            var from = new System.Windows.Controls.TextBox { Text = original, AcceptsReturn = true, MaxHeight = 160, TextWrapping = TextWrapping.Wrap };
            var to = new System.Windows.Controls.TextBox { Text = target, MaxHeight = 160, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            var ok = new System.Windows.Controls.Button { Content = en ? "Save" : "Сохранить", Margin = new Thickness(0, 14, 0, 0), IsDefault = true };
            panel.Children.Add(from); if (action == "add") panel.Children.Add(to);
            panel.Children.Add(ok); dialog.Content = panel;
            ok.Click += (_, _) => dialog.DialogResult = true;
            if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(from.Text)) return;
            original = from.Text.Trim().ReplaceLineEndings("\n"); target = to.Text.Trim();
        }
        button.IsEnabled = false;
        try { await run(item, action, original, target); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message); }
        finally { button.IsEnabled = true; }
    }
    private void UpdateEmptyState()
    {
        EmptyText.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnClearClick(object sender, RoutedEventArgs e) => _onClear();

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string text } && !string.IsNullOrEmpty(text))
        {
            try { System.Windows.Clipboard.SetText(text); }
            catch { /* clipboard can be temporarily locked by another app */ }
        }
    }
}
