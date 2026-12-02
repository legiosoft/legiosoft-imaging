using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia.Core;
using SkiaSharp;

namespace LegioSoft.Imaging.Skia.Operations;

/// <summary>
/// Provides image filter operations using GPU-accelerated rendering.
/// </summary>
/// <remarks>
/// All filter operations use SKPaint with SKColorFilter for hardware acceleration,
/// making them significantly faster than CPU-based pixel-by-pixel operations.
/// </remarks>
internal static class ImageFilters
{
    /// <summary>
    /// Converts an image to grayscale.
    /// </summary>
    /// <param name="source">Source bitmap. Caller is responsible for disposal.</param>
    /// <returns>New grayscale bitmap. Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when source is null.</exception>
    /// <remarks>
    /// Uses weighted RGB luminance formula for perceptually correct gray scaling.
    /// </remarks>
    public static SKBitmap ApplyGrayscale(SKBitmap source)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        var grayscaleBitmap = BitmapFactory.Allocate(source.Info);

        using var canvas = new SKCanvas(grayscaleBitmap);
        using var paint = new SKPaint();

        paint.ColorFilter = SKColorFilter.CreateColorMatrix(new float[]
        {
            0.299f, 0.587f, 0.114f, 0, 0,
            0.299f, 0.587f, 0.114f, 0, 0,
            0.299f, 0.587f, 0.114f, 0, 0,
            0, 0, 0, 1, 0
        });

        canvas.DrawBitmap(source, 0, 0, paint);
        canvas.Flush();

        return grayscaleBitmap;
    }

    /// <summary>
    /// Applies sepia toning to an image.
    /// </summary>
    /// <param name="source">Source bitmap. Caller is responsible for disposal.</param>
    /// <returns>New sepia-toned bitmap. Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when source is null.</exception>
    public static SKBitmap ApplySepia(SKBitmap source)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        var sepiaBitmap = BitmapFactory.Allocate(source.Info);

        using var canvas = new SKCanvas(sepiaBitmap);
        using var paint = new SKPaint();

        paint.ColorFilter = SKColorFilter.CreateColorMatrix([
            0.393f, 0.769f, 0.189f, 0, 0,
            0.349f, 0.686f, 0.168f, 0, 0,
            0.272f, 0.534f, 0.131f, 0, 0,
            0, 0, 0, 1, 0
        ]);

        canvas.DrawBitmap(source, 0, 0, paint);
        canvas.Flush();

        return sepiaBitmap;
    }

    /// <summary>
    /// Smallest accepted blur sigma.
    /// </summary>
    internal const float MinBlurSigma = 0.1f;

    /// <summary>
    /// Largest accepted blur sigma.
    /// </summary>
    internal const float MaxBlurSigma = 250f;

    /// <summary>
    /// Smallest sigma (in pixels of the reduced image) the fast path blurs with. Sigmas of at least twice
    /// this value reduce the image by floor(sigma / this value) first.
    /// </summary>
    private const float FastBlurTargetSigma = 8f;

    /// <summary>
    /// The fast path never reduces either side below this many pixels.
    /// </summary>
    private const int FastBlurMinimumSize = 8;

    /// <summary>
    /// Applies Gaussian blur to an image.
    /// </summary>
    /// <param name="source">Source bitmap. Caller is responsible for disposal.</param>
    /// <param name="radius">Blur strength in pixels, used as the Gaussian sigma. Range 1-100.</param>
    /// <returns>New blurred bitmap. Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when source is null.</exception>
    /// <exception cref="ArgumentException">Thrown when radius is outside of valid range.</exception>
    public static SKBitmap ApplyBlur(SKBitmap source, int radius = 5)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        if (radius is <= 0 or > 100)
            throw new ArgumentException("Blur radius must be between 1 and 100", nameof(radius));

        return ApplyBlur(source, (float)radius);
    }

    /// <summary>
    /// Applies Gaussian blur to an image.
    /// </summary>
    /// <param name="source">Source bitmap. Caller is responsible for disposal.</param>
    /// <param name="sigma">Gaussian standard deviation in pixels. Range 0.1-250.</param>
    /// <returns>New blurred bitmap. Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when source is null.</exception>
    /// <exception cref="ArgumentException">Thrown when sigma is outside of valid range.</exception>
    /// <remarks>
    /// Edges are clamped (the border pixels are repeated), so the edges do not fade to transparent or dark.
    /// Sigmas of 16 and above take a fast path: the image is reduced by about sigma / 8, blurred with
    /// sigma / factor and enlarged again bilinearly (the reduced image is already smooth). A Gaussian that
    /// wide has no detail the reduced image could lose, so the result matches a full-resolution blur to
    /// within a few levels (mean difference below 1 level for sigma 42) at a fraction of the cost.
    /// </remarks>
    public static SKBitmap ApplyBlur(SKBitmap source, float sigma)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        if (float.IsNaN(sigma) || sigma < MinBlurSigma || sigma > MaxBlurSigma)
            throw new ArgumentException(
                $"Blur sigma must be between {MinBlurSigma} and {MaxBlurSigma}", nameof(sigma));

        var factor = GetReducedBlurFactor(sigma, source.Width, source.Height);
        return factor >= 2
            ? ApplyReducedBlur(source, sigma, factor)
            : ApplyDirectBlur(source, sigma);
    }

    /// <summary>
    /// Reduction factor of the fast path for this sigma and image size; below 2 means a direct blur.
    /// </summary>
    internal static int GetReducedBlurFactor(float sigma, int width, int height)
    {
        var factor = (int)Math.Floor(sigma / FastBlurTargetSigma);
        return Math.Min(factor, Math.Min(width, height) / FastBlurMinimumSize);
    }

    /// <summary>
    /// Full-resolution Gaussian blur with clamped edges (no fast path).
    /// </summary>
    internal static SKBitmap ApplyDirectBlur(SKBitmap source, float sigma)
    {
        var blurBitmap = BitmapFactory.Allocate(source.Info);
        try
        {
            using var canvas = new SKCanvas(blurBitmap);
            using var paint = new SKPaint();
            using var filter = SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp);
            using var image = BitmapFactory.WrapAsImage(source);

            paint.ImageFilter = filter;
            canvas.DrawImage(image, 0, 0, paint);
            canvas.Flush();
        }
        catch
        {
            blurBitmap.Dispose();
            throw;
        }

        return blurBitmap;
    }

    private static SKBitmap ApplyReducedBlur(SKBitmap source, float sigma, int factor)
    {
        var smallWidth = Math.Max(1, (int)Math.Ceiling((double)source.Width / factor));
        var smallHeight = Math.Max(1, (int)Math.Ceiling((double)source.Height / factor));

        // A Gaussian this wide has no detail the reduced image could lose; the box reduction and bilinear
        // enlargement add well under 1% to the effective sigma, so no correction is needed.
        var smallSigma = sigma / factor;

        using var small = ImageResizer.ResizeBitmap(source, smallWidth, smallHeight, LegioResizeQuality.High);
        using var blurredSmall = ApplyDirectBlur(small, smallSigma);
        return ImageResizer.ResizeBitmap(blurredSmall, source.Width, source.Height,
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
    }

    /// <summary>
    /// Sharpens an image by enhancing edges.
    /// </summary>
    /// <param name="source">Source bitmap. Caller is responsible for disposal.</param>
    /// <param name="amount">Sharpening intensity. Range 0-100, default 50.</param>
    /// <returns>New sharpened bitmap. Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when source is null.</exception>
    /// <exception cref="ArgumentException">Thrown when amount is outside of valid range.</exception>
    /// <remarks>
    /// Uses hardware-accelerated 3x3 convolution matrix for fast sharpening.
    /// </remarks>
    public static SKBitmap ApplySharpen(SKBitmap source, int amount = 50)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        if (amount is < 0 or > 100)
            throw new ArgumentException("Sharpen amount must be between 0 and 100", nameof(amount));

        var factor = amount / 100f;
        var centerValue = 1 + 4 * factor;
        var edgeValue = -factor;

        var sharpenedBitmap = BitmapFactory.Allocate(source.Info);

        using var canvas = new SKCanvas(sharpenedBitmap);
        using var paint = new SKPaint();
        using var filter = SKImageFilter.CreateMatrixConvolution(
            new SKSizeI(3, 3),
            [
                0, edgeValue, 0,
                edgeValue, centerValue, edgeValue,
                0, edgeValue, 0
            ],
            1, 0, new SKPointI(1, 1), SKShaderTileMode.Clamp, true);

        paint.ImageFilter = filter;
        canvas.DrawBitmap(source, 0, 0, paint);
        canvas.Flush();

        return sharpenedBitmap;
    }
}