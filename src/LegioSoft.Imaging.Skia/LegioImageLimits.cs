using SkiaSharp;

namespace LegioSoft.Imaging.Skia;

/// <summary>
/// Size limits checked against the image header before any pixels are decoded, so oversized uploads
/// ("decompression bombs") are rejected cheaply.
/// </summary>
/// <remarks>
/// Pass an instance to <see cref="LegioImageBuilder.Load(byte[], LegioImageLimits)"/> (or the file/stream
/// overloads). Independently of these limits the library never allocates a bitmap larger than 16,384 pixels
/// on a side or 512 MB.
/// </remarks>
/// <example>
/// <code>
/// var limits = new LegioImageLimits { MaxWidth = 8000, MaxHeight = 8000, MaxPixels = 40_000_000 };
/// var builder = LegioImageBuilder.Load(upload, limits); // throws before decoding if too large
/// </code>
/// </example>
public sealed class LegioImageLimits
{
    private int _maxWidth = 16384;
    private int _maxHeight = 16384;
    private long _maxPixels = 512L * 1024 * 1024 / 4;

    /// <summary>
    /// The library defaults: 16,384 x 16,384 pixels and 134,217,728 pixels (512 MB at 4 bytes per pixel).
    /// </summary>
    /// <remarks>
    /// Returns a new instance on every call, so changing the returned object never affects other callers.
    /// </remarks>
    public static LegioImageLimits Default => new();

    /// <summary>
    /// Largest accepted stored width in pixels. Default 16,384.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not positive.</exception>
    public int MaxWidth
    {
        get => _maxWidth;
        set => _maxWidth = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>
    /// Largest accepted stored height in pixels. Default 16,384.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not positive.</exception>
    public int MaxHeight
    {
        get => _maxHeight;
        set => _maxHeight = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>
    /// Largest accepted pixel count (width x height). Default 134,217,728.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not positive.</exception>
    public long MaxPixels
    {
        get => _maxPixels;
        set => _maxPixels = value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>
    /// Largest accepted pixel count in megapixels (convenience for <see cref="MaxPixels"/>).
    /// </summary>
    public double MaxMegapixels
    {
        get => MaxPixels / 1_000_000.0;
        set => MaxPixels = value > 0
            ? (long)Math.Floor(value * 1_000_000)
            : throw new ArgumentOutOfRangeException(nameof(value));
    }

    /// <summary>
    /// Throws when a stored image size exceeds these limits.
    /// </summary>
    /// <param name="width">Stored width in pixels.</param>
    /// <param name="height">Stored height in pixels.</param>
    /// <exception cref="InvalidOperationException">Thrown when the size is not positive or exceeds a limit.</exception>
    public void Validate(int width, int height)
    {
        if (width <= 0 || height <= 0)
            throw new InvalidOperationException($"Invalid image dimensions: {width}x{height}");

        if (width > MaxWidth || height > MaxHeight)
            throw new InvalidOperationException(
                $"Image dimensions {width}x{height} exceed the limit of {MaxWidth}x{MaxHeight}.");

        if ((long)width * height > MaxPixels)
            throw new InvalidOperationException(
                $"Image has {(long)width * height} pixels, more than the limit of {MaxPixels}.");
    }

    internal void Validate(SKCodec codec) => Validate(codec.Info.Width, codec.Info.Height);
}
