using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using ScreenTranslator.Models;
namespace ScreenTranslator.Capture;
public static class GameWindow
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint id);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rectangle r);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    public static Rectangle Bounds(IntPtr h) { var p = Point.Empty; return h != IntPtr.Zero && !IsIconic(h) && GetClientRect(h, out var r) && ClientToScreen(h, ref p) ? new Rectangle(p, r.Size) : Rectangle.Empty; }
    public static (string Name, Rectangle Bounds) Active()
    {
        try
        {
            var h = GetForegroundWindow(); GetWindowThreadProcessId(h, out var pid);
            using var proc = Process.GetProcessById((int)pid);
            var p = Point.Empty;
            if (!IsIconic(h) && GetClientRect(h, out var r) && ClientToScreen(h, ref p)) return (proc.ProcessName, new Rectangle(p, r.Size));
        }
        catch { }
        return ("", Rectangle.Empty);
    }
    public static bool Match(string? name, string actual) => !string.IsNullOrWhiteSpace(name) &&
        string.Equals(System.IO.Path.GetFileNameWithoutExtension(name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name : name + ".exe"), actual, StringComparison.OrdinalIgnoreCase);
    public static Rectangle Resolve(CaptureRegionSettings r, Rectangle client)
    {
        var box = new Rectangle(r.X, r.Y, r.Width, r.Height);
        if (r.Relative && client.IsEmpty) return Rectangle.Empty;
        if (r.Relative)
        {
            double x = (double)client.Width / Math.Max(1, r.BaseWidth), y = (double)client.Height / Math.Max(1, r.BaseHeight);
            box = new Rectangle(client.X + (int)(r.X * x), client.Y + (int)(r.Y * y), (int)(r.Width * x), (int)(r.Height * y));
        }
        return client.IsEmpty ? box : Rectangle.Intersect(box, client);
    }
    public static CaptureRegionSettings Store(Rectangle area, Rectangle client)
    {
        if (!client.IsEmpty) area = Rectangle.Intersect(area, client);
        return new()
        {
            X = area.X - client.X,
            Y = area.Y - client.Y,
            Width = area.Width,
            Height = area.Height,
            HasRegion = area.Width > 0 && area.Height > 0,
            Relative = !client.IsEmpty,
            BaseWidth = client.Width,
            BaseHeight = client.Height
        };
    }
}
