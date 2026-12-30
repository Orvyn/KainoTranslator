using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ScreenTranslator.Models;
using FontFamily = System.Windows.Media.FontFamily;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace ScreenTranslator.Overlay;

/// <summary>
/// Always-on-top, transparent overlay that shows the translated text above/below/over the
/// capture region (or a fixed screen position). Click-through is implemented at the Win32
/// level (WS_EX_TRANSPARENT) so it never steals focus or clicks from the game/app underneath.
/// </summary>
public partial class OverlayWindow : Window
{
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20;
    private const int WS_EX_LAYERED = 0x80000;
    private const int WS_EX_TOOLWINDOW = 0x80; // keep it out of alt-tab and the taskbar

    private readonly TextBlock[] _outlineCopies;
    private double _configuredMaxWidth = 900;
    private bool _pendingClickThrough = true;
    private Color _currentTextColor = Colors.White;
    private string? _speakerColor;

    public OverlayWindow()
    {
        InitializeComponent();
        _outlineCopies = new[] { Outline_NW, Outline_N, Outline_NE, Outline_W, Outline_E, Outline_SW, Outline_S, Outline_SE };
    }

    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    public bool CaptureExcluded { get; private set; }
    public bool FormatSpeaker { get; set; } = true;
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyClickThrough(_pendingClickThrough);
        CaptureExcluded = ReplaceOverlayWindow.IsSupported && SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle, 0x11);
    }

    public void ApplyClickThrough(bool enabled)
    {
        _pendingClickThrough = enabled;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        var style = GetWindowLong(hwnd, GWL_EXSTYLE);
        style |= WS_EX_LAYERED | WS_EX_TOOLWINDOW;
        style = enabled ? (style | WS_EX_TRANSPARENT) : (style & ~WS_EX_TRANSPARENT);
        SetWindowLong(hwnd, GWL_EXSTYLE, style);
    }

    private static Color ParseColorOrFallback(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }
        catch
        {
            return fallback;
        }
    }

    public void ApplyStyle(OverlaySettings style)
    {
        var font = new FontFamily(string.IsNullOrWhiteSpace(style.FontFamily) ? "Segoe UI" : style.FontFamily);
        _speakerColor = style.SpeakerColor;
        _currentTextColor = ParseColorOrFallback(style.TextColor, Colors.White);
        var outlineColor = ParseColorOrFallback(style.OutlineColor, Colors.Black);
        var textBrush = new SolidColorBrush(_currentTextColor);
        var outlineBrush = new SolidColorBrush(outlineColor);

        _configuredMaxWidth = Math.Max(150, style.MaxWidth);

        TranslatedText.FontSize = Math.Clamp(style.FontSize, 8, 96);
        TranslatedText.FontFamily = font;
        TranslatedText.Foreground = textBrush;

        foreach (var copy in _outlineCopies)
        {
            copy.FontSize = TranslatedText.FontSize;
            copy.FontFamily = font;
            copy.Foreground = outlineBrush;
            copy.Visibility = style.OutlineMode == TextOutlineMode.Outline ? Visibility.Visible : Visibility.Collapsed;
        }
        SetWrapWidth(_configuredMaxWidth);

        TranslatedText.Effect = style.OutlineMode == TextOutlineMode.Shadow
            ? new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 2, Opacity = 0.85, Color = outlineColor }
            : null;

        var bgRgb = ParseColorOrFallback(style.BackgroundColorRgb, Colors.Black);
        var transparency = Math.Clamp(style.BackgroundTransparencyPercent, 0, 100);
        bgRgb.A = (byte)Math.Clamp((100 - transparency) * 255 / 100, 0, 255);
        Backdrop.Background = new SolidColorBrush(bgRgb);

        ApplyClickThrough(style.ClickThrough);
    }

    private void SetWrapWidth(double maxWidth)
    {
        TranslatedText.MaxWidth = maxWidth;
        foreach (var copy in _outlineCopies) copy.MaxWidth = maxWidth;
    }

    public void SetText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            TranslatedText.Inlines.Clear();
            foreach (var copy in _outlineCopies) copy.Inlines.Clear();
            Visibility = Visibility.Hidden;
            return;
        }

        var wasHidden = Visibility != Visibility.Visible;
        RenderFormattedText(text);
        Visibility = Visibility.Visible;

        if (wasHidden)
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            });
        }
    }

    /// <summary>Highlights a leading speaker name line (bold + configured name color) when the text
    /// follows the "Speaker\nBody" convention produced by SubtitleTextProcessor.Combine.</summary>
    private void RenderFormattedText(string text)
    {
        var nl = text.IndexOf('\n');
        var hasSpeakerLine = FormatSpeaker && nl > 0 && nl <= 40 && nl < text.Length - 1;
        var speaker = hasSpeakerLine ? text[..nl].Trim() : null;
        var body = hasSpeakerLine ? text[(nl + 1)..] : text;

        ApplyInlines(TranslatedText, speaker, body, new SolidColorBrush(ParseColorOrFallback(_speakerColor, Color.FromRgb(0xFF, 0xD1, 0x66))));
        foreach (var copy in _outlineCopies)
            ApplyInlines(copy, speaker, body, copy.Foreground);
    }

    private static void ApplyInlines(TextBlock tb, string? speaker, string body, Brush speakerBrush)
    {
        tb.Inlines.Clear();
        if (!string.IsNullOrEmpty(speaker))
        {
            tb.Inlines.Add(new Run(speaker) { FontWeight = FontWeights.Bold, Foreground = speakerBrush });
            tb.Inlines.Add(new LineBreak());
        }
        tb.Inlines.Add(new Run(body));
    }

    private void FitWrapWidthToScreen(double screenWidthDip, double screenHeightDip)
    {
        var maxAllowedWidth = Math.Max(150, screenWidthDip * 0.92);
        var width = Math.Min(_configuredMaxWidth, maxAllowedWidth);
        SetWrapWidth(width);
        UpdateLayout();

        var heightLimit = screenHeightDip * 0.85;
        var attempts = 0;
        while (ActualHeight > heightLimit && width < maxAllowedWidth - 1 && attempts < 6)
        {
            width = Math.Min(maxAllowedWidth, width + (maxAllowedWidth - width) * 0.5 + 40);
            SetWrapWidth(width);
            UpdateLayout();
            attempts++;
        }
    }

    public void PositionRelativeTo(Rectangle regionPhysical, OverlayPosition position)
    {
        var screenBounds = System.Windows.Forms.Screen.FromRectangle(regionPhysical).Bounds;

        var source = PresentationSource.FromVisual(this);
        var m = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;

        var regionTopLeft = m.Transform(new System.Windows.Point(regionPhysical.Left, regionPhysical.Top));
        var regionBottomLeft = m.Transform(new System.Windows.Point(regionPhysical.Left, regionPhysical.Bottom));
        var regionSize = m.Transform(new System.Windows.Point(regionPhysical.Width, regionPhysical.Height));
        var screenTopLeft = m.Transform(new System.Windows.Point(screenBounds.Left, screenBounds.Top));
        var screenSize = m.Transform(new System.Windows.Point(screenBounds.Width, screenBounds.Height));

        FitWrapWidthToScreen(screenSize.X, screenSize.Y);
        var contentWidth = ActualWidth > 0 ? ActualWidth : 400;
        var contentHeight = ActualHeight > 0 ? ActualHeight : 80;

        double left, top;
        switch (position)
        {
            case OverlayPosition.AboveCaptureArea:
                left = regionTopLeft.X + (regionSize.X - contentWidth) / 2;
                top = regionTopLeft.Y - contentHeight - 8;
                break;
            case OverlayPosition.OverCaptureArea:
                left = regionTopLeft.X + (regionSize.X - contentWidth) / 2;
                top = regionTopLeft.Y + (regionSize.Y - contentHeight) / 2;
                break;
            case OverlayPosition.FixedTopCenterOfScreen:
                left = screenTopLeft.X + (screenSize.X - contentWidth) / 2;
                top = screenTopLeft.Y + 24;
                break;
            case OverlayPosition.FixedBottomCenterOfScreen:
                left = screenTopLeft.X + (screenSize.X - contentWidth) / 2;
                top = screenTopLeft.Y + screenSize.Y - contentHeight - 48;
                break;
            case OverlayPosition.BelowCaptureArea:
            default:
                left = regionBottomLeft.X + (regionSize.X - contentWidth) / 2;
                top = regionBottomLeft.Y + 8;
                break;
        }

        var maxLeft = screenTopLeft.X + Math.Max(0, screenSize.X - contentWidth);
        var maxTop = screenTopLeft.Y + Math.Max(0, screenSize.Y - contentHeight);
        left = Math.Clamp(left, screenTopLeft.X, Math.Max(screenTopLeft.X, maxLeft));
        top = Math.Clamp(top, screenTopLeft.Y, Math.Max(screenTopLeft.Y, maxTop));

        Left = left;
        Top = top;
    }
}
