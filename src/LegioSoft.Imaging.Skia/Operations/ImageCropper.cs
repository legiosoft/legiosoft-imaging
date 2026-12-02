using LegioSoft.Imaging.Core.Classes;
using LegioSoft.Imaging.Skia.Core;
using SkiaSharp;

namespace LegioSoft.Imaging.Skia.Operations;

/// <summary>
/// Provides image cropping functionality.
/// </summary>
internal static class ImageCropper
{
    /// <summary>
    /// Crops an image from byte array and saves it.
    /// </summary>
    /// <param name="imageData">Image data to process.</param>
    /// <param name="x">X coordinate of crop origin (top-left corner).</param>
    /// <param name="y">Y coordinate of crop origin (top-left corner).</param>
    /// <param name="width">Width of the crop area in pixels.</param>
    /// <param name="height">Height of the crop area in pixels.</param>
    /// <returns>Cropped image data in original format.</returns>
    public static byte[] Crop(byte[] imageData, int x, int y, int width, int height)
    {
        using var bitmap = ImageLoader.LoadBitmap(imageData);
        using var cropped = CropBitmap(bitmap, x, y, width, height);
        var format = FormatDetector.DetectFormat(imageData);
        return ImageSaver.SaveBitmap(cropped, format);
    }

    /// <summary>
    /// Crops a bitmap to a specified rectangle.
    /// </summary>
    /// <param name="source">Source bitmap to crop. Caller is responsible for disposal.</param>
    /// <param name="x">X coordinate of crop origin (top-left corner).</param>
    /// <param name="y">Y coordinate of crop origin (top-left corner).</param>
    /// <param name="width">Width of the crop area in pixels.</param>
    /// <param name="height">Height of the crop area in pixels.</param>
    /// <returns>New cropped bitmap. Caller is responsible for disposal.</returns>
    /// <exception cref="ArgumentNullException">Thrown when source is null.</exception>
    /// <exception cref="ArgumentException">Thrown when crop parameters are invalid.</exception>
    /// <exception cref="ArgumentException">Thrown when crop area extends beyond image bounds.</exception>
    public static SKBitmap CropBitmap(SKBitmap source, int x, int y, int width, int height)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));

        ValidateCrop(source.Width, source.Height, x, y, width, height);

        using var subset = new SKBitmap();
        if (!source.ExtractSubset(subset, SKRectI.Create(x, y, width, height)))
            throw new InvalidOperationException("Failed to extract the crop area");

        var cropped = BitmapFactory.Allocate(source.Info.WithSize(width, height));
        try
        {
            using var subsetPixels = subset.PeekPixels()
                                     ?? throw new InvalidOperationException("Failed to read the crop area");
            if (!subsetPixels.ReadPixels(cropped.Info, cropped.GetPixels(), cropped.RowBytes))
                throw new InvalidOperationException("Failed to copy the crop area");
        }
        catch
        {
            cropped.Dispose();
            throw;
        }

        return cropped;
    }

    /// <summary>
    /// Validates a crop rectangle against the image size.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when crop parameters are invalid or outside the image.</exception>
    public static void ValidateCrop(int sourceWidth, int sourceHeight, int x, int y, int width, int height)
    {
        if (x < 0 || y < 0 || width <= 0 || height <= 0)
            throw new ArgumentException("Invalid crop parameters");

        if (x >= sourceWidth || y >= sourceHeight)
            throw new ArgumentException("Crop origin is outside image bounds");
        if (width > sourceWidth - x || height > sourceHeight - y)
            throw new ArgumentException("Crop area extends beyond image bounds");
    }
}
