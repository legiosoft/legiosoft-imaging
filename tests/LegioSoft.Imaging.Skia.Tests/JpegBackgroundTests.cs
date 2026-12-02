using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia.Core;
using SkiaSharp;
using Xunit;

namespace LegioSoft.Imaging.Skia.Tests;

public class JpegBackgroundTests
{
    /// <summary>
    /// Left half transparent, right half opaque blue.
    /// </summary>
    private static byte[] HalfTransparentPng()
    {
        using var bitmap = new SKBitmap(new SKImageInfo(40, 20, SKImageInfo.PlatformColorType, SKAlphaType.Premul));
        bitmap.Erase(SKColors.Transparent);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint())
        {
            paint.Color = TestImages.Blue;
            canvas.DrawRect(20, 0, 20, 20, paint);
        }

        return TestImages.Encode(bitmap, SKEncodedImageFormat.Png);
    }

    [Fact]
    public void SaveAsJpeg_TransparentPixels_DefaultToWhite()
    {
        var jpeg = LegioImageBuilder.Load(HalfTransparentPng()).SaveAs(LegioImageFormat.Jpeg, 95);

        using var decoded = TestImages.Decode(jpeg);
        var transparentArea = decoded.GetPixel(5, 10);
        Assert.True(TestImages.Distance(transparentArea, SKColors.White) <= 9, transparentArea.ToString());
        Assert.True(TestImages.Distance(decoded.GetPixel(35, 10), TestImages.Blue) <= 15);
    }

    [Fact]
    public void Background_SetsJpegFlattenColor()
    {
        var jpeg = LegioImageBuilder.Load(HalfTransparentPng())
            .Background(SKColors.Red)
            .SaveAs(LegioImageFormat.Jpeg, 95);

        using var decoded = TestImages.Decode(jpeg);
        Assert.True(TestImages.Distance(decoded.GetPixel(5, 10), SKColors.Red) <= 15, decoded.GetPixel(5, 10).ToString());
    }

    [Theory]
    [InlineData(LegioImageFormat.Png)]
    [InlineData(LegioImageFormat.WebP)]
    public void Background_DoesNotAffectFormatsWithAlpha(LegioImageFormat format)
    {
        var output = LegioImageBuilder.Load(HalfTransparentPng())
            .Background(SKColors.Red)
            .SaveAs(format, 100);

        using var decoded = TestImages.Decode(output);
        Assert.Equal(0, decoded.GetPixel(5, 10).Alpha);
    }

    [Fact]
    public void ImageSaver_JpegFromBitmapWithAlpha_IsNotBlack()
    {
        using var bitmap = new SKBitmap(16, 16);
        bitmap.Erase(SKColors.Transparent);

        var jpeg = ImageSaver.SaveBitmap(bitmap, LegioImageFormat.Jpeg, 90);

        using var decoded = TestImages.Decode(jpeg);
        Assert.True(decoded.GetPixel(8, 8).Red > 245);
    }

    [Fact]
    public void Save_FileWithJpegExtension_FlattensOntoBackground()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"flatten-{Guid.NewGuid():N}.jpg");
        try
        {
            LegioImageBuilder.Load(HalfTransparentPng()).Background(SKColors.Lime).Save(path);

            using var decoded = TestImages.Decode(File.ReadAllBytes(path));
            Assert.True(TestImages.Distance(decoded.GetPixel(5, 10), SKColors.Lime) <= 15);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
