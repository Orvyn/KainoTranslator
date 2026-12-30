using System.Drawing;
using ScreenTranslator.Models;
using ScreenTranslator.Ocr;
using ScreenTranslator.Translation;
namespace System.Drawing
{
    public sealed class Bitmap(string raw) : IDisposable
    {
        public string Raw = raw; public Bitmap Clone() => new Bitmap(Raw);
        public void Dispose() { }
    }
}
namespace ScreenTranslator.Capture
{
    public static class ScreenCapture
    {
        public static string Text = "";
        public static Bitmap CaptureRegion(Rectangle area) => new(Text);
        public static long QuickHash(Bitmap b) => b.Raw.GetHashCode();
    }
    public static class GameWindow
    {
        public static (string Name, Rectangle Bounds) Active() => ("", Rectangle.Empty);
        public static bool Match(string? n, string a) => false;
        public static Rectangle Resolve(CaptureRegionSettings r, Rectangle c) => new(r.X, r.Y, r.Width, r.Height);
    }
}
namespace ScreenTranslator.Ocr
{
    public static class OcrEngineFactory { public static IOcrEngine Create(AppSettings s) => new TestReader(); }
    sealed class TestReader : IOcrEngine
    {
        public string Name => "test";
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public Task<string> RecognizeAsync(Bitmap b, string l, CancellationToken ct) => Task.FromResult(b.Raw);
        public bool ProvidesLineBounds => true;
        public Task<IReadOnlyList<OcrTextLine>?> RecognizeLinesAsync(Bitmap b, string l, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<OcrTextLine>?>(b.Raw == "" ? Array.Empty<OcrTextLine>() : new[] { new OcrTextLine(b.Raw, new Rectangle(2, 2, 300, 30)) });
    }
}
namespace ScreenTranslator.Overlay
{
    public enum BlockAlignment { Left, Center }
    public record ReplacementBlock(Rectangle Bounds, string? Speaker, string Text, double Height, int Lines, BlockAlignment Alignment);
    public class ReplacementFrame(Bitmap img, Point p, ReplacementBlock[] parts) : IDisposable
    {
        public ReplacementBlock[] Blocks = parts;
        public Point Origin = p;
        public void Prepare(CancellationToken ct) { }
        public void Dispose() => img.Dispose();
    }
}
