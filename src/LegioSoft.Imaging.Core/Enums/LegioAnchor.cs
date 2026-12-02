namespace LegioSoft.Imaging.Core.Enums;

/// <summary>
/// Position of the image inside the target box for <see cref="LegioScaleMode.Fill"/> (which part is kept
/// when cropping) and <see cref="LegioScaleMode.Pad"/> (where the image is placed on the canvas).
/// </summary>
public enum LegioAnchor
{
    /// <summary>
    /// Centered horizontally and vertically.
    /// </summary>
    Center,

    /// <summary>
    /// Centered horizontally, aligned to the top edge.
    /// </summary>
    Top,

    /// <summary>
    /// Centered horizontally, aligned to the bottom edge.
    /// </summary>
    Bottom,

    /// <summary>
    /// Centered vertically, aligned to the left edge.
    /// </summary>
    Left,

    /// <summary>
    /// Centered vertically, aligned to the right edge.
    /// </summary>
    Right,

    /// <summary>
    /// Aligned to the top-left corner.
    /// </summary>
    TopLeft,

    /// <summary>
    /// Aligned to the top-right corner.
    /// </summary>
    TopRight,

    /// <summary>
    /// Aligned to the bottom-left corner.
    /// </summary>
    BottomLeft,

    /// <summary>
    /// Aligned to the bottom-right corner.
    /// </summary>
    BottomRight
}
