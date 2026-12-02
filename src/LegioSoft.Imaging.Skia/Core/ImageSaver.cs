using LegioSoft.Imaging.Core.Enums;
using SkiaSharp;

namespace LegioSoft.Imaging.Skia.Core;

/// <summary>
/// Encodes bitmaps as PNG, JPEG or WebP.
/// </summary>
/// <remarks>
/// Output is always sRGB: bitmaps tagged with another color space are converted first, and the file is
/// written without an ICC profile (untagged images are treated as sRGB by browsers and viewers, and the
/// profile would add about 0.5 KB to every file). JPEG cannot store transparency, so bitmaps with alpha are
/// flattened onto a background color (white by default) instead of turning transparent areas black.
/// </remarks>
internal static class ImageSaver
{
    /// <summary>
    /// Default color transparent pixels are flattened onto when encoding to a format without alpha.
    /// </summary>
    internal static readonly SKColor DefaultBackground = SKColors.White;

    public static byte[] SaveBitmap(SKBitmap bitmap, LegioImageFormat format, int quality = 90,
        SKColor? background = null)
    {
        if (bitmap == null)
            throw new ArgumentNullException(nameof(bitmap));

        if (bitmap.Width <= 0 || bitmap.Height <= 0)
            throw new ArgumentException("Bitmap must have valid dimensions", nameof(bitmap));

        var skiaFormat = ConvertToSkiaFormat(format);
        var adjustedQuality = AdjustQualityForFormat(format, quality);

        using var ms = new MemoryStream();
        var success = Encode(bitmap, ms, format, skiaFormat, adjustedQuality, background);

        if (!success || ms.Length == 0)
            throw new InvalidOperationException($"Failed to encode image as {format}");

        return ms.ToArray();
    }

    public static void SaveBitmap(SKBitmap bitmap, Stream outputStream, LegioImageFormat format, int quality = 90,
        SKColor? background = null)
    {
        if (bitmap == null)
            throw new ArgumentNullException(nameof(bitmap));

        if (outputStream == null)
            throw new ArgumentNullException(nameof(outputStream));

        if (bitmap.Width <= 0 || bitmap.Height <= 0)
            throw new ArgumentException("Bitmap must have valid dimensions", nameof(bitmap));

        var skiaFormat = ConvertToSkiaFormat(format);
        var adjustedQuality = AdjustQualityForFormat(format, quality);

        var success = Encode(bitmap, outputStream, format, skiaFormat, adjustedQuality, background);

        if (!success)
            throw new InvalidOperationException($"Failed to encode image as {format}");
    }

    /// <summary>
    /// Maps a file extension (.jpg, .jpeg, .png, .webp) to a format.
    /// </summary>
    /// <param name="filePath">File path or name.</param>
    /// <returns>The format, or null when the extension is missing or unknown.</returns>
    internal static LegioImageFormat? FormatFromExtension(string? filePath)
    {
        return Path.GetExtension(filePath)?.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" or ".jpe" or ".jfif" => LegioImageFormat.Jpeg,
            ".png" => LegioImageFormat.Png,
            ".webp" => LegioImageFormat.WebP,
            _ => null
        };
    }

    private static bool Encode(SKBitmap bitmap, Stream stream, LegioImageFormat format,
        SKEncodedImageFormat skiaFormat, int quality, SKColor? background)
    {
        using var prepared = PrepareForEncoding(bitmap, format, background);
        var source = prepared ?? bitmap;

        using var pixmap = source.PeekPixels();
        if (pixmap == null)
            throw new InvalidOperationException("Bitmap has no pixels to encode.");

        // The pixels are sRGB at this point; drop the tag so no ICC profile is embedded.
        using var untagged = pixmap.WithColorSpace(null!);
        return untagged.Encode(stream, skiaFormat, quality);
    }

    /// <summary>
    /// Returns an sRGB, 32-bit (and, for JPEG, opaque) copy of the bitmap when one is needed, otherwise null.
    /// </summary>
    private static SKBitmap? PrepareForEncoding(SKBitmap bitmap, LegioImageFormat format, SKColor? background)
    {
        var colorSpace = bitmap.ColorSpace;
        var needsConversion = colorSpace != null && !colorSpace.IsSrgb;
        var needsFlatten = format == LegioImageFormat.Jpeg && bitmap.AlphaType != SKAlphaType.Opaque;
        var needsColorType = bitmap.ColorType != SKColorType.Rgba8888 && bitmap.ColorType != SKColorType.Bgra8888;

        if (!needsConversion && !needsFlatten && !needsColorType)
            return null;

        var alphaType = needsFlatten || bitmap.AlphaType == SKAlphaType.Opaque
            ? SKAlphaType.Opaque
            : SKAlphaType.Premul;
        var info = new SKImageInfo(bitmap.Width, bitmap.Height, SKImageInfo.PlatformColorType, alphaType,
            SKColorSpace.CreateSrgb());

        var result = BitmapFactory.Allocate(info);

        using var canvas = new SKCanvas(result);
        canvas.Clear(needsFlatten ? (background ?? DefaultBackground).WithAlpha(255) : SKColors.Transparent);
        canvas.DrawBitmap(bitmap, 0, 0);
        canvas.Flush();
        return result;
    }

    private static SKEncodedImageFormat ConvertToSkiaFormat(LegioImageFormat format)
    {
        return format switch
        {
            LegioImageFormat.Jpeg => SKEncodedImageFormat.Jpeg,
            LegioImageFormat.WebP => SKEncodedImageFormat.Webp,
            LegioImageFormat.Png => SKEncodedImageFormat.Png,
            _ => throw new NotSupportedException($"Unsupported image format: {format}")
        };
    }

    private static int AdjustQualityForFormat(LegioImageFormat format, int quality)
    {
        return format switch
        {
            LegioImageFormat.Png => 100,
            LegioImageFormat.WebP when quality == 100 => 100,
            _ => Math.Clamp(quality, 0, 100)
        };
    }
}
