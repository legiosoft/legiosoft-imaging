namespace LegioSoft.Imaging.Core.Enums;

/// <summary>
/// Scaling modes for image resizing.
/// </summary>
public enum LegioScaleMode
{
    /// <summary>
    /// Scales the image to fit within the specified dimensions while maintaining aspect ratio.
    /// The result is at most width x height and usually smaller on one side; nothing is cropped or padded.
    /// Smaller images are scaled up unless upscaling is disabled.
    /// </summary>
    Fit,

    /// <summary>
    /// Scales the image to cover the specified dimensions while maintaining aspect ratio, then crops the
    /// overflow (centered by default) so the result is exactly width x height.
    /// </summary>
    Fill,

    /// <summary>
    /// Stretches the image to exactly match the specified dimensions, ignoring aspect ratio.
    /// </summary>
    Stretch,

    /// <summary>
    /// Fits the image within the specified dimensions while maintaining aspect ratio, then places it
    /// (centered by default) on a width x height canvas filled with a background color ("contain").
    /// </summary>
    Pad
}
