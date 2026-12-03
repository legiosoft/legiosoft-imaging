using SkiaSharp;

namespace LegioSoft.Imaging.Skia.Core;

/// <summary>
/// Loads and decodes images with automatic validation and resource protection.
/// </summary>
/// <remarks>
/// ImageLoader creates SKBitmap instances that wrap unmanaged memory.
/// Always dispose returned bitmaps or use them within a using statement.
/// 
/// Consider using ImageMetadataReader.GetInfo() if you only need 
/// image dimensions without loading full pixel data.
/// </remarks>
internal static class ImageLoader
{
    /// <summary>
    /// Maximum allowed image width (16,384 pixels = 16K).
    /// </summary>
    private const int MaxImageWidth = 16384;

    /// <summary>
    /// Maximum allowed image height (16,384 pixels = 16K).
    /// </summary>
    private const int MaxImageHeight = 16384;

    /// <summary>
    /// Maximum allowed memory per image (512 MB).
    /// </summary>
    private const long MaxImageMemoryBytes = 512 * 1024 * 1024;

    /// <summary>
    /// Allowed image file extensions (case-insensitive).
    /// </summary>
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg",
        ".jpeg",
        ".png",
        ".webp"
    };

    /// <summary>
    /// Approved base directories from which images can be loaded.
    /// Configure according to your security policy.
    /// </summary>
    private static readonly string[] ApprovedDirectories =
    [
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "images"),
        Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets")
    ];

    /// <summary>
    /// Loads an image from byte array with full validation.
    /// </summary>
    /// <param name="imageData">Image data to decode.</param>
    /// <returns>Decoded SKBitmap (sRGB, 32-bit). Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentException">Thrown when imageData is null or empty.</exception>
    /// <exception cref="InvalidOperationException">Thrown when image format is not supported or dimensions exceed limits.</exception>
    /// <exception cref="OutOfMemoryException">Thrown when image would require excessive memory.</exception>
    public static SKBitmap LoadBitmap(byte[] imageData)
    {
        using var codec = CreateCodec(imageData);
        ValidateJpegBeforeDecode(codec, imageData);
        return Decode(codec);
    }

    /// <summary>
    /// Creates a codec over an in-memory image without decoding any pixels.
    /// </summary>
    /// <param name="imageData">Encoded image data.</param>
    /// <returns>A codec that owns a copy of the data. Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentException">Thrown when imageData is null or empty.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the image header cannot be read.</exception>
    internal static SKCodec CreateCodec(byte[] imageData)
    {
        if (imageData == null || imageData.Length == 0)
            throw new ArgumentException("Image data cannot be null or empty", nameof(imageData));

        using var data = SKData.CreateCopy(imageData);
        return SKCodec.Create(data) ?? throw UnreadableImage();
    }

    internal static SKCodec CreateCodec(Stream stream) =>
        SKCodec.Create(new SKManagedStream(stream, disposeManagedStream: false)) ?? throw UnreadableImage();

    private static InvalidOperationException UnreadableImage() =>
        new("Unable to decode image data. Unsupported format or corrupted file.");

    internal static void ValidateJpegBeforeDecode(SKCodec codec, ReadOnlySpan<byte> imageData)
    {
        if (codec.EncodedFormat != SKEncodedImageFormat.Jpeg)
            return;

        ValidateImageDimensions(codec.Info);
        JpegIntegrity.Validate(imageData);
    }

    /// <summary>
    /// Loads an image from a stream.
    /// </summary>
    /// <param name="stream">Readable stream containing image data.</param>
    /// <returns>Decoded SKBitmap (sRGB, 32-bit). Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when stream is null.</exception>
    /// <exception cref="ArgumentException">Thrown when stream is not readable.</exception>
    /// <exception cref="InvalidOperationException">Thrown when image format is not supported or dimensions exceed limits.</exception>
    /// <exception cref="OutOfMemoryException">Thrown when image would require excessive memory.</exception>
    public static SKBitmap LoadBitmap(Stream stream)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));

        if (!stream.CanRead)
            throw new ArgumentException("Stream must be readable", nameof(stream));

        long originalPosition = 0;
        var canSeek = false;

        if (stream.CanSeek)
        {
            try
            {
                originalPosition = stream.Position;
                stream.Seek(0, SeekOrigin.Begin);
                canSeek = true;
            }
            catch (IOException)
            {
                canSeek = false;
            }
        }

        try
        {
            if (canSeek)
                return DecodeSeekableStream(stream);

            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            buffer.Position = 0;
            return DecodeSeekableStream(buffer);
        }
        finally
        {
            if (canSeek && stream.CanSeek)
            {
                try
                {
                    stream.Seek(originalPosition, SeekOrigin.Begin);
                }
                catch (IOException)
                {
                    // Best-effort cleanup: if restoring stream position fails, 
                    // the stream may be left at an unexpected position, but 
                    // we cannot safely propagate this exception from a finally block.
                }
            }
        }
    }

    private static SKBitmap DecodeSeekableStream(Stream stream)
    {
        using var codec = CreateCodec(stream);
        if (codec.EncodedFormat == SKEncodedImageFormat.Jpeg)
        {
            ValidateImageDimensions(codec.Info);

            if (stream is MemoryStream memory && memory.TryGetBuffer(out var bytes))
            {
                JpegIntegrity.Validate(bytes.AsSpan());
            }
            else
            {
                // Keep Skia's read position while inspecting the encoded JPEG.
                var codecPosition = stream.Position;
                stream.Position = 0;
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                stream.Position = codecPosition;
                JpegIntegrity.Validate(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
            }
        }

        return Decode(codec);
    }

    /// <summary>
    /// Decodes the codec's image into a 32-bit premultiplied (or opaque) sRGB bitmap.
    /// </summary>
    /// <param name="codec">Codec to decode from.</param>
    /// <param name="size">Optional decode size. Must be a size returned by <see cref="SKCodec.GetScaledDimensions"/>;
    /// defaults to the full image size.</param>
    /// <returns>Decoded bitmap. Caller is responsible for disposal.</returns>
    /// <remarks>
    /// Embedded ICC profiles (Display P3, Adobe RGB, ...) are honored: Skia converts the pixels to sRGB while
    /// decoding, so wide-gamut photos keep their colors. Untagged images are treated as sRGB.
    /// EXIF orientation is not applied here.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Thrown when dimensions exceed limits or decoding fails.</exception>
    /// <exception cref="OutOfMemoryException">Thrown when image would require excessive memory.</exception>
    internal static SKBitmap Decode(SKCodec codec, SKSizeI? size = null)
    {
        if (codec == null)
            throw new ArgumentNullException(nameof(codec));

        ValidateImageDimensions(codec.Info);

        var dimensions = size ?? codec.Info.Size;
        var alphaType = codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul;
        var info = new SKImageInfo(dimensions.Width, dimensions.Height, SKImageInfo.PlatformColorType, alphaType,
            SKColorSpace.CreateSrgb());

        var bitmap = BitmapFactory.Allocate(info);

        try
        {
            var result = codec.GetPixels(info, bitmap.GetPixels());

            if (result != SKCodecResult.Success)
                throw new ImageDecodeException(result);
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }

        return bitmap;
    }

    /// <summary>
    /// Decodes at a reduced size, falling back to a full-size decode only when the codec cannot produce that
    /// size (InvalidScale, InvalidConversion, InvalidParameters, Unimplemented). Incomplete or corrupt data is
    /// never retried and throws.
    /// </summary>
    /// <param name="codec">Codec to decode from.</param>
    /// <param name="size">Reduced size from <see cref="ChooseScaledSize"/>.</param>
    /// <param name="reduced">Whether the reduced decode succeeded.</param>
    /// <returns>Decoded bitmap. Caller is responsible for disposal.</returns>
    internal static SKBitmap DecodeReducedOrFull(SKCodec codec, SKSizeI size, out bool reduced)
    {
        try
        {
            var bitmap = Decode(codec, size);
            reduced = true;
            return bitmap;
        }
        catch (ImageDecodeException ex) when (ex.Result is SKCodecResult.InvalidScale
                                                    or SKCodecResult.InvalidConversion
                                                    or SKCodecResult.InvalidParameters
                                                    or SKCodecResult.Unimplemented)
        {
            // The codec cannot produce this size; any other failure (incomplete or corrupt data) is rethrown
            // so a broken file is never masked by the fallback.
            reduced = false;
            return Decode(codec);
        }
    }

    /// <summary>
    /// Gets how image content maps onto a reduced decode: reduced coordinate = full coordinate x scale.
    /// </summary>
    /// <remarks>
    /// JPEG scales by exactly n/8 while the reduced size is rounded up (the last pixel is partial), so the
    /// scale is not reduced size / full size. Other codecs resample to the requested size exactly.
    /// </remarks>
    internal static (float X, float Y) GetContentScale(SKCodec codec, SKSizeI size)
    {
        var full = codec.Info.Size;
        if (codec.EncodedFormat == SKEncodedImageFormat.Jpeg)
        {
            // Several numerators can give the same size for tiny images; Skia uses the largest, so match it.
            for (var numerator = 8; numerator >= 1; numerator--)
            {
                if (CeilDiv(full.Width * (long)numerator, 8) == size.Width &&
                    CeilDiv(full.Height * (long)numerator, 8) == size.Height)
                {
                    return (numerator / 8f, numerator / 8f);
                }
            }
        }

        return ((float)size.Width / full.Width, (float)size.Height / full.Height);
    }

    private static long CeilDiv(long value, long divisor) => (value + divisor - 1) / divisor;

    /// <summary>
    /// Picks the smallest size the codec can decode to directly (JPEG: n/8 scaling, WebP: any scale) that is
    /// still at least <paramref name="minimumScale"/> of the full size on both axes.
    /// </summary>
    /// <param name="codec">Codec to query.</param>
    /// <param name="minimumScale">Smallest acceptable scale (0-1) relative to the full size.</param>
    /// <returns>The decode size, or null when the codec cannot decode smaller than full size.</returns>
    internal static SKSizeI? ChooseScaledSize(SKCodec codec, double minimumScale)
    {
        if (codec == null)
            throw new ArgumentNullException(nameof(codec));

        var full = codec.Info.Size;
        if (minimumScale >= 1 || full.Width <= 0 || full.Height <= 0)
            return null;

        const double tolerance = 1e-6;
        for (var numerator = 1; numerator < 8; numerator++)
        {
            var scale = numerator / 8f;
            if (scale + tolerance < minimumScale)
                continue;

            var scaled = codec.GetScaledDimensions(scale);
            if (scaled.Width <= 0 || scaled.Height <= 0 || scaled == full)
                continue;

            if ((double)scaled.Width / full.Width + tolerance >= minimumScale &&
                (double)scaled.Height / full.Height + tolerance >= minimumScale)
            {
                return scaled;
            }
        }

        return null;
    }

    /// <summary>
    /// Loads an image from a file path.
    /// </summary>
    /// <param name="filePath">Path to the image file.</param>
    /// <returns>Decoded SKBitmap. Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentException">Thrown when filePath is null, empty, or uses invalid format.</exception>
    /// <exception cref="FileNotFoundException">Thrown when file does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">Thrown when file is outside approved directories or is a symbolic link.</exception>
    /// <exception cref="InvalidOperationException">Thrown when image format is not supported or dimensions exceed limits.</exception>
    /// <exception cref="OutOfMemoryException">Thrown when image would require excessive memory.</exception>
    public static SKBitmap LoadBitmap(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException(
                "File path cannot be null or empty", nameof(filePath));

        var extension = Path.GetExtension(filePath);
        if (!AllowedExtensions.Contains(extension))
            throw new ArgumentException(
                $"File format '{extension}' is not supported. " +
                $"Allowed formats: {string.Join(", ", AllowedExtensions)}",
                nameof(filePath));

        FileStream fileStream;
        try
        {
            fileStream = File.OpenRead(filePath);
        }
        catch (UnauthorizedAccessException)
        {
            throw new UnauthorizedAccessException(
                $"Access denied: Cannot read image file at '{filePath}'");
        }
        catch (FileNotFoundException)
        {
            throw new FileNotFoundException(
                $"File not found: {filePath}", filePath);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException(
                $"Error opening image file: {ex.Message}", ex);
        }

        try
        {
            ImageSecurity.ValidateOpenedFile(fileStream, filePath, ApprovedDirectories, AllowedExtensions);
            return LoadBitmap(fileStream);
        }
        finally
        {
            fileStream.Dispose();
        }
    }

    /// <summary>
    /// Validates image dimensions and memory requirements.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when dimensions exceed limits.</exception>
    private static void ValidateImageDimensions(SKImageInfo info)
    {
        if (info.Width <= 0 || info.Height <= 0)
            throw new InvalidOperationException(
                $"Invalid image dimensions: {info.Width}x{info.Height}");

        if (info.Width > MaxImageWidth || info.Height > MaxImageHeight)
            throw new InvalidOperationException(
                $"Image dimensions {info.Width}x{info.Height} exceed maximum " +
                $"allowed size of {MaxImageWidth}x{MaxImageHeight}.");

        long estimatedBytes;
        try
        {
            estimatedBytes = checked((long)info.Width * info.Height * 4);
        }
        catch (OverflowException)
        {
            throw new InvalidOperationException(
                $"Image dimensions {info.Width}x{info.Height} would cause integer overflow");
        }

        if (estimatedBytes > MaxImageMemoryBytes)
            throw new InvalidOperationException(
                $"Image would require approximately {FormatBytes(estimatedBytes)}, " +
                $"which exceeds the maximum allowed memory of {FormatBytes(MaxImageMemoryBytes)}.");
    }

    /// <summary>
    /// Formats byte count to human-readable size (KB, MB, GB).
    /// </summary>
    private static string FormatBytes(long bytes)
    {
        const long KB = 1024;
        const long MB = KB * 1024;
        const long GB = MB * 1024;

        return bytes switch
        {
            >= GB => $"{(double)bytes / GB:F2} GB",
            >= MB => $"{(double)bytes / MB:F2} MB",
            >= KB => $"{(double)bytes / KB:F2} KB",
            _ => $"{bytes} bytes"
        };
    }
}

/// <summary>
/// Thrown when the codec does not decode an image completely (any result other than
/// <see cref="SKCodecResult.Success"/>, including incomplete input).
/// </summary>
internal sealed class ImageDecodeException : InvalidOperationException
{
    public ImageDecodeException(SKCodecResult result)
        : base($"The image is incomplete or corrupted: the codec returned {result}.")
    {
        Result = result;
    }

    public SKCodecResult Result { get; }
}
