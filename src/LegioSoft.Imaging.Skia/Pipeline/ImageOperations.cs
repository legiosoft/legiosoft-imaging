using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia.Operations;
using SkiaSharp;

namespace LegioSoft.Imaging.Skia.Pipeline;

/// <summary>
/// State shared by the operations of one builder run.
/// </summary>
internal sealed class ProcessingContext
{
    public ProcessingContext(SKEncodedOrigin encodedOrigin)
    {
        EncodedOrigin = encodedOrigin;
    }

    /// <summary>
    /// EXIF origin of the loaded image.
    /// </summary>
    public SKEncodedOrigin EncodedOrigin { get; }
}

/// <summary>
/// One step of a <see cref="LegioImageBuilder"/> chain.
/// </summary>
/// <remarks>
/// Operations are objects (rather than opaque delegates) so the builder can look at the start of the chain
/// and decode the image at a reduced size when the first resize makes it much smaller.
/// </remarks>
internal abstract class ImageOperation
{
    /// <summary>
    /// Runs the operation.
    /// </summary>
    /// <param name="source">Input bitmap. The builder disposes it afterwards unless it is returned.</param>
    /// <param name="context">State of the current run.</param>
    /// <returns>The result; may be <paramref name="source"/> itself when nothing changes.</returns>
    public abstract SKBitmap Apply(SKBitmap source, ProcessingContext context);
}

/// <summary>
/// Wraps a bitmap-to-bitmap function (filters, color adjustments, user callbacks).
/// </summary>
internal sealed class DelegateOperation : ImageOperation
{
    private readonly Func<SKBitmap, SKBitmap> _operation;

    public DelegateOperation(Func<SKBitmap, SKBitmap> operation)
    {
        _operation = operation ?? throw new ArgumentNullException(nameof(operation));
    }

    public override SKBitmap Apply(SKBitmap source, ProcessingContext context) =>
        _operation(source) ?? throw new InvalidOperationException("The image operation returned no bitmap.");
}

/// <summary>
/// Lossless rotate/flip, or the EXIF orientation of the loaded image (auto-orient).
/// Commutes with scaling, so it can run after a reduced-size decode.
/// </summary>
internal sealed class OrientOperation : ImageOperation
{
    private readonly SKEncodedOrigin? _origin;

    private OrientOperation(SKEncodedOrigin? origin)
    {
        _origin = origin;
    }

    /// <summary>
    /// Applies the EXIF orientation read from the image.
    /// </summary>
    public static OrientOperation FromExif() => new(null);

    /// <summary>
    /// Applies a fixed rotation/mirror.
    /// </summary>
    public static OrientOperation Fixed(SKEncodedOrigin origin) => new(origin);

    public SKEncodedOrigin GetOrigin(ProcessingContext context) => _origin ?? context.EncodedOrigin;

    public override SKBitmap Apply(SKBitmap source, ProcessingContext context)
    {
        var origin = GetOrigin(context);
        return origin is SKEncodedOrigin.TopLeft or 0
            ? source
            : ImageOrientation.Apply(source, origin);
    }
}

/// <summary>
/// Cuts a rectangle out of the image.
/// </summary>
internal sealed class CropOperation : ImageOperation
{
    public CropOperation(int x, int y, int width, int height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public int X { get; }

    public int Y { get; }

    public int Width { get; }

    public int Height { get; }

    public override SKBitmap Apply(SKBitmap source, ProcessingContext context) =>
        ImageCropper.CropBitmap(source, X, Y, Width, Height);
}

/// <summary>
/// Any resize (Fit, Fill, Stretch, Pad, to width/height, scale factor). The target geometry is computed from
/// the input size, so the builder can plan it on the full-size image and run it on a reduced decode.
/// </summary>
internal sealed class ResizeOperation : ImageOperation
{
    private readonly Func<int, int, ResizePlan> _planner;

    public ResizeOperation(Func<int, int, ResizePlan> planner, LegioResizeQuality quality)
    {
        _planner = planner ?? throw new ArgumentNullException(nameof(planner));
        Quality = quality;
    }

    public LegioResizeQuality Quality { get; }

    public ResizePlan CreatePlan(int sourceWidth, int sourceHeight) => _planner(sourceWidth, sourceHeight);

    public override SKBitmap Apply(SKBitmap source, ProcessingContext context)
    {
        var plan = CreatePlan(source.Width, source.Height);
        return plan.IsIdentity(source.Width, source.Height)
            ? source
            : ImageResizer.Resample(source, plan, Quality);
    }
}
