using LegioSoft.Imaging.Core.Enums;

namespace LegioSoft.Imaging.Core.Classes;

/// <summary>
/// Contains metadata information about an image.
/// </summary>
public class LegioImageInfo
{
    /// <summary>
    /// Stored image width in pixels (before any EXIF orientation is applied).
    /// </summary>
    public int Width { get; set; }

    /// <summary>
    /// Stored image height in pixels (before any EXIF orientation is applied).
    /// </summary>
    public int Height { get; set; }

    /// <summary>
    /// Image format.
    /// </summary>
    public LegioImageFormat Format { get; set; }

    /// <summary>
    /// Whether the image has an alpha channel (transparency).
    /// </summary>
    public bool HasAlpha { get; set; }

    /// <summary>
    /// Size of the image data in bytes.
    /// </summary>
    public int ByteSize { get; set; }

    /// <summary>
    /// EXIF orientation of the stored pixels. <see cref="LegioImageOrientation.TopLeft"/> when the image has
    /// no orientation tag.
    /// </summary>
    public LegioImageOrientation Orientation { get; set; } = LegioImageOrientation.TopLeft;

    /// <summary>
    /// Whether applying <see cref="Orientation"/> swaps width and height (EXIF values 5-8).
    /// </summary>
    public bool OrientationSwapsDimensions => Orientation is LegioImageOrientation.LeftTop
        or LegioImageOrientation.RightTop
        or LegioImageOrientation.RightBottom
        or LegioImageOrientation.LeftBottom;

    /// <summary>
    /// Width in pixels once the EXIF orientation is applied (what a viewer shows).
    /// </summary>
    public int UprightWidth => OrientationSwapsDimensions ? Height : Width;

    /// <summary>
    /// Height in pixels once the EXIF orientation is applied (what a viewer shows).
    /// </summary>
    public int UprightHeight => OrientationSwapsDimensions ? Width : Height;
}
