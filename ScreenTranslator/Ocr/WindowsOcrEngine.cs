using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace ScreenTranslator.Ocr;

/// <summary>
/// Recommended, default OCR engine. Uses the OCR that ships with Windows 10/11
/// (Windows.Media.Ocr). No downloads, no models to manage, very fast, and it uses the
/// language packs already installed under Settings > Time &amp; Language > Language &amp; region.
///
/// If a language isn't recognized, the user needs to install its optional "Language pack" /
/// "handwriting and OCR" feature from Windows Settings - this class surfaces a clear error
/// telling them exactly that instead of failing silently.
/// </summary>
public sealed class WindowsOcrEngine : IOcrEngine
{
    public string Name => "Windows OCR (recommended)";

    private readonly ConcurrentDictionary<string, OcrEngine> _engineCache = new(StringComparer.OrdinalIgnoreCase);

    public static bool IsLanguageAvailable(string bcp47Tag)
    {
        try
        {
            var lang = new Language(bcp47Tag);
            return OcrEngine.IsLanguageSupported(lang);
        }
        catch
        {
            return false;
        }
    }

    public bool ProvidesLineBounds => true;

    public async Task<string> RecognizeAsync(Bitmap bitmap, string languageKey, CancellationToken ct)
    {
        if (Math.Max(bitmap.Width, bitmap.Height) > OcrEngine.MaxImageDimension)
            return string.Join("\n", (await RecognizeLinesAsync(bitmap, languageKey, ct))!.Select(l => l.Text));
        var result = await RunOcrAsync(bitmap, languageKey, ct);

        // Windows OCR returns text line-by-line; join with newlines to keep subtitle
        // blocks readable while still separating clearly distinct lines.
        var sb = new StringBuilder();
        foreach (var line in result.Lines)
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(line.Text);
        }
        return sb.ToString().Trim();
    }

    public async Task<IReadOnlyList<OcrTextLine>?> RecognizeLinesAsync(Bitmap bitmap, string languageKey, CancellationToken ct)
    {
        var limit = (int)OcrEngine.MaxImageDimension;
        if (Math.Max(bitmap.Width, bitmap.Height) > limit)
        {
            var pieces = new List<OcrTextLine>();
            int overlap = Math.Min(160, limit / 4);
            for (int y = 0; y < bitmap.Height; y += limit - overlap)
            {
                for (int x = 0; x < bitmap.Width; x += limit - overlap)
                {
                    var crop = new Rectangle(x, y, Math.Min(limit, bitmap.Width - x), Math.Min(limit, bitmap.Height - y));
                    using var tile = bitmap.Clone(crop, PixelFormat.Format32bppArgb);
                    var rows = await RecognizeLinesAsync(tile, languageKey, ct);
                    foreach (var line in rows!)
                    {
                        var box = line.Bounds; box.Offset(x, y);
                        if (!pieces.Any(a => a.Text == line.Text && a.Bounds.IntersectsWith(box)))
                            pieces.Add(new OcrTextLine(line.Text, box));
                    }
                    if (crop.Right == bitmap.Width) break;
                }
                if (y + limit >= bitmap.Height) break;
            }
            return pieces.OrderBy(l => l.Bounds.Top).ThenBy(l => l.Bounds.Left).ToList();
        }
        var result = await RunOcrAsync(bitmap, languageKey, ct);

        var lines = new List<OcrTextLine>();
        foreach (var line in result.Lines)
        {
            if (line.Words.Count == 0) continue;

            // A line's box is the union of its words' boxes.
            double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
            foreach (var word in line.Words)
            {
                var r = word.BoundingRect;
                left = Math.Min(left, r.X);
                top = Math.Min(top, r.Y);
                right = Math.Max(right, r.X + r.Width);
                bottom = Math.Max(bottom, r.Y + r.Height);
            }

            lines.Add(new OcrTextLine(
                line.Text,
                Rectangle.FromLTRB((int)Math.Floor(left), (int)Math.Floor(top), (int)Math.Ceiling(right), (int)Math.Ceiling(bottom))));
        }
        return lines;
    }

    private async Task<OcrResult> RunOcrAsync(Bitmap bitmap, string languageKey, CancellationToken ct)
    {
        var engine = GetOrCreateEngine(languageKey);
        using var softwareBitmap = ConvertToSoftwareBitmap(bitmap);
        return await engine.RecognizeAsync(softwareBitmap).AsTask(ct);
    }

    private OcrEngine GetOrCreateEngine(string languageKey)
    {
        return _engineCache.GetOrAdd(languageKey, key =>
        {
            var info = Models.LanguageCatalog.ByKey(key);
            if (info.WindowsOcrTag == null)
                throw new NotSupportedException($"Windows OCR has no mapping for '{info.DisplayName}'.");

            var language = new Language(info.WindowsOcrTag);
            return OcrEngine.TryCreateFromLanguage(language)
                ?? throw new InvalidOperationException(
                    $"The Windows OCR language pack for '{info.DisplayName}' ({info.WindowsOcrTag}) is not installed. " +
                    "Install it from Settings > Time & Language > Language & region > Add a language " +
                    "(enable the \"Optical character recognition\" feature for that language), then restart the app.");
        });
    }

    /// <summary>
    /// Converts a GDI+ Bitmap directly to a WinRT SoftwareBitmap (Bgra8, Premultiplied) via
    /// LockBits, avoiding PNG encode + decode overhead on every polling tick.
    /// </summary>
    private static SoftwareBitmap ConvertToSoftwareBitmap(Bitmap bitmap)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        var rect = new Rectangle(0, 0, width, height);
        var rowBytes = width * 4;
        var pixels = new byte[rowBytes * height];

        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var stride = data.Stride;
            var scan0 = data.Scan0;
            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(IntPtr.Add(scan0, y * stride), pixels, y * rowBytes, rowBytes);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            width,
            height,
            BitmapAlphaMode.Premultiplied);
    }

    public ValueTask DisposeAsync()
    {
        _engineCache.Clear();
        return ValueTask.CompletedTask;
    }
}
