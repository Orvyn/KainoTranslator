using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using ScreenTranslator.Models;
using FontFamily = System.Windows.Media.FontFamily;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;

namespace ScreenTranslator.Overlay;

/// <summary>
/// Overlay for the "replace text" display mode: for every block of source text it draws a blurred
/// patch of the screen (taken from a screenshot, with the text removed) and the translation on top
/// of it, exactly where the original text is. Always click-through, never takes focus.
///
/// The window is excluded from screen capture (SetWindowDisplayAffinity) - it sits right on top of the
/// text the app keeps reading, so without that the OCR would read its own translation.
/// </summary>
public partial class ReplaceOverlayWindow : Window
{
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr hwndInsertAfter, int x, int y, int cx, int cy, uint flags);

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20;
    private const int WS_EX_TOOLWINDOW = 0x80;
    private const int WS_EX_LAYERED = 0x80000;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x11; // Windows 10 2004 (build 19041) and newer
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    /// <summary>The mode needs to hide the overlay from screen capture, which Windows can only do from build 19041.</summary>
    public static bool IsSupported => Environment.OSVersion.Version.Build >= 19041;

    public ReplaceOverlayWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, style | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        CaptureExcluded = IsSupported && SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
    }

    /// <summary>Draws the frame's blocks (replacing whatever was shown before). Does not dispose the frame.</summary>
    public bool CaptureExcluded { get; private set; }
    public bool Present(ReplacementFrame frame, OverlaySettings style)
    {
        if (frame.Layers.Count == 0) frame.Prepare(default);
        var items = frame.Layers.Values.ToList();
        if (items.Count == 0)
        {
            Hide();
            return false;
        }

        var union = items.Select(i => i.Crop).Aggregate(Rectangle.Union);
        var screenX = frame.Origin.X + union.X;
        var screenY = frame.Origin.Y + union.Y;

        // The window needs a handle before it can be placed in physical pixels. It is placed twice:
        // moving it onto a monitor with a different scale makes WPF resize it to its own suggestion
        // the first time, and the second call puts the exact size back.
        if (!IsVisible) Show();
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowPos(hwnd, HWND_TOPMOST, screenX, screenY, union.Width, union.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
        SetWindowPos(hwnd, HWND_TOPMOST, screenX, screenY, union.Width, union.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);

        var dpi = VisualTreeHelper.GetDpi(this);
        double sx = dpi.DpiScaleX, sy = dpi.DpiScaleY;

        Surface.Children.Clear();
        foreach (var layer in items)
        {
            var crop = layer.Crop;
            var backdrop = layer.Backdrop;
            var image = new System.Windows.Controls.Image
            {
                Source = backdrop,
                Width = crop.Width / sx,
                Height = crop.Height / sy,
                Stretch = Stretch.Fill
            };
            Canvas.SetLeft(image, (crop.X - union.X) / sx);
            Canvas.SetTop(image, (crop.Y - union.Y) / sy);
            Surface.Children.Add(image);

        }
        foreach (var (block, layer) in frame.Layers)
        {
            var label = CreateText(block, union, sx, sy, layer.Foreground, style);
            if (label.DesiredSize.Height > block.Bounds.Height / sy * 1.08)
            {
                var wider = Rectangle.Intersect(union, Rectangle.Inflate(block.Bounds, Math.Max(12, block.Bounds.Width / 2), 0));
                if (frame.Blocks.Any(x => x != block && x.Bounds.IntersectsWith(wider))) { Hide(); return false; }
                label = CreateText(block with { Bounds = wider }, union, sx, sy, layer.Foreground, style);
                if (label.DesiredSize.Height > block.Bounds.Height / sy * 1.08) { Hide(); return false; }
            }
            Surface.Children.Add(label);
        }
        return true;
    }

    private static Color ParseColorOrFallback(string? value, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        try
        {
            return (Color)ColorConverter.ConvertFromString(value);
        }
        catch
        {
            return fallback;
        }
    }

    private static TextBlock CreateText(ReplacementBlock block, Rectangle union, double sx, double sy, Color textColor, OverlaySettings style)
    {
        const int sidePadding = 4; // pixels - a translation is usually a little wider than the original
        var widthDip = (block.Bounds.Width + sidePadding * 2) / sx;
        var heightDip = block.Bounds.Height / sy;

        var textBlock = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Width = widthDip,
            FontFamily = new FontFamily(style.FontFamily),
            FontWeight = FontWeights.Medium,
            TextAlignment = block.Alignment == BlockAlignment.Center ? TextAlignment.Center : TextAlignment.Left,
            Foreground = new SolidColorBrush(textColor)
        };

        // The speaker's name goes on its own line, bold and in an accent colour, so it doesn't blend
        // into the dialogue.
        if (block.Speaker is { } speaker)
        {
            textBlock.Inlines.Add(new Run(speaker)
            {
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(ParseColorOrFallback(style.SpeakerColor, Color.FromRgb(0xFF, 0xD1, 0x66)))
            });
            textBlock.Inlines.Add(new LineBreak());
        }
        textBlock.Inlines.Add(new Run(block.Text));

        // Fit the translated text into the original block's height using binary search instead of
        // up to 30 linear Measure passes.
        double minSize = Math.Clamp(style.MinReplaceFont, 8, 36);
        var maxSize = Math.Clamp(block.LineHeight / sy * 0.85, minSize, 72);
        var maxHeight = heightDip * 1.08;
        var measureConstraint = new System.Windows.Size(widthDip, double.PositiveInfinity);

        textBlock.FontSize = maxSize;
        textBlock.Measure(measureConstraint);
        if (textBlock.DesiredSize.Height > maxHeight && maxSize > minSize)
        {
            var lo = minSize;
            var hi = maxSize;
            var best = minSize;
            for (var i = 0; i < 7; i++)
            {
                var mid = (lo + hi) * 0.5;
                textBlock.FontSize = mid;
                textBlock.Measure(measureConstraint);
                if (textBlock.DesiredSize.Height <= maxHeight)
                {
                    best = mid;
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }
            textBlock.FontSize = best;
            textBlock.Measure(measureConstraint);
        }

        var outlineColor = ParseColorOrFallback(style.OutlineColor, Colors.Black);
        switch (style.OutlineMode)
        {
            case TextOutlineMode.Outline:
                textBlock.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 3,
                    ShadowDepth = 0,
                    Opacity = 1,
                    Color = outlineColor
                };
                break;
            case TextOutlineMode.Shadow:
                textBlock.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 4,
                    ShadowDepth = 2,
                    Opacity = 0.85,
                    Color = outlineColor
                };
                break;
        }

        // Centred vertically on the original text.
        var top = (block.Bounds.Y - union.Y) / sy + (heightDip - textBlock.DesiredSize.Height) / 2;
        Canvas.SetLeft(textBlock, (block.Bounds.X - sidePadding - union.X) / sx);
        Canvas.SetTop(textBlock, top);
        return textBlock;
    }
}
