using SkiaSharp;

namespace LegioSoft.Imaging.Skia.Operations;

/// <summary>
/// Describes a resize as "draw <see cref="SourceRect"/> of the source into <see cref="DestRect"/> of a
/// <see cref="CanvasWidth"/> x <see cref="CanvasHeight"/> canvas". Fit, Fill (cover + crop), Stretch and
/// Pad (contain) are all expressed this way, so a crop and a resize run as a single resampling pass.
/// </summary>
internal readonly struct ResizePlan
{
    public ResizePlan(int canvasWidth, int canvasHeight, SKRect sourceRect, SKRect destRect, SKColor background)
    {
        CanvasWidth = canvasWidth;
        CanvasHeight = canvasHeight;
        SourceRect = sourceRect;
        DestRect = destRect;
        Background = background;
    }

    /// <summary>
    /// Width of the resulting bitmap.
    /// </summary>
    public int CanvasWidth { get; }

    /// <summary>
    /// Height of the resulting bitmap.
    /// </summary>
    public int CanvasHeight { get; }

    /// <summary>
    /// Region of the source bitmap to draw, in source pixel coordinates.
    /// </summary>
    public SKRect SourceRect { get; }

    /// <summary>
    /// Where the source region lands on the canvas.
    /// </summary>
    public SKRect DestRect { get; }

    /// <summary>
    /// Color of the canvas beneath the image (Pad only).
    /// </summary>
    public SKColor Background { get; }

    /// <summary>
    /// Whether the drawn region covers the whole canvas (no padding).
    /// </summary>
    public bool CoversCanvas => DestRect.Left <= 0 && DestRect.Top <= 0 &&
                                DestRect.Right >= CanvasWidth && DestRect.Bottom >= CanvasHeight;

    /// <summary>
    /// Largest destination-to-source scale over both axes. Below 1 means both axes are reduced, and a source
    /// decoded at this scale (or more) still has at least as many pixels as the output.
    /// </summary>
    public double MaxScale => Math.Max(DestRect.Width / SourceRect.Width, DestRect.Height / SourceRect.Height);

    /// <summary>
    /// Creates a plan that draws the whole source into the whole canvas.
    /// </summary>
    public static ResizePlan Stretch(int sourceWidth, int sourceHeight, int width, int height) =>
        new(width, height, SKRect.Create(sourceWidth, sourceHeight), SKRect.Create(width, height),
            SKColors.Transparent);

    /// <summary>
    /// Whether executing the plan on a bitmap of this size would return the same pixels.
    /// </summary>
    public bool IsIdentity(int sourceWidth, int sourceHeight) =>
        Background.Alpha == 0 && CanvasWidth == sourceWidth && CanvasHeight == sourceHeight &&
        SourceRect == SKRect.Create(sourceWidth, sourceHeight) &&
        DestRect == SKRect.Create(sourceWidth, sourceHeight);

    /// <summary>
    /// Moves the source region (used when a crop precedes the resize).
    /// </summary>
    public ResizePlan OffsetSource(float dx, float dy)
    {
        var source = SourceRect;
        source.Offset(dx, dy);
        return new ResizePlan(CanvasWidth, CanvasHeight, source, DestRect, Background);
    }

    /// <summary>
    /// Scales the source region (used when the source was decoded at a reduced size).
    /// </summary>
    public ResizePlan ScaleSource(float scaleX, float scaleY) =>
        new(CanvasWidth, CanvasHeight,
            new SKRect(SourceRect.Left * scaleX, SourceRect.Top * scaleY, SourceRect.Right * scaleX,
                SourceRect.Bottom * scaleY),
            DestRect, Background);
}
