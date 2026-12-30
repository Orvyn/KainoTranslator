using System;
using System.Collections.Generic;
using System.Drawing;

namespace ScreenTranslator.Overlay;

public enum BlockAlignment
{
    Left,
    Center
}

/// <summary>One block of source text found on screen plus its translation. <see cref="Bounds"/> is in
/// the pixels of the owning frame's image. <see cref="Speaker"/> is the translated name of whoever is
/// talking, when the block starts with one - kept apart from <see cref="Text"/> so it can be styled.</summary>
public sealed record ReplacementBlock(Rectangle Bounds, string? Speaker, string Text, double LineHeight, int LineCount, BlockAlignment Alignment);

/// <summary>
/// Everything the replace-text overlay needs: a screenshot taken while the source text was on
/// screen (so the text can be blurred out of it), where that screenshot sits on the screen, and the
/// translated blocks to draw over it. Owns its bitmap - dispose it once it has been rendered.
/// </summary>
public sealed class ReplacementFrame : IDisposable
{
    public ReplacementFrame(Bitmap image, Point origin, IReadOnlyList<ReplacementBlock> blocks)
    {
        Image = image;
        Origin = origin;
        Blocks = blocks;
    }

    public Bitmap Image { get; }

    /// <summary>Screen position (physical pixels) of the image's top-left corner.</summary>
    public Point Origin { get; }

    public IReadOnlyList<ReplacementBlock> Blocks { get; }

    public record Prepared(Rectangle Crop, System.Windows.Media.Imaging.BitmapSource Backdrop,
        System.Windows.Media.Color Foreground, System.Windows.Media.Color Background);
    public Dictionary<ReplacementBlock, Prepared> Layers { get; } = new();
    public void Prepare(CancellationToken ct)
    {
        foreach (var b in Blocks)
        {
            ct.ThrowIfCancellationRequested();
            var pad = (int)Math.Clamp(b.LineHeight * 0.5, 6, 20);
            var crop = Rectangle.Intersect(new Rectangle(Point.Empty, Image.Size), Rectangle.Inflate(b.Bounds, pad, pad));
            if (crop.Width < 2 || crop.Height < 2) continue;
            var bitmap = TextEraser.Erase(Image, crop, b.Bounds, (int)Math.Clamp(b.LineHeight * 0.3, 3, 12),
                Math.Max(2, pad - 2), out var fg, out var bg);
            Layers[b] = new(crop, bitmap, fg, bg);
        }
    }
    public void Dispose() => Image.Dispose();
}
