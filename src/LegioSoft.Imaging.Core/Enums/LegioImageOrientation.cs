namespace LegioSoft.Imaging.Core.Enums;

/// <summary>
/// EXIF orientation of the stored pixels. The numeric values are the EXIF Orientation tag values (1-8).
/// Each name describes where the first stored row and column end up when the image is shown upright
/// (for example <see cref="RightTop"/>: the first row is the right edge, the first column is the top edge).
/// </summary>
public enum LegioImageOrientation
{
    /// <summary>
    /// 1: Stored upright, no transformation needed.
    /// </summary>
    TopLeft = 1,

    /// <summary>
    /// 2: Mirrored horizontally.
    /// </summary>
    TopRight = 2,

    /// <summary>
    /// 3: Rotated 180 degrees.
    /// </summary>
    BottomRight = 3,

    /// <summary>
    /// 4: Mirrored vertically.
    /// </summary>
    BottomLeft = 4,

    /// <summary>
    /// 5: Transposed (mirrored horizontally, then rotated 270 degrees clockwise). Width and height swap.
    /// </summary>
    LeftTop = 5,

    /// <summary>
    /// 6: Needs a 90 degree clockwise rotation to be upright. Width and height swap.
    /// </summary>
    RightTop = 6,

    /// <summary>
    /// 7: Transversed (mirrored horizontally, then rotated 90 degrees clockwise). Width and height swap.
    /// </summary>
    RightBottom = 7,

    /// <summary>
    /// 8: Needs a 270 degree clockwise (90 counter-clockwise) rotation to be upright. Width and height swap.
    /// </summary>
    LeftBottom = 8
}
