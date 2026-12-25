using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ParafacStudio.Core;

namespace ParafacStudio.App;

/// <summary>Saves a figure at its true size in cm: PNG, TIFF and JPG at the chosen dpi, or SVG, which has no fixed resolution.</summary>
public static class FigureExport
{
    public static readonly string[] Formats = [".png", ".tif", ".jpg", ".svg"];

    public static void Save(Figure f, string path, int dpi, bool transparent)
    {
        string kind = Path.GetExtension(path).ToLowerInvariant();
        if (kind == ".svg") { File.WriteAllText(path, f.ToSvg()); return; }
        // Made in memory first, so that a figure that is too large leaves no empty file.
        using var m = new MemoryStream(); Write(f, m, kind, dpi, transparent); File.WriteAllBytes(path, m.ToArray());
    }

    /// <summary>PNG image for the Word report.</summary>
    public static byte[] Png(Figure f) { using var m = new MemoryStream(); Write(f, m, ".png", 220, false); return m.ToArray(); }

    static void Write(Figure f, Stream o, string kind, int dpi, bool transparent)
    {
        dpi = Math.Clamp(dpi, 50, 2400); double w = Math.Ceiling(f.Width * dpi / 96), h = Math.Ceiling(f.Height * dpi / 96);
        if (w * h > 250e6) throw new InvalidOperationException($"The image would be {w:0} x {h:0} pixels, which is too large. Lower the dpi or the size, or save as SVG.");
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) { if (kind == ".jpg" || !transparent) dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, f.Width + 1, f.Height + 1)); f.Draw(new WpfSurface(dc, dpi / 96.0)); }
        var bmp = new RenderTargetBitmap((int)w, (int)h, dpi, dpi, PixelFormats.Pbgra32); bmp.Render(v);
        // Journals often refuse files with an alpha channel, so it is kept only when asked for.
        BitmapSource done = transparent && kind != ".jpg" ? bmp : new FormatConvertedBitmap(bmp, PixelFormats.Bgr24, null, 0);
        BitmapEncoder e = kind switch { ".tif" or ".tiff" => new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw }, ".jpg" or ".jpeg" => new JpegBitmapEncoder { QualityLevel = 97 }, _ => new PngBitmapEncoder() };
        e.Frames.Add(BitmapFrame.Create(done)); e.Save(o);
    }
}
