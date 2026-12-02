namespace LegioSoft.Imaging.Core.Enums;

/// <summary>
/// Quality levels for image resizing operations.
/// </summary>
public enum LegioResizeQuality
{
    /// <summary>
    /// Single bilinear pass. Fastest; aliases on strong reductions.
    /// </summary>
    Low,

    /// <summary>
    /// Bilinear with mipmaps (trilinear). Fast, little aliasing, slightly soft.
    /// </summary>
    Medium,

    /// <summary>
    /// Default. Reductions of more than 2x are first halved with an exact 2:1 box filter, then the last step
    /// (at most 2x) uses a Mitchell cubic (Catmull-Rom when enlarging). Sharp, with little aliasing; very fine
    /// patterns can still alias slightly in the last step.
    /// </summary>
    High,

    /// <summary>
    /// Currently identical to <see cref="High"/>.
    /// </summary>
    Maximum
}
