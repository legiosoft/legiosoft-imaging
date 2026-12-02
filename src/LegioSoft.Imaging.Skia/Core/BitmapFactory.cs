using SkiaSharp;

namespace LegioSoft.Imaging.Skia.Core;

/// <summary>
/// Small helpers shared by the operations for allocating bitmaps and drawing them without copies.
/// </summary>
internal static class BitmapFactory
{
    /// <summary>
    /// Largest width or height of any bitmap the library allocates (16,384 pixels).
    /// </summary>
    internal const int MaxDimension = 16384;

    /// <summary>
    /// Largest pixel buffer the library allocates (512 MB).
    /// </summary>
    internal const long MaxBytes = 512L * 1024 * 1024;

    /// <summary>
    /// Allocates a zero-initialized bitmap after checking it against the library's size limits.
    /// </summary>
    /// <param name="info">Size, color type, alpha type and color space of the bitmap.</param>
    /// <returns>New bitmap. Caller is responsible for disposal.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the size is not positive, exceeds 16,384 pixels
    /// on a side or 512 MB, or the pixels cannot be allocated.</exception>
    public static SKBitmap Allocate(SKImageInfo info)
    {
        EnsureWithinLimits(info);

        var bitmap = new SKBitmap();
        if (!bitmap.TryAllocPixels(info) || bitmap.GetPixels() == IntPtr.Zero)
        {
            bitmap.Dispose();
            throw new InvalidOperationException(
                $"Failed to allocate memory for a {info.Width}x{info.Height} bitmap.");
        }

        return bitmap;
    }

    /// <summary>
    /// Checks a bitmap size against the library's hard limits without allocating anything.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the size is outside the limits.</exception>
    public static void EnsureWithinLimits(SKImageInfo info)
    {
        if (info.Width <= 0 || info.Height <= 0)
            throw new InvalidOperationException($"Invalid bitmap size: {info.Width}x{info.Height}");

        if (info.Width > MaxDimension || info.Height > MaxDimension)
            throw new InvalidOperationException(
                $"Bitmap size {info.Width}x{info.Height} exceeds the maximum of {MaxDimension}x{MaxDimension}.");

        var bytesPerPixel = Math.Max(1, info.BytesPerPixel);
        if ((long)info.Width * info.Height * bytesPerPixel > MaxBytes)
            throw new InvalidOperationException(
                $"Bitmap size {info.Width}x{info.Height} would need more than {MaxBytes / (1024 * 1024)} MB.");
    }

    /// <summary>
    /// Wraps a bitmap's pixels in an <see cref="SKImage"/> without copying them.
    /// </summary>
    /// <param name="bitmap">Source bitmap. Must stay alive and unchanged while the image is used.</param>
    /// <returns>An image sharing the bitmap's pixels. Caller is responsible for disposal.</returns>
    public static SKImage WrapAsImage(SKBitmap bitmap)
    {
        using var pixmap = bitmap.PeekPixels()
                           ?? throw new InvalidOperationException("Bitmap has no pixels.");
        return SKImage.FromPixels(pixmap)
               ?? throw new InvalidOperationException("Failed to wrap bitmap pixels.");
    }
}
