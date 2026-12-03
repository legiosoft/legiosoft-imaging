using LegioSoft.Imaging.Core.Classes;
using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia.Core;
using SkiaSharp;

namespace LegioSoft.Imaging.Skia.Operations;

/// <summary>
/// Provides image resizing functionality.
/// </summary>
/// <remarks>
/// Sampling per <see cref="LegioResizeQuality"/>: Low = bilinear, Medium = bilinear with mipmaps,
/// High/Maximum = exact 2:1 box reductions while the remaining reduction is above 2x, then one Mitchell
/// cubic pass (Catmull-Rom when enlarging). Cubic filters do not prefilter, so the halving steps are what keep
/// strong reductions from aliasing; the last step (at most 2x) can still alias fine patterns slightly.
/// </remarks>
internal static class ImageResizer
{
    /// <summary>
    /// Creates the resize plan for a scale mode.
    /// </summary>
    /// <param name="sourceWidth">Width of the image being resized.</param>
    /// <param name="sourceHeight">Height of the image being resized.</param>
    /// <param name="width">Target (Fill/Stretch/Pad) or maximum (Fit) width.</param>
    /// <param name="height">Target (Fill/Stretch/Pad) or maximum (Fit) height.</param>
    /// <param name="mode">Scale mode.</param>
    /// <param name="anchor">Kept region for Fill, image position for Pad.</param>
    /// <param name="background">Canvas color for Pad. Defaults to transparent.</param>
    /// <param name="allowUpscale">Whether Fit and Pad may enlarge images smaller than the box.</param>
    /// <exception cref="ArgumentException">Thrown when a dimension is not positive.</exception>
    public static ResizePlan CreatePlan(int sourceWidth, int sourceHeight, int width, int height,
        LegioScaleMode mode, LegioAnchor anchor = LegioAnchor.Center, SKColor? background = null,
        bool allowUpscale = true)
    {
        if (sourceWidth <= 0 || sourceHeight <= 0)
            throw new ArgumentException("Source width and height must be positive", nameof(sourceWidth));

        if (width <= 0 || height <= 0)
            throw new ArgumentException("Width and height must be positive", nameof(width));

        switch (mode)
        {
            case LegioScaleMode.Fit:
            {
                var (fitWidth, fitHeight) =
                    CalculateFitDimensions(sourceWidth, sourceHeight, width, height, allowUpscale);
                return ResizePlan.Stretch(sourceWidth, sourceHeight, fitWidth, fitHeight);
            }

            case LegioScaleMode.Fill:
            {
                var ratio = Math.Max((double)width / sourceWidth, (double)height / sourceHeight);
                var cropWidth = Math.Min(sourceWidth, width / ratio);
                var cropHeight = Math.Min(sourceHeight, height / ratio);
                var (anchorX, anchorY) = GetAnchorFactors(anchor);
                var left = (sourceWidth - cropWidth) * anchorX;
                var top = (sourceHeight - cropHeight) * anchorY;
                var sourceRect = new SKRect((float)left, (float)top, (float)(left + cropWidth),
                    (float)(top + cropHeight));
                return new ResizePlan(width, height, sourceRect, SKRect.Create(width, height),
                    SKColors.Transparent);
            }

            case LegioScaleMode.Pad:
            {
                var (fitWidth, fitHeight) =
                    CalculateFitDimensions(sourceWidth, sourceHeight, width, height, allowUpscale);
                var (anchorX, anchorY) = GetAnchorFactors(anchor);
                var left = (int)Math.Round((width - fitWidth) * anchorX);
                var top = (int)Math.Round((height - fitHeight) * anchorY);
                return new ResizePlan(width, height, SKRect.Create(sourceWidth, sourceHeight),
                    SKRect.Create(left, top, fitWidth, fitHeight), background ?? SKColors.Transparent);
            }

            case LegioScaleMode.Stretch:
                return ResizePlan.Stretch(sourceWidth, sourceHeight, width, height);

            default:
                throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown scale mode");
        }
    }

    /// <summary>
    /// Calculates dimensions to fit within bounds while maintaining aspect ratio.
    /// </summary>
    /// <remarks>
    /// Like ImageSharp's ResizeMode.Max, images smaller than the box are enlarged unless
    /// <paramref name="allowUpscale"/> is false.
    /// </remarks>
    internal static (int width, int height) CalculateFitDimensions(int sourceWidth, int sourceHeight, int maxWidth,
        int maxHeight, bool allowUpscale = true)
    {
        var ratio = Math.Min((double)maxWidth / sourceWidth, (double)maxHeight / sourceHeight);
        if (!allowUpscale && ratio >= 1)
            return (sourceWidth, sourceHeight);

        return (
            Math.Clamp((int)Math.Round(sourceWidth * ratio), 1, maxWidth),
            Math.Clamp((int)Math.Round(sourceHeight * ratio), 1, maxHeight));
    }

    /// <summary>
    /// Resizes an image from byte array and saves it.
    /// </summary>
    /// <param name="imageData">Image data to process.</param>
    /// <param name="width">Target width in pixels.</param>
    /// <param name="height">Target height in pixels.</param>
    /// <param name="mode">How to handle aspect ratio. Defaults to Fit.</param>
    /// <param name="quality">Resize quality level. Defaults to High.</param>
    /// <returns>Resized image data in the original format.</returns>
    public static byte[] Resize(byte[] imageData, int width, int height, LegioScaleMode mode = LegioScaleMode.Fit,
        LegioResizeQuality quality = LegioResizeQuality.High)
    {
        using var bitmap = ImageLoader.LoadBitmap(imageData);
        using var resized = ResizeBitmap(bitmap, width, height, mode, quality);
        var format = FormatDetector.DetectFormat(imageData);
        return ImageSaver.SaveBitmap(resized, format, 90);
    }

    /// <summary>
    /// Resizes a bitmap with a scale mode.
    /// </summary>
    /// <param name="source">Source bitmap. Caller is responsible for disposal.</param>
    /// <param name="width">Target (Fill/Stretch/Pad) or maximum (Fit) width.</param>
    /// <param name="height">Target (Fill/Stretch/Pad) or maximum (Fit) height.</param>
    /// <param name="mode">Scale mode.</param>
    /// <param name="quality">Resize quality level.</param>
    /// <returns>New resized bitmap. Caller is responsible for disposal.</returns>
    public static SKBitmap ResizeBitmap(SKBitmap source, int width, int height, LegioScaleMode mode,
        LegioResizeQuality quality = LegioResizeQuality.High)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        return Resample(source, CreatePlan(source.Width, source.Height, width, height, mode), quality);
    }

    /// <summary>
    /// Resizes a bitmap to the specified dimensions (stretching).
    /// </summary>
    /// <param name="source">Source bitmap to resize. Caller is responsible for disposal.</param>
    /// <param name="width">Target width in pixels.</param>
    /// <param name="height">Target height in pixels.</param>
    /// <param name="quality">Resize quality level. Defaults to High.</param>
    /// <returns>New resized bitmap. Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when source is null.</exception>
    /// <exception cref="ArgumentException">Thrown when width or height is not positive.</exception>
    public static SKBitmap ResizeBitmap(SKBitmap source, int width, int height,
        LegioResizeQuality quality = LegioResizeQuality.High)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        if (width <= 0 || height <= 0)
            throw new ArgumentException("Width and height must be positive", nameof(width));

        return Resample(source, ResizePlan.Stretch(source.Width, source.Height, width, height), quality);
    }

    /// <summary>
    /// Executes a resize plan.
    /// </summary>
    /// <param name="source">Source bitmap. Caller is responsible for disposal.</param>
    /// <param name="plan">What to draw where.</param>
    /// <param name="quality">Resize quality level.</param>
    /// <param name="clampTo">Optional region of the source that must not be sampled outside of (a preceding
    /// crop). Without it, filter taps may read up to 2 pixels around the source rectangle, as resizing the
    /// whole image and cropping afterwards would.</param>
    /// <returns>New bitmap of the plan's canvas size, in the source's color space. Caller is responsible for disposal.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the output would exceed the size limits or cannot be allocated.</exception>
    public static SKBitmap Resample(SKBitmap source, ResizePlan plan, LegioResizeQuality quality,
        SKRectI? clampTo = null)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        if (plan.CanvasWidth <= 0 || plan.CanvasHeight <= 0)
            throw new ArgumentException("Width and height must be positive", nameof(plan));

        var info = source.Info.WithSize(plan.CanvasWidth, plan.CanvasHeight);
        if (!plan.CoversCanvas && plan.Background.Alpha < 255)
            info = info.WithAlphaType(SKAlphaType.Premul);

        BitmapFactory.EnsureWithinLimits(info);

        var owned = new List<SKBitmap>();
        try
        {
            var current = source;
            var sourceRect = plan.SourceRect;
            var imageBounds = SKRectI.Create(current.Width, current.Height);

            // Only touch the pixels that are drawn: exactly the crop when there is one (sampling then clamps at
            // the crop edge), otherwise the source rectangle plus a margin for the filter taps.
            SKRectI bounds;
            if (clampTo is { } clamp)
            {
                bounds = SKRectI.Intersect(clamp, imageBounds);
            }
            else
            {
                bounds = new SKRectI(
                    Math.Max(0, (int)Math.Floor(sourceRect.Left) - 2),
                    Math.Max(0, (int)Math.Floor(sourceRect.Top) - 2),
                    Math.Min(current.Width, (int)Math.Ceiling(sourceRect.Right) + 2),
                    Math.Min(current.Height, (int)Math.Ceiling(sourceRect.Bottom) + 2));
            }

            if (bounds.Width <= 0 || bounds.Height <= 0)
                throw new ArgumentException("Resize region is outside the image", nameof(plan));

            // Keep the fractional source rectangle as planned. It only gets clamped to the bounds where it pokes
            // out (rounding noise, or a source rectangle that really extends past the image); a rectangle inside
            // the bounds is never trimmed, so sub-pixel crop edges stay where they are.
            sourceRect = new SKRect(
                Math.Max(sourceRect.Left, bounds.Left),
                Math.Max(sourceRect.Top, bounds.Top),
                Math.Min(sourceRect.Right, bounds.Right),
                Math.Min(sourceRect.Bottom, bounds.Bottom));
            if (sourceRect.Width <= 0 || sourceRect.Height <= 0)
                throw new ArgumentException("Resize region is outside the image", nameof(plan));

            if (bounds != imageBounds)
            {
                var subset = new SKBitmap();
                owned.Add(subset);
                if (!current.ExtractSubset(subset, bounds))
                    throw new InvalidOperationException("Failed to extract the resize region");

                sourceRect.Offset(-bounds.Left, -bounds.Top);
                current = subset;
            }

            if (quality is LegioResizeQuality.High or LegioResizeQuality.Maximum)
            {
                while (true)
                {
                    var halveX = plan.DestRect.Width / sourceRect.Width < 0.5f && current.Width > 1;
                    var halveY = plan.DestRect.Height / sourceRect.Height < 0.5f && current.Height > 1;
                    if (!halveX && !halveY)
                        break;

                    var half = HalveExact(current, halveX, halveY);
                    owned.Add(half);
                    sourceRect = new SKRect(
                        halveX ? sourceRect.Left / 2 : sourceRect.Left,
                        halveY ? sourceRect.Top / 2 : sourceRect.Top,
                        halveX ? sourceRect.Right / 2 : sourceRect.Right,
                        halveY ? sourceRect.Bottom / 2 : sourceRect.Bottom);
                    current = half;
                }
            }

            var result = BitmapFactory.Allocate(info);
            try
            {
                using var canvas = new SKCanvas(result);
                if (!plan.CoversCanvas || plan.Background.Alpha != 0)
                    canvas.Clear(plan.Background);

                using var image = BitmapFactory.WrapAsImage(current);
                var enlarging = plan.DestRect.Width > sourceRect.Width || plan.DestRect.Height > sourceRect.Height;
                canvas.DrawImage(image, sourceRect, plan.DestRect, GetSampling(quality, enlarging));
                canvas.Flush();
            }
            catch
            {
                result.Dispose();
                throw;
            }

            return result;
        }
        finally
        {
            foreach (var bitmap in owned)
                bitmap.Dispose();
        }
    }

    /// <summary>
    /// Exact 2:1 box reduction: every output pixel is the average of a 2x2 (or 2x1 / 1x2) block, blocks start
    /// at the top-left corner, and a trailing odd row/column is averaged with itself (clamped). Output pixel
    /// i covers source [2i, 2i + 2), so source coordinates map to output coordinates by exactly 0.5.
    /// </summary>
    internal static SKBitmap HalveExact(SKBitmap source, bool halveX, bool halveY)
    {
        var width = halveX ? (source.Width + 1) / 2 : source.Width;
        var height = halveY ? (source.Height + 1) / 2 : source.Height;
        var result = BitmapFactory.Allocate(source.Info.WithSize(width, height));
        try
        {
            using var canvas = new SKCanvas(result);
            using var image = BitmapFactory.WrapAsImage(source);

            // Output pixel centre (i + 0.5) maps to source 2i + 1, exactly between pixels 2i and 2i + 1, so
            // bilinear sampling averages them with equal weights; Clamp repeats the last odd column/row.
            using var shader = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp,
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None),
                SKMatrix.CreateScale(halveX ? 0.5f : 1f, halveY ? 0.5f : 1f));
            using var paint = new SKPaint();
            paint.Shader = shader;
            paint.BlendMode = SKBlendMode.Src;
            canvas.DrawRect(0, 0, width, height, paint);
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
    /// Resamples the whole bitmap with explicit sampling options (single pass, no halving).
    /// </summary>
    internal static SKBitmap ResizeBitmap(SKBitmap source, int width, int height, SKSamplingOptions sampling)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));

        var result = BitmapFactory.Allocate(source.Info.WithSize(width, height));
        try
        {
            using var canvas = new SKCanvas(result);
            using var image = BitmapFactory.WrapAsImage(source);
            canvas.DrawImage(image, SKRect.Create(source.Width, source.Height), SKRect.Create(width, height),
                sampling);
            canvas.Flush();
        }
        catch
        {
            result.Dispose();
            throw;
        }

        return result;
    }

    private static SKSamplingOptions GetSampling(LegioResizeQuality quality, bool enlarging) => quality switch
    {
        LegioResizeQuality.Low => new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None),
        LegioResizeQuality.Medium => new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear),
        _ => new SKSamplingOptions(enlarging ? SKCubicResampler.CatmullRom : SKCubicResampler.Mitchell)
    };

    private static (double X, double Y) GetAnchorFactors(LegioAnchor anchor) => anchor switch
    {
        LegioAnchor.Top => (0.5, 0),
        LegioAnchor.Bottom => (0.5, 1),
        LegioAnchor.Left => (0, 0.5),
        LegioAnchor.Right => (1, 0.5),
        LegioAnchor.TopLeft => (0, 0),
        LegioAnchor.TopRight => (1, 0),
        LegioAnchor.BottomLeft => (0, 1),
        LegioAnchor.BottomRight => (1, 1),
        _ => (0.5, 0.5)
    };
}
