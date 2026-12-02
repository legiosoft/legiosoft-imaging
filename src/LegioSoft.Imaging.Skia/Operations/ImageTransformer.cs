using SkiaSharp;

namespace LegioSoft.Imaging.Skia.Operations;

/// <summary>
/// Provides image transformation functionality (rotate, flip).
/// </summary>
internal static class ImageTransformer
{
    /// <summary>
    /// Rotates a bitmap clockwise by 90, 180, or 270 degrees.
    /// </summary>
    /// <param name="source">Source bitmap to rotate. Caller is responsible for disposal.</param>
    /// <param name="degrees">Rotation angle. Must be 90, 180, or 270.</param>
    /// <returns>New rotated bitmap. Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when source is null.</exception>
    /// <exception cref="ArgumentException">Thrown when degrees is not a valid rotation value.</exception>
    /// <remarks>
    /// For 90 and 270 degree rotations, width and height are swapped. The rotation is pixel-exact.
    /// </remarks>
    public static SKBitmap Rotate(SKBitmap source, int degrees)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        if (degrees != 90 && degrees != 180 && degrees != 270)
            throw new ArgumentException("Rotation must be 90, 180, or 270 degrees", nameof(degrees));

        return ImageOrientation.Apply(source, ImageOrientation.FromRotation(degrees));
    }

    /// <summary>
    /// Flips a bitmap horizontally and/or vertically.
    /// </summary>
    /// <param name="source">Source bitmap to flip. Caller is responsible for disposal.</param>
    /// <param name="horizontal">Mirror horizontally.</param>
    /// <param name="vertical">Mirror vertically.</param>
    /// <returns>New flipped bitmap. Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when source is null.</exception>
    public static SKBitmap Flip(SKBitmap source, bool horizontal, bool vertical)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        return ImageOrientation.Apply(source, ImageOrientation.FromFlip(horizontal, vertical));
    }
}
