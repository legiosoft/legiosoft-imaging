using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia.Operations;
using SkiaSharp;
using Xunit;

namespace LegioSoft.Imaging.Skia.Tests;

public class BlurTests
{
    private static readonly SKColor Orange = new(230, 120, 30);

    private static byte[] Solid(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        bitmap.Erase(color);
        return TestImages.Encode(bitmap, SKEncodedImageFormat.Png);
    }

    [Theory]
    [InlineData(3f)]
    [InlineData(10f)]
    [InlineData(42f)]
    [InlineData(120f)]
    public void Blur_SolidImage_EdgesDoNotFade(float sigma)
    {
        using var result = LegioImageBuilder.Load(Solid(300, 200, Orange)).Blur(sigma).ToBitmap();

        foreach (var (x, y) in new[] { (0, 0), (299, 0), (0, 199), (299, 199), (150, 0), (0, 100) })
        {
            var pixel = result.GetPixel(x, y);
            Assert.Equal(255, pixel.Alpha);
            Assert.True(TestImages.Distance(pixel, Orange) <= 6, $"Pixel ({x},{y}) is {pixel} for sigma {sigma}");
        }
    }

    [Fact]
    public void Blur_SolidImage_JpegEdgesDoNotTurnDark()
    {
        var jpeg = LegioImageBuilder.Load(Solid(200, 200, Orange)).Blur(20).SaveAs(LegioImageFormat.Jpeg, 95);

        using var decoded = TestImages.Decode(jpeg);
        Assert.True(TestImages.Distance(decoded.GetPixel(0, 0), Orange) <= 12, decoded.GetPixel(0, 0).ToString());
    }

    [Fact]
    public void Blur_IntRadius_MatchesFloatSigma()
    {
        using var source = TestImages.CreateDetailed(200, 150);
        var data = TestImages.Encode(source, SKEncodedImageFormat.Png);

        var fromInt = LegioImageBuilder.Load(data).Blur(6).SaveAs(LegioImageFormat.Png);
        var fromFloat = LegioImageBuilder.Load(data).Blur(6f).SaveAs(LegioImageFormat.Png);

        Assert.Equal(fromFloat, fromInt);
    }

    [Fact]
    public void Blur_IntRadius_AcceptsWidenedRange()
    {
        var data = Solid(50, 50, Orange);

        var result = LegioImageBuilder.Load(data).Blur(100).SaveAs(LegioImageFormat.Png);

        Assert.NotEmpty(result);
        Assert.Throws<ArgumentException>(() => LegioImageBuilder.Load(data).Blur(101));
        Assert.Throws<ArgumentException>(() => LegioImageBuilder.Load(data).Blur(0));
    }

    [Theory]
    [InlineData(0.05f)]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(250.5f)]
    [InlineData(float.NaN)]
    public void Blur_Sigma_OutOfRange_Throws(float sigma)
    {
        var builder = LegioImageBuilder.Load(Solid(20, 20, Orange));

        Assert.Throws<ArgumentException>(() => builder.Blur(sigma));
    }

    [Theory]
    [InlineData(0.1f)]
    [InlineData(250f)]
    public void Blur_Sigma_RangeLimits_AreAccepted(float sigma)
    {
        using var result = LegioImageBuilder.Load(Solid(64, 64, Orange)).Blur(sigma).ToBitmap();

        Assert.Equal(64, result.Width);
    }

    [Theory]
    [InlineData(16f)]
    [InlineData(20f)]
    [InlineData(42f)]
    [InlineData(100f)]
    public void Blur_LargeSigmaFastPath_MatchesDirectBlur(float sigma)
    {
        using var source = TestImages.CreateDetailed(640, 480);
        Assert.True(ImageFilters.GetReducedBlurFactor(sigma, source.Width, source.Height) >= 2,
            $"sigma {sigma} should take the fast path");

        using var fast = ImageFilters.ApplyBlur(source, sigma);
        using var direct = ImageFilters.ApplyDirectBlur(source, sigma);

        var (mean, max) = TestImages.Compare(fast, direct);
        Assert.True(mean < 1.0, $"Mean difference {mean:F2} for sigma {sigma}");
        Assert.True(max <= 8, $"Max difference {max} for sigma {sigma}");
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(8f)]
    [InlineData(15.9f)]
    public void Blur_SmallSigma_UsesDirectBlur(float sigma)
    {
        Assert.True(ImageFilters.GetReducedBlurFactor(sigma, 640, 480) < 2);
    }

    [Fact]
    public void Blur_PreservesSizeAndOpacity()
    {
        using var source = TestImages.CreateDetailed(333, 211);
        var data = TestImages.Encode(source, SKEncodedImageFormat.Jpeg);

        using var result = LegioImageBuilder.Load(data).Blur(42f).ToBitmap();

        Assert.Equal(333, result.Width);
        Assert.Equal(211, result.Height);
        Assert.Equal(SKAlphaType.Opaque, result.AlphaType);
    }

    [Fact]
    public void Blur_TinyImage_UsesDirectPath()
    {
        using var result = LegioImageBuilder.Load(Solid(5, 5, Orange)).Blur(42f).ToBitmap();

        Assert.Equal(5, result.Width);
        Assert.True(TestImages.Distance(result.GetPixel(0, 0), Orange) <= 6);
    }
}
