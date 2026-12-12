using System.Runtime.InteropServices;
using OldSchoolForms.Ui.Core;
using SkiaSharp;

namespace OldSchoolForms.Ui.Rendering;

/// <summary>
    /// Provides font rendering using SkiaSharp's SKPaint and SKFont APIs.
    /// Supports cross-platform font discovery and caches typefaces for performance.
    /// Text is rendered directly to the SKCanvas, eliminating per-frame texture creation.
    /// </summary>
    public class SkiaFontRenderer : IDisposable
    {
        private readonly Dictionary<string, SKTypeface> _typefaceCache = new();
        private float _zoom = 1.0f;
        private bool _disposed;

    /// <summary>
    /// Gets or sets the zoom factor for font scaling.
    /// </summary>
    public float Zoom
    {
        get => _zoom;
        set => _zoom = value > 0 ? value : 1.0f;
    }

    /// <summary>
    /// Draws text at the specified location on the given canvas.
    /// </summary>
    /// <param name="text">The text to draw.</param>
    /// <param name="font">The font to use.</param>
    /// <param name="color">The text color.</param>
    /// <param name="x">The x-coordinate.</param>
    /// <param name="y">The y-coordinate.</param>
    /// <param name="canvas">The SkiaSharp canvas to draw on.</param>
    /// <param name="zoom">The zoom factor for font scaling. If not specified, uses the renderer's zoom.</param>
    public void DrawText(string text, Core.Font font, Core.Color color, float x, float y, SKCanvas canvas, float zoom = 1.0f)
    {
        if (string.IsNullOrEmpty(text)) return;

        var typeface = GetOrLoadTypeface(font.Name, font.Style);
        if (typeface == null)
            return;

        float scaledSize = font.Size * zoom;
        using var paint = new SKPaint
        {
            Color = new SKColor(color.R, color.G, color.B, color.A),
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            TextSize = scaledSize,
            Typeface = typeface,
            FakeBoldText = font.Style.HasFlag(Core.FontStyle.Bold)
        };

        bool fakeItalic = font.Style.HasFlag(Core.FontStyle.Italic) && !typeface.IsItalic;

        if (fakeItalic)
        {
            canvas.Save();
            canvas.Translate(x, y + scaledSize);
            canvas.Skew(-0.2f, 0);
            canvas.DrawText(text, 0, 0, paint);

            float textWidth = paint.MeasureText(text);
            float lineWidth = Math.Max(1, scaledSize / 14f);

            if (font.Style.HasFlag(Core.FontStyle.Underline))
            {
                using var linePaint = new SKPaint
                {
                    Color = new SKColor(color.R, color.G, color.B, color.A),
                    StrokeWidth = lineWidth,
                    Style = SKPaintStyle.Stroke,
                    IsAntialias = true
                };
                canvas.DrawLine(0, 1.5f, textWidth, 1.5f, linePaint);
            }

            if (font.Style.HasFlag(Core.FontStyle.Strikeout))
            {
                using var linePaint = new SKPaint
                {
                    Color = new SKColor(color.R, color.G, color.B, color.A),
                    StrokeWidth = lineWidth,
                    Style = SKPaintStyle.Stroke,
                    IsAntialias = true
                };
                canvas.DrawLine(0, -scaledSize * 0.3f, textWidth, -scaledSize * 0.3f, linePaint);
            }

            canvas.Restore();
        }
        else
        {
            canvas.DrawText(text, x, y + scaledSize, paint);

            float textWidth = paint.MeasureText(text);
            float lineWidth = Math.Max(1, scaledSize / 14f);

            if (font.Style.HasFlag(Core.FontStyle.Underline))
            {
                using var linePaint = new SKPaint
                {
                    Color = new SKColor(color.R, color.G, color.B, color.A),
                    StrokeWidth = lineWidth,
                    Style = SKPaintStyle.Stroke,
                    IsAntialias = true
                };
                canvas.DrawLine(x, y + scaledSize + 1.5f, x + textWidth, y + scaledSize + 1.5f, linePaint);
            }

            if (font.Style.HasFlag(Core.FontStyle.Strikeout))
            {
                using var linePaint = new SKPaint
                {
                    Color = new SKColor(color.R, color.G, color.B, color.A),
                    StrokeWidth = lineWidth,
                    Style = SKPaintStyle.Stroke,
                    IsAntialias = true
                };
                float strikeY = y + scaledSize * 0.5f;
                canvas.DrawLine(x, strikeY, x + textWidth, strikeY, linePaint);
            }
        }
    }

    /// <summary>
    /// Measures the dimensions of the specified text.
    /// </summary>
    /// <param name="text">The text to measure.</param>
    /// <param name="font">The font to use.</param>
    /// <param name="zoom">The zoom factor for scaling. If not specified, uses the renderer's zoom.</param>
    /// <returns>A tuple containing the width and height.</returns>
    public (int width, int height) MeasureText(string text, Core.Font font, float zoom = 1.0f)
    {
        if (string.IsNullOrEmpty(text))
            return (0, 0);

        var typeface = GetOrLoadTypeface(font.Name, font.Style);
        float scaledSize = font.Size * zoom;
        if (typeface == null)
        {
            return ((int)MathF.Round(text.Length * scaledSize * 0.6f), (int)MathF.Round(scaledSize));
        }

        using var paint = new SKPaint
        {
            TextSize = scaledSize,
            Typeface = typeface,
            FakeBoldText = font.Style.HasFlag(Core.FontStyle.Bold),
            IsAntialias = true
        };

        var metrics = paint.GetFontMetrics(out var fontMetrics);
        float width = paint.MeasureText(text);
        return ((int)MathF.Round(width), (int)MathF.Round(fontMetrics.Descent - fontMetrics.Ascent));
    }

    private SKTypeface? GetOrLoadTypeface(string fontName, FontStyle style)
    {
        var styleKey = $"{fontName}:{style}";
        if (_typefaceCache.TryGetValue(styleKey, out var cached))
            return cached;

        foreach (var dir in GetFontDirectories())
        {
            if (!Directory.Exists(dir)) continue;

            var candidates = Directory.GetFiles(dir, "*.ttf", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(dir, "*.otf", SearchOption.AllDirectories));

            foreach (var file in candidates)
            {
                var fileName = Path.GetFileNameWithoutExtension(file);
                var isBold = style.HasFlag(FontStyle.Bold);
                var isItalic = style.HasFlag(FontStyle.Italic);

                if (IsFontMatch(fileName, fontName, isBold, isItalic))
                {
                    try
                    {
                        var typeface = SKTypeface.FromFile(file);
                        if (typeface != null)
                        {
                            _typefaceCache[styleKey] = typeface;
                            return typeface;
                        }
                    }
                    catch
                    {
                        continue;
                    }
                }
            }
        }

        foreach (var dir in GetFontDirectories())
        {
            if (!Directory.Exists(dir)) continue;

            var candidates = Directory.GetFiles(dir, "*.ttf", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(dir, "*.otf", SearchOption.AllDirectories));

            foreach (var file in candidates)
            {
                var fileName = Path.GetFileNameWithoutExtension(file);
                if (IsFallbackFontMatch(fileName))
                {
                    try
                    {
                        var typeface = SKTypeface.FromFile(file);
                        if (typeface != null)
                        {
                            _typefaceCache[styleKey] = typeface;
                            return typeface;
                        }
                    }
                    catch
                    {
                        continue;
                    }
                }
            }
        }

        try
        {
            var defaultTypeface = SKTypeface.FromFamilyName(fontName);
            if (defaultTypeface != null)
            {
                _typefaceCache[styleKey] = defaultTypeface;
                return defaultTypeface;
            }
        }
        catch { }

        return null;
    }

    private static IEnumerable<string> GetFontDirectories()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            return new[] { Path.Combine(windir, "Fonts") };
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return new[] { "/Library/Fonts", "/System/Library/Fonts", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Library", "Fonts") };
        }

        return new[] { "/usr/share/fonts", "/usr/local/share/fonts", "/run/current-system/sw/share/fonts" };
    }

    private static bool IsFontMatch(string fileName, string fontName, bool bold, bool italic)
    {
        // Normalize away spaces/separators on BOTH sides so multi-word family names
        // (e.g. "Times New Roman", "Courier New") match font files whether the file
        // name uses spaces ("Times New Roman.ttf") or none ("timesnewroman.ttf").
        // Previously only the requested name was de-spaced, which made spaced file
        // names fail to match and silently fall back to a default typeface.
        var normalizedFile = fileName.ToLowerInvariant()
            .Replace(" ", "").Replace("-", "").Replace("_", "");
        var normalizedRequested = fontName.ToLowerInvariant()
            .Replace(" ", "").Replace("-", "").Replace("_", "");

        if (normalizedFile.Contains(normalizedRequested))
        {
            if (bold && italic && normalizedFile.Contains("bolditalic")) return true;
            if (bold && normalizedFile.Contains("bold") && !normalizedFile.Contains("italic")) return true;
            if (italic && normalizedFile.Contains("italic") && !normalizedFile.Contains("bold")) return true;
            if (!bold && !italic && !normalizedFile.Contains("bold") && !normalizedFile.Contains("italic")) return true;
        }

        return false;
    }

    private static bool IsFallbackFontMatch(string fileName)
    {
        var fileLower = fileName.ToLowerInvariant();
        return fileLower.Contains("dejavusans") && !fileLower.Contains("bold") && !fileLower.Contains("italic")
            || fileLower.Contains("liberationsans") && !fileLower.Contains("bold") && !fileLower.Contains("italic")
            || fileLower.Contains("freesans") && !fileLower.Contains("bold") && !fileLower.Contains("italic")
            || fileLower.Contains("arial") && !fileLower.Contains("bold") && !fileLower.Contains("italic");
    }

    /// <summary>
    /// Releases all resources used by this SkiaFontRenderer.
    /// </summary>
    public void Dispose()
    {
        if (!_disposed)
        {
            foreach (var typeface in _typefaceCache.Values)
                typeface.Dispose();
            _typefaceCache.Clear();
            _disposed = true;
        }
    }
}