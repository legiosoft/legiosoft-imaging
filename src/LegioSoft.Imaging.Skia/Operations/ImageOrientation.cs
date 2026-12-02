using LegioSoft.Imaging.Skia.Core;
using SkiaSharp;

namespace LegioSoft.Imaging.Skia.Operations;

/// <summary>
/// Lossless 90-degree rotations and mirrors, expressed as the EXIF origin they undo.
/// </summary>
/// <remarks>
/// Every rotate/flip combination is one of the eight EXIF orientations, so rotate, flip and
/// auto-orient share one exact (nearest-neighbour, pixel-for-pixel) implementation.
/// </remarks>
internal static class ImageOrientation
{
    /// <summary>
    /// Whether making an image with this origin upright swaps its width and height.
    /// </summary>
    public static bool SwapsDimensions(SKEncodedOrigin origin) =>
        origin is SKEncodedOrigin.LeftTop
            or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom
            or SKEncodedOrigin.LeftBottom;

    /// <summary>
    /// Gets the size of the image after <see cref="Apply"/>.
    /// </summary>
    public static (int Width, int Height) GetOrientedSize(SKEncodedOrigin origin, int width, int height) =>
        SwapsDimensions(origin) ? (height, width) : (width, height);

    /// <summary>
    /// The transformation equal to a clockwise rotation by 90, 180 or 270 degrees.
    /// </summary>
    public static SKEncodedOrigin FromRotation(int degrees) => degrees switch
    {
        90 => SKEncodedOrigin.RightTop,
        180 => SKEncodedOrigin.BottomRight,
        270 => SKEncodedOrigin.LeftBottom,
        0 => SKEncodedOrigin.TopLeft,
        _ => throw new ArgumentException("Rotation must be 0, 90, 180, or 270 degrees", nameof(degrees))
    };

    /// <summary>
    /// The transformation equal to mirroring horizontally and/or vertically.
    /// </summary>
    public static SKEncodedOrigin FromFlip(bool horizontal, bool vertical) => (horizontal, vertical) switch
    {
        (true, true) => SKEncodedOrigin.BottomRight,
        (true, false) => SKEncodedOrigin.TopRight,
        (false, true) => SKEncodedOrigin.BottomLeft,
        _ => SKEncodedOrigin.TopLeft
    };

    /// <summary>
    /// Makes pixels stored with the given EXIF origin upright.
    /// </summary>
    /// <param name="source">Source bitmap. Caller is responsible for disposal.</param>
    /// <param name="origin">EXIF origin of the stored pixels.</param>
    /// <returns>New bitmap (also for <see cref="SKEncodedOrigin.TopLeft"/>). Caller is responsible for disposal.</returns>
    public static SKBitmap Apply(SKBitmap source, SKEncodedOrigin origin)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        var (width, height) = GetOrientedSize(origin, source.Width, source.Height);
        var result = BitmapFactory.Allocate(source.Info.WithSize(width, height));

        try
        {
            var matrix = GetMatrix(origin, source.Width, source.Height);
            using var canvas = new SKCanvas(result);
            using var image = BitmapFactory.WrapAsImage(source);
            using var paint = new SKPaint();
            paint.BlendMode = SKBlendMode.Src;
            canvas.SetMatrix(in matrix);
            canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), paint);
            canvas.Flush();
        }
        catch
        {
            result.Dispose();
            throw;
        }

        return result;
    }

    /// <summary>
    /// The transformation that undoes <paramref name="origin"/>.
    /// </summary>
    public static SKEncodedOrigin Inverse(SKEncodedOrigin origin) => origin switch
    {
        SKEncodedOrigin.RightTop => SKEncodedOrigin.LeftBottom,
        SKEncodedOrigin.LeftBottom => SKEncodedOrigin.RightTop,
        _ => origin
    };

    /// <summary>
    /// Maps a rectangle from the coordinates of an image of the given size to the coordinates of the same
    /// image after <see cref="Apply"/>.
    /// </summary>
    public static SKRect MapRect(SKEncodedOrigin origin, SKRect rect, int width, int height) =>
        GetMatrix(origin, width, height).MapRect(rect);

    /// <summary>
    /// Integer version of <see cref="MapRect(SKEncodedOrigin, SKRect, int, int)"/> (exact for 90-degree turns).
    /// </summary>
    public static SKRectI MapRect(SKEncodedOrigin origin, SKRectI rect, int width, int height)
    {
        var mapped = MapRect(origin, (SKRect)rect, width, height);
        return new SKRectI((int)Math.Round(mapped.Left), (int)Math.Round(mapped.Top),
            (int)Math.Round(mapped.Right), (int)Math.Round(mapped.Bottom));
    }

    /// <summary>
    /// Maps stored pixel coordinates to upright coordinates (x' = scaleX*x + skewX*y + transX, ...).
    /// </summary>
    private static SKMatrix GetMatrix(SKEncodedOrigin origin, int width, int height) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, width, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, width, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, height, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, height, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, height, -1, 0, width, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, width, 0, 0, 1),
        _ => SKMatrix.Identity
    };
}
