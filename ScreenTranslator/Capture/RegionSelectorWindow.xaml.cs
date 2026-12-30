using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Point = System.Windows.Point;
using ScreenTranslator.Localization;

namespace ScreenTranslator.Capture;

/// <summary>
/// Fullscreen (spanning the whole virtual desktop) transparent window used to let the user
/// drag out the rectangle they want captured/translated. Returns the result in physical
/// (device) pixels so it lines up correctly regardless of per-monitor DPI scaling.
/// </summary>
public partial class RegionSelectorWindow : Window
{
    [DllImport("user32.dll")] private static extern bool ClipCursor(IntPtr lpRect);
    [DllImport("user32.dll")] private static extern int ShowCursor(bool bShow);

    public Rectangle? SelectedRegion { get; private set; }

    private readonly Rectangle? _previousRegion;
    private Point _start;
    private bool _dragging;

    // Virtual screen bounds in physical pixels (System.Windows.Forms gives us physical pixels here).
    private readonly System.Drawing.Rectangle _virtualScreen = System.Windows.Forms.SystemInformation.VirtualScreen;

    public RegionSelectorWindow(Rectangle? previousRegion = null, string? service = null)
    {
        _previousRegion = previousRegion;
        InitializeComponent();
        HintText.Text = Loc.S("Region.Hint");
        if (service != null && previousRegion.HasValue)
        {
            HintText.Text = service + (Loc.Current == AppLanguage.English
                ? " · Enter to translate the outlined area, drag to change, Esc to cancel"
                : " · Enter — перевести текст в рамке, мышь — изменить область, Esc — отменить");
            KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || _dragging) return;
                e.Handled = true;
                SelectedRegion = previousRegion;
                Close();
            };
        }

        Loaded += (_, _) =>
        {
            var src = PresentationSource.FromVisual(this);
            var m = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var topLeft = m.Transform(new Point(_virtualScreen.Left, _virtualScreen.Top));
            var size = m.Transform(new Point(_virtualScreen.Width, _virtualScreen.Height));
            Left = topLeft.X;
            Top = topLeft.Y;
            Width = size.X;
            Height = size.Y;

            // Cover full canvas with subtle dim mask before dragging starts.
            Canvas.SetLeft(DimTop, 0);
            Canvas.SetTop(DimTop, 0);
            DimTop.Width = size.X;
            DimTop.Height = size.Y;

            // Show previous capture region as a dashed reference outline if available.
            if (_previousRegion is { Width: > 0, Height: > 0 } prev)
            {
                var prevOrigin = m.Transform(new Point(prev.X - _virtualScreen.Left, prev.Y - _virtualScreen.Top));
                var prevSize = m.Transform(new Point(prev.Width, prev.Height));
                Canvas.SetLeft(PreviousRegionRect, prevOrigin.X);
                Canvas.SetTop(PreviousRegionRect, prevOrigin.Y);
                PreviousRegionRect.Width = Math.Max(1, prevSize.X);
                PreviousRegionRect.Height = Math.Max(1, prevSize.Y);
                PreviousRegionRect.Visibility = Visibility.Visible;
            }

            try
            {
                ClipCursor(IntPtr.Zero);
                ShowCursor(true);
                Closed += (_, _) => ShowCursor(false);
            }
            catch { /* best effort - never worth failing region selection over */ }
        };

        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { SelectedRegion = null; Close(); } };
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _start = e.GetPosition(RootCanvas);
        _dragging = true;
        HintText.Visibility = Visibility.Collapsed;
        SelectionRect.Visibility = Visibility.Visible;
        SizeBadge.Visibility = Visibility.Visible;
        DimBottom.Visibility = Visibility.Visible;
        DimLeft.Visibility = Visibility.Visible;
        DimRight.Visibility = Visibility.Visible;
        CaptureMouse();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var p = e.GetPosition(RootCanvas);
        var x = Math.Min(_start.X, p.X);
        var y = Math.Min(_start.Y, p.Y);
        var w = Math.Abs(p.X - _start.X);
        var h = Math.Abs(p.Y - _start.Y);

        Canvas.SetLeft(SelectionRect, x);
        Canvas.SetTop(SelectionRect, y);
        SelectionRect.Width = w;
        SelectionRect.Height = h;

        UpdateCutoutMask(x, y, w, h);
        UpdateSizeBadge(x, y, w, h);
    }

    private void UpdateCutoutMask(double x, double y, double w, double h)
    {
        var canvasW = Math.Max(0, ActualWidth);
        var canvasH = Math.Max(0, ActualHeight);

        Canvas.SetLeft(DimTop, 0);
        Canvas.SetTop(DimTop, 0);
        DimTop.Width = canvasW;
        DimTop.Height = Math.Max(0, y);

        Canvas.SetLeft(DimBottom, 0);
        Canvas.SetTop(DimBottom, y + h);
        DimBottom.Width = canvasW;
        DimBottom.Height = Math.Max(0, canvasH - (y + h));

        Canvas.SetLeft(DimLeft, 0);
        Canvas.SetTop(DimLeft, y);
        DimLeft.Width = Math.Max(0, x);
        DimLeft.Height = Math.Max(0, h);

        Canvas.SetLeft(DimRight, x + w);
        Canvas.SetTop(DimRight, y);
        DimRight.Width = Math.Max(0, canvasW - (x + w));
        DimRight.Height = Math.Max(0, h);
    }

    private void UpdateSizeBadge(double x, double y, double w, double h)
    {
        var src = PresentationSource.FromVisual(this);
        var m = src?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        var devSize = m.Transform(new Point(w, h));
        SizeBadgeText.Text = $"{(int)Math.Round(devSize.X)} × {(int)Math.Round(devSize.Y)}";

        var badgeY = y >= 28 ? y - 26 : y + h + 6;
        Canvas.SetLeft(SizeBadge, x);
        Canvas.SetTop(SizeBadge, Math.Max(4, badgeY));
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();

        var end = e.GetPosition(RootCanvas);
        var x = Math.Min(_start.X, end.X);
        var y = Math.Min(_start.Y, end.Y);
        var w = Math.Abs(end.X - _start.X);
        var h = Math.Abs(end.Y - _start.Y);

        if (w < 5 || h < 5) { SelectedRegion = null; Close(); return; }

        var src = PresentationSource.FromVisual(this);
        var m = src?.CompositionTarget?.TransformToDevice ?? Matrix.Identity;
        var topLeftDevice = m.Transform(new Point(x, y));
        var sizeDevice = m.Transform(new Point(w, h));

        SelectedRegion = new Rectangle(
            _virtualScreen.Left + (int)Math.Round(topLeftDevice.X),
            _virtualScreen.Top + (int)Math.Round(topLeftDevice.Y),
            (int)Math.Round(sizeDevice.X),
            (int)Math.Round(sizeDevice.Y));

        Close();
    }
}
