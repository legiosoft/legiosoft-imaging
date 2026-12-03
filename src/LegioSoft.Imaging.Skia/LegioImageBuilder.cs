using LegioSoft.Imaging.Core.Classes;
using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia.Core;
using LegioSoft.Imaging.Skia.Operations;
using LegioSoft.Imaging.Skia.Pipeline;
using SkiaSharp;

namespace LegioSoft.Imaging.Skia;

/// <summary>
/// Fluent builder for image processing operations with automatic memory management.
/// </summary>
/// <remarks>
/// <para>
/// Operations are executed in exact order they're chained. For example,
/// .Rotate(90).Crop(10, 10, 100, 100) rotates the original image first,
/// then crops the rotated result. All intermediate bitmaps are automatically disposed
/// via swap-and-dispose pattern. Nothing is decoded until a terminal call
/// (<see cref="SaveAs"/>, <see cref="Save"/>, <see cref="SaveAsStream"/>, <see cref="ToBitmap"/>,
/// <see cref="ToImage"/>); each terminal call runs the whole chain again.
/// </para>
/// <para>
/// Decoding converts embedded ICC profiles such as Display P3 or Adobe RGB to sRGB. Encoded output is sRGB.
/// Custom <see cref="Apply"/> steps can supply another color space.
/// </para>
/// <para>
/// Performance: a leading <see cref="AutoOrient"/>/<see cref="Rotate"/>/<see cref="Flip"/>, <see cref="Crop"/>
/// and resize run as one step: JPEG and WebP images are decoded directly at a reduced size (never smaller than
/// the resize output) when any crop aligns with the reduced pixel grid. The crop and resize are one resampling
/// pass that clamps at the crop edge, and the rotation runs on the small result (or, without a resize, on the crop only).
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Resize and enhance photo
/// var result = LegioImageBuilder.Load("photo.jpg")
///     .Resize(1920, 1080, LegioScaleMode.Fit)
///     .Brightness(30)
///     .Contrast(20)
///     .Sharpen(60)
///     .Save("enhanced.jpg", quality: 90);
/// </code>
/// </example>
public class LegioImageBuilder
{
    private readonly byte[] _imageData;
    private readonly LegioImageFormat _format;
    private readonly List<ImageOperation> _operations;
    private readonly LegioImageLimits? _limits;
    private int _saveQuality = 90;
    private SKColor _background = ImageSaver.DefaultBackground;

    private LegioImageBuilder(byte[] imageData, LegioImageLimits? limits = null)
    {
        _imageData = imageData ?? throw new ArgumentNullException(nameof(imageData));
        _format = FormatDetector.DetectFormat(imageData);
        _operations = new List<ImageOperation>();
        _limits = limits;
    }

    /// <summary>
    /// Creates a builder from an image byte array.
    /// </summary>
    /// <param name="imageData">Image data in a supported format (PNG, JPEG, WebP).</param>
    /// <returns>A new builder instance configured with the image data.</returns>
    /// <exception cref="ArgumentNullException">Thrown when imageData is null.</exception>
    /// <exception cref="ArgumentException">Thrown when imageData is empty or too short to identify.</exception>
    /// <exception cref="NotSupportedException">Thrown when the data is not a recognized image format.</exception>
    /// <remarks>
    /// Nothing is decoded here. The library's own limits (16,384 x 16,384 pixels, 512 MB per bitmap) are
    /// enforced when the chain runs; use <see cref="Load(byte[], LegioImageLimits)"/> to reject large images
    /// up front.
    /// </remarks>
    public static LegioImageBuilder Load(byte[] imageData)
    {
        return new LegioImageBuilder(imageData);
    }

    /// <summary>
    /// Creates a builder from an image byte array and rejects images larger than the given limits, reading
    /// only the header.
    /// </summary>
    /// <param name="imageData">Image data in a supported format (PNG, JPEG, WebP).</param>
    /// <param name="limits">Maximum stored width, height and pixel count.</param>
    /// <returns>A new builder instance configured with the image data.</returns>
    /// <exception cref="ArgumentNullException">Thrown when imageData or limits is null.</exception>
    /// <exception cref="NotSupportedException">Thrown when the data is not a recognized image format.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the image cannot be read or exceeds the limits.</exception>
    public static LegioImageBuilder Load(byte[] imageData, LegioImageLimits limits)
    {
        if (limits == null)
            throw new ArgumentNullException(nameof(limits));

        var builder = new LegioImageBuilder(imageData, limits);
        using var stream = new MemoryStream(imageData, writable: false);
        using var codec = ImageLoader.CreateCodec(stream);
        limits.Validate(codec);
        return builder;
    }

    /// <summary>
    /// Creates a builder from a file path.
    /// </summary>
    /// <param name="filePath">Path to the image file.</param>
    /// <returns>A new builder instance loaded with the image file.</returns>
    /// <exception cref="FileNotFoundException">Thrown when file does not exist.</exception>
    public static LegioImageBuilder Load(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"File not found: {filePath}", filePath);
        return Load(File.ReadAllBytes(filePath));
    }

    /// <summary>
    /// Creates a builder from a file path and rejects images larger than the given limits.
    /// </summary>
    /// <param name="filePath">Path to the image file.</param>
    /// <param name="limits">Maximum stored width, height and pixel count.</param>
    /// <returns>A new builder instance loaded with the image file.</returns>
    /// <exception cref="FileNotFoundException">Thrown when file does not exist.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the image cannot be read or exceeds the limits.</exception>
    public static LegioImageBuilder Load(string filePath, LegioImageLimits limits)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"File not found: {filePath}", filePath);
        return Load(File.ReadAllBytes(filePath), limits);
    }

    /// <summary>
    /// Creates a builder from a stream.
    /// </summary>
    /// <param name="stream">A readable stream containing image data.</param>
    /// <returns>A new builder instance loaded with the stream data.</returns>
    /// <exception cref="ArgumentNullException">Thrown when stream is null.</exception>
    /// <remarks>
    /// The entire stream is read into memory. For large files or streams that
    /// cannot be reused, consider loading to byte array first.
    /// </remarks>
    public static LegioImageBuilder Load(Stream stream)
    {
        return Load(ReadAll(stream));
    }

    /// <summary>
    /// Creates a builder from a stream and rejects images larger than the given limits.
    /// </summary>
    /// <param name="stream">A readable stream containing image data (read into memory).</param>
    /// <param name="limits">Maximum stored width, height and pixel count.</param>
    /// <returns>A new builder instance loaded with the stream data.</returns>
    /// <exception cref="ArgumentNullException">Thrown when stream or limits is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the image cannot be read or exceeds the limits.</exception>
    public static LegioImageBuilder Load(Stream stream, LegioImageLimits limits)
    {
        return Load(ReadAll(stream), limits);
    }

    private static byte[] ReadAll(Stream stream)
    {
        if (stream == null) throw new ArgumentNullException(nameof(stream));
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Applies the EXIF orientation of the loaded image, so the pixels become upright.
    /// </summary>
    /// <returns>This builder for method chaining.</returns>
    /// <remarks>
    /// <para>
    /// Handles all eight EXIF orientations, including the mirrored ones (2, 4, 5, 7). Width and height swap
    /// for orientations 5-8. Images without an orientation tag (and PNGs) are left unchanged. The output never
    /// carries EXIF, so an oriented image displays the same everywhere.
    /// </para>
    /// <para>
    /// The orientation is applied at this position in the chain, so call it first: coordinates given to later
    /// operations (for example <see cref="Crop"/>) then refer to the upright image, as
    /// <see cref="LegioImageInfo.UprightWidth"/> and <see cref="LegioImageInfo.UprightHeight"/> report it.
    /// Without AutoOrient, images are processed as stored.
    /// </para>
    /// </remarks>
    public LegioImageBuilder AutoOrient()
    {
        _operations.Add(OrientOperation.FromExif());
        return this;
    }

    /// <summary>
    /// Adds a resize operation to the processing chain.
    /// </summary>
    /// <param name="width">Target width in pixels (maximum width for <see cref="LegioScaleMode.Fit"/>).</param>
    /// <param name="height">Target height in pixels (maximum height for <see cref="LegioScaleMode.Fit"/>).</param>
    /// <param name="mode">How to handle aspect ratio. Defaults to Fit.</param>
    /// <param name="quality">Resize quality level. Defaults to High.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when width or height is not positive.</exception>
    /// <remarks>
    /// <list type="bullet">
    /// <item><description>Fit: largest size within width x height keeping the aspect ratio (smaller images are enlarged).</description></item>
    /// <item><description>Fill: covers width x height keeping the aspect ratio and crops the overflow around the center; result is exactly width x height.</description></item>
    /// <item><description>Stretch: exactly width x height, aspect ratio ignored.</description></item>
    /// <item><description>Pad: Fit, then centered on a transparent width x height canvas (white once saved as JPEG; see <see cref="Background"/>).</description></item>
    /// </list>
    /// Use the overload with an anchor, or <see cref="Fit"/>, <see cref="Fill"/> and <see cref="Pad"/>, for
    /// more control. Use ResizeToWidth or ResizeToHeight to automatically maintain aspect ratio.
    /// </remarks>
    public LegioImageBuilder Resize(int width, int height, LegioScaleMode mode = LegioScaleMode.Fit,
        LegioResizeQuality quality = LegioResizeQuality.High)
    {
        return Resize(width, height, mode, quality, LegioAnchor.Center);
    }

    /// <summary>
    /// Adds a resize operation with full control over the scale mode options.
    /// </summary>
    /// <param name="width">Target width in pixels (maximum width for <see cref="LegioScaleMode.Fit"/>).</param>
    /// <param name="height">Target height in pixels (maximum height for <see cref="LegioScaleMode.Fit"/>).</param>
    /// <param name="mode">How to handle aspect ratio.</param>
    /// <param name="quality">Resize quality level.</param>
    /// <param name="anchor">Which part is kept for Fill; where the image is placed for Pad.</param>
    /// <param name="background">Canvas color for Pad. Defaults to transparent.</param>
    /// <param name="allowUpscale">Whether Fit and Pad may enlarge images smaller than the box. Defaults to
    /// true (like ImageSharp's ResizeMode.Max/Pad). Fill and Stretch always produce the exact size.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when width or height is not positive.</exception>
    public LegioImageBuilder Resize(int width, int height, LegioScaleMode mode, LegioResizeQuality quality,
        LegioAnchor anchor, SKColor? background = null, bool allowUpscale = true)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentException("Width and height must be positive", nameof(width));

        if (!Enum.IsDefined(typeof(LegioScaleMode), mode))
            throw new ArgumentException($"Unknown scale mode: {mode}", nameof(mode));

        _operations.Add(new ResizeOperation(
            (sourceWidth, sourceHeight) => ImageResizer.CreatePlan(sourceWidth, sourceHeight, width, height, mode,
                anchor, background, allowUpscale),
            quality));
        return this;
    }

    /// <summary>
    /// Scales the image to fit within maxWidth x maxHeight, keeping the aspect ratio.
    /// </summary>
    /// <param name="maxWidth">Maximum width in pixels.</param>
    /// <param name="maxHeight">Maximum height in pixels.</param>
    /// <param name="allowUpscale">Whether smaller images are enlarged to touch the box. Defaults to true
    /// (like ImageSharp's ResizeMode.Max); pass false to only ever shrink.</param>
    /// <param name="quality">Resize quality level. Defaults to High.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when maxWidth or maxHeight is not positive.</exception>
    public LegioImageBuilder Fit(int maxWidth, int maxHeight, bool allowUpscale = true,
        LegioResizeQuality quality = LegioResizeQuality.High)
    {
        return Resize(maxWidth, maxHeight, LegioScaleMode.Fit, quality, LegioAnchor.Center, null, allowUpscale);
    }

    /// <summary>
    /// Scales the image to cover width x height, keeping the aspect ratio, and crops the overflow
    /// ("cover"). The result is exactly width x height.
    /// </summary>
    /// <param name="width">Output width in pixels.</param>
    /// <param name="height">Output height in pixels.</param>
    /// <param name="anchor">Which part of the image is kept. Defaults to the center.</param>
    /// <param name="quality">Resize quality level. Defaults to High.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when width or height is not positive.</exception>
    public LegioImageBuilder Fill(int width, int height, LegioAnchor anchor = LegioAnchor.Center,
        LegioResizeQuality quality = LegioResizeQuality.High)
    {
        return Resize(width, height, LegioScaleMode.Fill, quality, anchor);
    }

    /// <summary>
    /// Fits the image within width x height, keeping the aspect ratio, and places it on a width x height
    /// canvas ("contain"). The result is exactly width x height.
    /// </summary>
    /// <param name="width">Output width in pixels.</param>
    /// <param name="height">Output height in pixels.</param>
    /// <param name="background">Canvas color. Defaults to transparent, which becomes the
    /// <see cref="Background"/> color (white by default) when saved as JPEG.</param>
    /// <param name="allowUpscale">Whether smaller images are enlarged to touch the canvas edges. Defaults to true.</param>
    /// <param name="quality">Resize quality level. Defaults to High.</param>
    /// <param name="anchor">Where the image is placed on the canvas. Defaults to the center.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when width or height is not positive.</exception>
    public LegioImageBuilder Pad(int width, int height, SKColor? background = null, bool allowUpscale = true,
        LegioResizeQuality quality = LegioResizeQuality.High, LegioAnchor anchor = LegioAnchor.Center)
    {
        return Resize(width, height, LegioScaleMode.Pad, quality, anchor, background, allowUpscale);
    }

    /// <summary>
    /// Resizes image to a specified width while maintaining aspect ratio.
    /// </summary>
    /// <param name="width">Target width in pixels.</param>
    /// <param name="quality">Resize quality level. Defaults to High.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when width is not positive.</exception>
    public LegioImageBuilder ResizeToWidth(int width, LegioResizeQuality quality = LegioResizeQuality.High)
    {
        if (width <= 0)
            throw new ArgumentException("Width must be positive", nameof(width));

        _operations.Add(new ResizeOperation(
            (sourceWidth, sourceHeight) =>
            {
                var ratio = (double)width / sourceWidth;
                var newHeight = Math.Max(1, (int)(sourceHeight * ratio));
                return ResizePlan.Stretch(sourceWidth, sourceHeight, width, newHeight);
            },
            quality));
        return this;
    }

    /// <summary>
    /// Resizes image to a specified height while maintaining aspect ratio.
    /// </summary>
    /// <param name="height">Target height in pixels.</param>
    /// <param name="quality">Resize quality level. Defaults to High.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when height is not positive.</exception>
    public LegioImageBuilder ResizeToHeight(int height, LegioResizeQuality quality = LegioResizeQuality.High)
    {
        if (height <= 0)
            throw new ArgumentException("Height must be positive", nameof(height));

        _operations.Add(new ResizeOperation(
            (sourceWidth, sourceHeight) =>
            {
                var ratio = (double)height / sourceHeight;
                var newWidth = Math.Max(1, (int)(sourceWidth * ratio));
                return ResizePlan.Stretch(sourceWidth, sourceHeight, newWidth, height);
            },
            quality));
        return this;
    }

    /// <summary>
    /// Scales image by a factor while maintaining aspect ratio.
    /// </summary>
    /// <param name="factor">Scale multiplier. 1.0 = original size, 0.5 = half size.</param>
    /// <param name="quality">Resize quality level. Defaults to High.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when factor is non-finite or non-positive.</exception>
    public LegioImageBuilder Scale(double factor, LegioResizeQuality quality = LegioResizeQuality.High)
    {
        if (!double.IsFinite(factor) || factor <= 0)
            throw new ArgumentException("Scale factor must be finite and positive", nameof(factor));

        _operations.Add(new ResizeOperation(
            (sourceWidth, sourceHeight) =>
            {
                var newWidth = (int)Math.Clamp(sourceWidth * factor, 1, int.MaxValue);
                var newHeight = (int)Math.Clamp(sourceHeight * factor, 1, int.MaxValue);
                return ResizePlan.Stretch(sourceWidth, sourceHeight, newWidth, newHeight);
            },
            quality));
        return this;
    }

    /// <summary>
    /// Adds a crop operation to the processing chain.
    /// </summary>
    /// <param name="x">X coordinate of the crop origin (top-left corner).</param>
    /// <param name="y">Y coordinate of the crop origin (top-left corner).</param>
    /// <param name="width">Width of the crop area in pixels.</param>
    /// <param name="height">Height of the crop area in pixels.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when width or height is not positive.</exception>
    public LegioImageBuilder Crop(int x, int y, int width, int height)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentException("Width and height must be positive", nameof(width));

        _operations.Add(new CropOperation(x, y, width, height));
        return this;
    }

    /// <summary>
    /// Adds a clockwise rotation to the processing chain.
    /// </summary>
    /// <param name="degrees">Rotation angle. Must be 0, 90, 180, or 270.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when degrees is not a valid rotation value.</exception>
    public LegioImageBuilder Rotate(int degrees)
    {
        if (degrees != 0 && degrees != 90 && degrees != 180 && degrees != 270)
            throw new ArgumentException("Rotation must be 0, 90, 180, or 270 degrees", nameof(degrees));

        if (degrees != 0)
        {
            _operations.Add(OrientOperation.Fixed(ImageOrientation.FromRotation(degrees)));
        }

        return this;
    }

    /// <summary>
    /// Adds a flip operation to the processing chain.
    /// </summary>
    /// <param name="horizontal">Mirror horizontally. Defaults to true.</param>
    /// <param name="vertical">Mirror vertically. Defaults to false.</param>
    /// <returns>This builder for method chaining.</returns>
    public LegioImageBuilder Flip(bool horizontal = true, bool vertical = false)
    {
        if (horizontal || vertical)
        {
            _operations.Add(OrientOperation.Fixed(ImageOrientation.FromFlip(horizontal, vertical)));
        }

        return this;
    }

    /// <summary>
    /// Converts an image to grayscale.
    /// </summary>
    /// <returns>This builder for method chaining.</returns>
    /// <remarks>
    /// Uses GPU-accelerated color matrix filtering for performance.
    /// </remarks>
    public LegioImageBuilder Grayscale()
    {
        _operations.Add(new DelegateOperation(ImageFilters.ApplyGrayscale));
        return this;
    }

    /// <summary>
    /// Applies sepia toning to an image.
    /// </summary>
    /// <returns>This builder for method chaining.</returns>
    /// <remarks>
    /// Uses GPU-accelerated color matrix filtering for performance.
    /// </remarks>
    public LegioImageBuilder Sepia()
    {
        _operations.Add(new DelegateOperation(ImageFilters.ApplySepia));
        return this;
    }

    /// <summary>
    /// Applies a Gaussian blur to an image.
    /// </summary>
    /// <param name="radius">Blur strength in pixels, used as the Gaussian sigma (same as
    /// <see cref="Blur(float)"/> with the same value). Range 1-100, default 5.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when radius is outside the valid range.</exception>
    /// <remarks>
    /// Edges are clamped, so they do not fade to transparent or dark. See <see cref="Blur(float)"/>.
    /// </remarks>
    public LegioImageBuilder Blur(int radius = 5)
    {
        if (radius is <= 0 or > 100)
            throw new ArgumentException("Blur radius must be between 1 and 100", nameof(radius));

        return Blur((float)radius);
    }

    /// <summary>
    /// Applies a Gaussian blur with the given standard deviation.
    /// </summary>
    /// <param name="sigma">Gaussian standard deviation in pixels. Range 0.1-250. The visible blur reaches
    /// about 3 x sigma; for example sigma 42 on a 1280 px image is a heavy privacy blur.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when sigma is outside the valid range.</exception>
    /// <remarks>
    /// Edges are clamped (border pixels repeat), so they do not fade to transparent or dark. Sigmas of 16 and
    /// above are computed on a reduced copy (by about sigma / 8) and enlarged again, which looks the same as
    /// a full-resolution blur (mean difference below one 8-bit level) but is several times cheaper.
    /// </remarks>
    public LegioImageBuilder Blur(float sigma)
    {
        if (float.IsNaN(sigma) || sigma < ImageFilters.MinBlurSigma || sigma > ImageFilters.MaxBlurSigma)
            throw new ArgumentException(
                $"Blur sigma must be between {ImageFilters.MinBlurSigma} and {ImageFilters.MaxBlurSigma}",
                nameof(sigma));

        _operations.Add(new DelegateOperation(source => ImageFilters.ApplyBlur(source, sigma)));
        return this;
    }

    /// <summary>
    /// Sharpens an image.
    /// </summary>
    /// <param name="amount">Sharpening intensity. Range 0-100, default 50.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when amount is outside the valid range.</exception>
    public LegioImageBuilder Sharpen(int amount = 50)
    {
        if (amount is < 0 or > 100)
            throw new ArgumentException("Sharpen amount must be between 0 and 100", nameof(amount));

        _operations.Add(new DelegateOperation(source => ImageFilters.ApplySharpen(source, amount)));
        return this;
    }

    /// <summary>
    /// Adjusts the image brightness.
    /// </summary>
    /// <param name="amount">Brightness adjustment. Range -255 to 255, default 0.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when amount is outside the valid range.</exception>
    /// <remarks>
    /// Positive values lighten the image, negative values darken it.
    /// Uses GPU-accelerated color matrix filtering for performance.
    /// </remarks>
    public LegioImageBuilder Brightness(int amount)
    {
        if (amount is < -255 or > 255)
            throw new ArgumentException("Brightness must be between -255 and 255", nameof(amount));

        _operations.Add(new DelegateOperation(source => ImageColorAdjustments.ApplyBrightness(source, amount)));
        return this;
    }

    /// <summary>
    /// Adjusts the image contrast.
    /// </summary>
    /// <param name="amount">Contrast adjustment. Range -100 to 100, default 0.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when amount is outside the valid range.</exception>
    /// <remarks>
    /// Positive values increase contrast, negative values decrease it.
    /// Uses GPU-accelerated color matrix filtering for performance.
    /// </remarks>
    public LegioImageBuilder Contrast(int amount)
    {
        if (amount is < -100 or > 100)
            throw new ArgumentException("Contrast must be between -100 and 100", nameof(amount));

        _operations.Add(new DelegateOperation(source => ImageColorAdjustments.ApplyContrast(source, amount)));
        return this;
    }

    /// <summary>
    /// Inverts all colors in the image.
    /// </summary>
    /// <returns>This builder for method chaining.</returns>
    /// <remarks>
    /// Creates a negative image effect (photographic negative).
    /// Uses GPU-accelerated color matrix filtering for performance.
    /// </remarks>
    public LegioImageBuilder Invert()
    {
        _operations.Add(new DelegateOperation(ImageColorAdjustments.ApplyInvert));
        return this;
    }

    /// <summary>
    /// Adds a custom operation that works directly on the SkiaSharp bitmap.
    /// </summary>
    /// <param name="operation">Function that receives the current bitmap and returns the result.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentNullException">Thrown when operation is null.</exception>
    /// <remarks>
    /// <para>
    /// Ownership: the builder owns the bitmap passed in and disposes it after the call, unless the function
    /// returns that same instance. The returned bitmap becomes owned by the builder. Do not keep references
    /// to either after the call, and never return null.
    /// </para>
    /// <para>
    /// The pipeline starts with a 32-bit sRGB bitmap (premultiplied or opaque). Later steps receive the bitmap
    /// returned by the callback. If it has another color space, encoding converts it to sRGB.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// builder.Apply(bitmap =>
    /// {
    ///     using var canvas = new SKCanvas(bitmap);
    ///     canvas.DrawRect(0, 0, 10, 10, paint);
    ///     return bitmap; // same instance: not disposed
    /// });
    /// </code>
    /// </example>
    public LegioImageBuilder Apply(Func<SKBitmap, SKBitmap> operation)
    {
        if (operation == null)
            throw new ArgumentNullException(nameof(operation));

        _operations.Add(new DelegateOperation(operation));
        return this;
    }

    /// <summary>
    /// Sets the color transparent pixels are flattened onto when saving to a format without alpha (JPEG).
    /// </summary>
    /// <param name="color">Background color. Its alpha is ignored. Defaults to white.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <remarks>
    /// Only JPEG output is affected; PNG and WebP keep transparency.
    /// </remarks>
    public LegioImageBuilder Background(SKColor color)
    {
        _background = color.WithAlpha(255);
        return this;
    }

    /// <summary>
    /// Sets the quality level for subsequent save operations.
    /// </summary>
    /// <param name="quality">Encoding quality. Range 0-100, default 90.</param>
    /// <returns>This builder for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when quality is outside of valid range.</exception>
    /// <remarks>
    /// Quality effects vary by format:
    /// - JPEG/WebP: Lower = smaller files with more artifacts
    /// - PNG/BMP/GIF: Always 100 (lossless), parameter ignored
    /// Recommended ranges: JPEG 70-85, WebP 80-90
    /// </remarks>
    public LegioImageBuilder Quality(int quality)
    {
        if (quality is < 0 or > 100)
            throw new ArgumentException("Quality must be between 0 and 100", nameof(quality));

        _saveQuality = quality;
        return this;
    }

    /// <summary>
    /// Executes all operations and saves the result as a byte array.
    /// </summary>
    /// <param name="format">Target image format.</param>
    /// <param name="quality">Encoding quality (0-100). Overrides builder default.</param>
    /// <returns>Encoded image data (sRGB, no metadata).</returns>
    /// <remarks>
    /// The final bitmap is automatically disposed after encoding. JPEG output of an image with transparency
    /// is flattened onto the <see cref="Background"/> color (white by default).
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when an operation's parameters do not fit the image (for
    /// example a crop outside it).</exception>
    /// <exception cref="InvalidOperationException">Thrown when the image cannot be decoded, exceeds the size
    /// limits (16,384 px per side, 512 MB per bitmap, or the <see cref="LegioImageLimits"/> passed to Load),
    /// a bitmap cannot be allocated, an <see cref="Apply"/> callback returns null, or encoding fails.</exception>
    /// <exception cref="NotSupportedException">Thrown when the format cannot be written (only PNG, JPEG and
    /// WebP can).</exception>
    public byte[] SaveAs(LegioImageFormat format, int? quality = null)
    {
        var finalQuality = quality ?? _saveQuality;
        using var result = ApplyOperations();
        return ImageSaver.SaveBitmap(result, format, finalQuality, _background);
    }

    /// <summary>
    /// Executes all operations and saves to a file.
    /// </summary>
    /// <param name="filePath">Output file path.</param>
    /// <param name="format">Target format. Defaults to the format of the file extension (.jpg/.jpeg, .png,
    /// .webp), or the original format when the extension is not recognized.</param>
    /// <param name="quality">Encoding quality (0-100). Overrides builder default.</param>
    /// <exception cref="NotSupportedException">Thrown when the target format cannot be written (only PNG, JPEG
    /// and WebP can); the file is not created.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the image cannot be decoded, processed or
    /// encoded; the file is not created.</exception>
    /// <remarks>
    /// The image is encoded in memory first and the file is written only on success.
    /// </remarks>
    public void Save(string filePath, LegioImageFormat? format = null, int? quality = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("File path cannot be null or empty", nameof(filePath));

        var targetFormat = format ?? ImageSaver.FormatFromExtension(filePath) ?? _format;

        // Encode completely before touching the file so processing or encoding failures preserve it.
        var data = SaveAs(targetFormat, quality);
        File.WriteAllBytes(filePath, data);
    }

    /// <summary>
    /// Executes all operations and returns an encoded stream.
    /// </summary>
    /// <param name="format">Target image format.</param>
    /// <param name="quality">Encoding quality (0-100). Overrides builder default.</param>
    /// <returns>A MemoryStream containing the encoded image data.</returns>
    /// <remarks>
    /// The caller is responsible for disposing the returned stream.
    /// </remarks>
    public Stream SaveAsStream(LegioImageFormat format, int? quality = null)
    {
        var data = SaveAs(format, quality);
        return new MemoryStream(data);
    }

    /// <summary>
    /// Executes all operations and returns the processed bitmap without encoding it.
    /// </summary>
    /// <returns>The processed bitmap. The caller owns it and must dispose it.</returns>
    /// <remarks>
    /// Use this to hand the result to other SkiaSharp code without a PNG round-trip. The result retains the
    /// processed bitmap's color type and color space, including any supplied by <see cref="Apply"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">Thrown when an operation's parameters do not fit the image (for
    /// example a crop outside it).</exception>
    /// <exception cref="InvalidOperationException">Thrown when the image cannot be decoded, exceeds the size
    /// limits (16,384 px per side, 512 MB per bitmap, or the <see cref="LegioImageLimits"/> passed to Load),
    /// a bitmap cannot be allocated, an <see cref="Apply"/> callback returns null, or encoding fails.</exception>
    public SKBitmap ToBitmap()
    {
        return ApplyOperations();
    }

    /// <summary>
    /// Executes all operations and returns the processed result as an immutable image without encoding it.
    /// </summary>
    /// <returns>A raster image in the processed bitmap's color space. The caller owns it and must dispose it.</returns>
    /// <exception cref="ArgumentException">Thrown when an operation's parameters do not fit the image (for
    /// example a crop outside it).</exception>
    /// <exception cref="InvalidOperationException">Thrown when the image cannot be decoded, exceeds the size
    /// limits (16,384 px per side, 512 MB per bitmap, or the <see cref="LegioImageLimits"/> passed to Load),
    /// a bitmap cannot be allocated, an <see cref="Apply"/> callback returns null, or encoding fails.</exception>
    public SKImage ToImage()
    {
        using var bitmap = ApplyOperations();
        bitmap.SetImmutable();
        return SKImage.FromBitmap(bitmap)
               ?? throw new InvalidOperationException("Failed to create an image from the processed bitmap.");
    }

    /// <summary>
    /// Gets image metadata without full decoding.
    /// </summary>
    /// <returns>Image information including dimensions, format, size and EXIF orientation.</returns>
    /// <remarks>
    /// Uses SKCodec for efficient header-only reading, avoiding full pixel decoding.
    /// Width and Height are the stored size; UprightWidth and UprightHeight apply the EXIF orientation.
    /// </remarks>
    public LegioImageInfo GetInfo()
    {
        return ImageMetadataReader.GetInfo(_imageData);
    }

    private SKBitmap ApplyOperations()
    {
        using var codec = ImageLoader.CreateCodec(_imageData);
        _limits?.Validate(codec);
        ImageLoader.ValidateJpegBeforeDecode(codec, _imageData);
        var context = new ProcessingContext(codec.EncodedOrigin);

        var currentBitmap = RunLeadingOperations(codec, context, out var firstPending);

        try
        {
            for (var i = firstPending; i < _operations.Count; i++)
            {
                var previousBitmap = currentBitmap;
                currentBitmap = _operations[i].Apply(previousBitmap, context);
                if (!ReferenceEquals(currentBitmap, previousBitmap))
                    previousBitmap.Dispose();
            }

            return currentBitmap;
        }
        catch
        {
            currentBitmap.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Decodes the image and runs a leading "[rotate/flip/auto-orient]* [crop] [resize]" prefix of the chain
    /// as one step:
    /// <list type="bullet">
    /// <item><description>The crop and resize are mapped back into the stored orientation, so only the needed
    /// region is resampled and the rotation runs on the small result.</description></item>
    /// <item><description>JPEG and WebP can be decoded at a reduced size that still covers the output when
    /// the crop aligns with the reduced pixel grid.</description></item>
    /// <item><description>A crop is extracted exactly, so resampling clamps at the crop edge instead of reading
    /// pixels outside it.</description></item>
    /// </list>
    /// </summary>
    /// <param name="codec">Codec of the loaded image.</param>
    /// <param name="context">State of the current run.</param>
    /// <param name="firstPending">Index of the first operation that still has to run.</param>
    private SKBitmap RunLeadingOperations(SKCodec codec, ProcessingContext context, out int firstPending)
    {
        firstPending = 0;

        // Orientation prefix and the full-resolution size after each step.
        var origins = new List<SKEncodedOrigin>();
        var sizes = new List<(int Width, int Height)> { (codec.Info.Width, codec.Info.Height) };
        while (origins.Count < _operations.Count && _operations[origins.Count] is OrientOperation orient)
        {
            var origin = orient.GetOrigin(context);
            origins.Add(origin);
            var (lastWidth, lastHeight) = sizes[sizes.Count - 1];
            sizes.Add(ImageOrientation.GetOrientedSize(origin, lastWidth, lastHeight));
        }

        var index = origins.Count;
        var crop = index < _operations.Count ? _operations[index] as CropOperation : null;
        if (crop != null)
            index++;
        var resize = index < _operations.Count ? _operations[index] as ResizeOperation : null;

        if (crop == null && resize == null)
            return ImageLoader.Decode(codec);

        var (width, height) = sizes[sizes.Count - 1];
        SKRectI? cropRect = null;
        if (crop != null)
        {
            ImageCropper.ValidateCrop(width, height, crop.X, crop.Y, crop.Width, crop.Height);
            cropRect = SKRectI.Create(crop.X, crop.Y, crop.Width, crop.Height);
        }

        // A resize that changes nothing (e.g. Scale(1.0), or Stretch to the crop size) is skipped.
        var regionWidth = crop?.Width ?? width;
        var regionHeight = crop?.Height ?? height;
        if (resize != null && resize.CreatePlan(regionWidth, regionHeight).IsIdentity(regionWidth, regionHeight))
        {
            index++;
            resize = null;
        }

        if (resize == null && cropRect == null)
        {
            firstPending = index;
            return Orient(ImageLoader.Decode(codec), origins);
        }

        if (resize == null)
        {
            // Orientation + crop: crop the stored pixels first, then orient only the crop.
            var storedCrop = ToStoredRect(cropRect!.Value, origins, sizes);
            using var full = ImageLoader.Decode(codec);
            var cropped = ImageCropper.CropBitmap(full, storedCrop.Left, storedCrop.Top, storedCrop.Width,
                storedCrop.Height);
            firstPending = index;
            return Orient(cropped, origins);
        }

        // Plan in upright full-resolution coordinates, then express it in stored coordinates.
        var plan = crop != null
            ? resize!.CreatePlan(crop.Width, crop.Height).OffsetSource(crop.X, crop.Y)
            : resize!.CreatePlan(width, height);
        var storedPlan = ToStoredPlan(plan, origins, sizes);
        var storedClamp = cropRect is { } rect ? ToStoredRect(rect, origins, sizes) : (SKRectI?)null;

        SKBitmap bitmap;
        var scaledSize = ImageLoader.ChooseScaledSize(codec, plan.MaxScale);
        var scale = scaledSize is { } candidate ? ImageLoader.GetContentScale(codec, candidate) : (X: 1f, Y: 1f);
        var scaledClamp = scaledSize.HasValue && storedClamp is { } clamp
            ? GetAlignedCrop(clamp, scale.X, scale.Y)
            : null;

        if (scaledSize is { } size && (storedClamp == null || scaledClamp.HasValue))
        {
            bitmap = ImageLoader.DecodeReducedOrFull(codec, size, out var reduced);
            if (reduced)
            {
                storedPlan = storedPlan.ScaleSource(scale.X, scale.Y);
                storedClamp = scaledClamp;
            }
        }
        else
        {
            bitmap = ImageLoader.Decode(codec);
        }

        SKBitmap resized;
        try
        {
            resized = ImageResizer.Resample(bitmap, storedPlan, resize.Quality, storedClamp);
        }
        finally
        {
            bitmap.Dispose();
        }

        firstPending = index + 1;
        return Orient(resized, origins);
    }

    /// <summary>
    /// Maps a rectangle in upright coordinates back to stored coordinates by undoing the orientations in
    /// reverse order.
    /// </summary>
    private static SKRectI ToStoredRect(SKRectI rect, List<SKEncodedOrigin> origins,
        List<(int Width, int Height)> sizes)
    {
        for (var i = origins.Count - 1; i >= 0; i--)
        {
            var (orientedWidth, orientedHeight) = sizes[i + 1];
            rect = ImageOrientation.MapRect(ImageOrientation.Inverse(origins[i]), rect, orientedWidth,
                orientedHeight);
        }

        return rect;
    }

    /// <summary>
    /// Expresses a resize plan made for the upright image in stored coordinates: the source rectangle is mapped
    /// with the image sizes, the canvas and destination with the output size.
    /// </summary>
    private static ResizePlan ToStoredPlan(ResizePlan plan, List<SKEncodedOrigin> origins,
        List<(int Width, int Height)> sizes)
    {
        var source = plan.SourceRect;
        var dest = plan.DestRect;
        var (canvasWidth, canvasHeight) = (plan.CanvasWidth, plan.CanvasHeight);
        for (var i = origins.Count - 1; i >= 0; i--)
        {
            var inverse = ImageOrientation.Inverse(origins[i]);
            var (orientedWidth, orientedHeight) = sizes[i + 1];
            source = ImageOrientation.MapRect(inverse, source, orientedWidth, orientedHeight);
            dest = ImageOrientation.MapRect(inverse, dest, canvasWidth, canvasHeight);
            (canvasWidth, canvasHeight) = ImageOrientation.GetOrientedSize(inverse, canvasWidth, canvasHeight);
        }

        return new ResizePlan(canvasWidth, canvasHeight, source, dest, plan.Background);
    }

    /// <summary>
    /// Maps a crop to a reduced decode when every edge lands on a whole-pixel boundary.
    /// </summary>
    private static SKRectI? GetAlignedCrop(SKRectI crop, float scaleX, float scaleY)
    {
        // A reduced pixel split by an edge can already contain color from outside the crop.
        var scaled = new SKRect(crop.Left * scaleX, crop.Top * scaleY, crop.Right * scaleX, crop.Bottom * scaleY);
        var aligned = SKRectI.Round(scaled);
        return scaled == (SKRect)aligned ? aligned : null;
    }

    private static SKBitmap Orient(SKBitmap bitmap, List<SKEncodedOrigin> origins)
    {
        foreach (var origin in origins)
        {
            if (origin is SKEncodedOrigin.TopLeft or 0)
                continue;

            var previous = bitmap;
            try
            {
                bitmap = ImageOrientation.Apply(previous, origin);
            }
            finally
            {
                previous.Dispose();
            }
        }

        return bitmap;
    }
}
