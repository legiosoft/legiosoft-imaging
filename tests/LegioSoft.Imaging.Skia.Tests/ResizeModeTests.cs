using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia.Operations;
using LegioSoft.Imaging.Skia.Processors;
using SkiaSharp;
using Xunit;

namespace LegioSoft.Imaging.Skia.Tests;

public class ResizeModeTests
{
    private static byte[] Bands(int width, int height)
    {
        using var bitmap = TestImages.CreateVerticalBands(width, height);
        return TestImages.Encode(bitmap, SKEncodedImageFormat.Png);
    }

    [Fact]
    public void Resize_Fit_KeepsAspectRatioWithinBounds()
    {
        using var result = LegioImageBuilder.Load(Bands(400, 200))
            .Resize(100, 100, LegioScaleMode.Fit)
            .ToBitmap();

        Assert.Equal(100, result.Width);
        Assert.Equal(50, result.Height);
    }

    [Fact]
    public void Resize_DefaultMode_IsFit()
    {
        using var result = LegioImageBuilder.Load(Bands(400, 200)).Resize(100, 100).ToBitmap();

        Assert.Equal(100, result.Width);
        Assert.Equal(50, result.Height);
    }

    [Fact]
    public void Fit_UpscalesByDefault()
    {
        using var result = LegioImageBuilder.Load(Bands(60, 30)).Fit(200, 200).ToBitmap();

        Assert.Equal(200, result.Width);
        Assert.Equal(100, result.Height);
    }

    [Fact]
    public void Fit_WithoutUpscale_KeepsSmallImages()
    {
        using var result = LegioImageBuilder.Load(Bands(60, 30)).Fit(200, 200, allowUpscale: false).ToBitmap();

        Assert.Equal(60, result.Width);
        Assert.Equal(30, result.Height);
    }

    [Fact]
    public void Fit_WithoutUpscale_StillShrinksLargeImages()
    {
        using var result = LegioImageBuilder.Load(Bands(600, 300)).Fit(200, 200, allowUpscale: false).ToBitmap();

        Assert.Equal(200, result.Width);
        Assert.Equal(100, result.Height);
    }

    [Fact]
    public void Resize_Fill_ProducesExactSizeAndCropsCenter()
    {
        using var result = LegioImageBuilder.Load(Bands(600, 200))
            .Resize(90, 90, LegioScaleMode.Fill)
            .ToBitmap();

        Assert.Equal(90, result.Width);
        Assert.Equal(90, result.Height);
        // The center 200x200 of a 600 px wide red|green|blue image is all green.
        Assert.Equal(TestImages.Green, Classify(result.GetPixel(5, 45)));
        Assert.Equal(TestImages.Green, Classify(result.GetPixel(45, 45)));
        Assert.Equal(TestImages.Green, Classify(result.GetPixel(84, 45)));
    }

    [Theory]
    [InlineData(LegioAnchor.Left, 0)]
    [InlineData(LegioAnchor.TopLeft, 0)]
    [InlineData(LegioAnchor.Center, 1)]
    [InlineData(LegioAnchor.Right, 2)]
    [InlineData(LegioAnchor.BottomRight, 2)]
    public void Fill_Anchor_SelectsKeptRegion(LegioAnchor anchor, int expectedBand)
    {
        using var result = LegioImageBuilder.Load(Bands(600, 200)).Fill(90, 90, anchor).ToBitmap();

        var expected = new[] { TestImages.Red, TestImages.Green, TestImages.Blue }[expectedBand];
        Assert.Equal(90, result.Width);
        Assert.Equal(90, result.Height);
        Assert.Equal(expected, Classify(result.GetPixel(45, 45)));
    }

    [Fact]
    public void Fill_TopAnchor_KeepsTopOfPortraitImage()
    {
        using var source = TestImages.CreateQuadrants(100, 400);
        var data = TestImages.Encode(source, SKEncodedImageFormat.Png);

        using var top = LegioImageBuilder.Load(data).Fill(50, 50, LegioAnchor.Top).ToBitmap();
        using var bottom = LegioImageBuilder.Load(data).Fill(50, 50, LegioAnchor.Bottom).ToBitmap();

        Assert.Equal(TestImages.Red, Classify(top.GetPixel(10, 25)));
        Assert.Equal(TestImages.Green, Classify(top.GetPixel(40, 25)));
        Assert.Equal(TestImages.Blue, Classify(bottom.GetPixel(10, 25)));
        Assert.Equal(TestImages.Yellow, Classify(bottom.GetPixel(40, 25)));
    }

    [Fact]
    public void Resize_Stretch_IgnoresAspectRatio()
    {
        using var result = LegioImageBuilder.Load(Bands(400, 200))
            .Resize(90, 120, LegioScaleMode.Stretch)
            .ToBitmap();

        Assert.Equal(90, result.Width);
        Assert.Equal(120, result.Height);
        Assert.Equal(TestImages.Red, Classify(result.GetPixel(10, 60)));
        Assert.Equal(TestImages.Green, Classify(result.GetPixel(45, 60)));
        Assert.Equal(TestImages.Blue, Classify(result.GetPixel(80, 60)));
    }

    [Fact]
    public void Pad_CentersImageOnBackground()
    {
        var background = new SKColor(247, 251, 248);
        using var result = LegioImageBuilder.Load(Bands(400, 200)).Pad(100, 100, background).ToBitmap();

        Assert.Equal(100, result.Width);
        Assert.Equal(100, result.Height);
        Assert.Equal(background, result.GetPixel(50, 5));
        Assert.Equal(background, result.GetPixel(50, 94));
        Assert.Equal(TestImages.Green, Classify(result.GetPixel(50, 50)));
        Assert.Equal(TestImages.Red, Classify(result.GetPixel(5, 50)));
        Assert.Equal(TestImages.Blue, Classify(result.GetPixel(94, 50)));
    }

    [Fact]
    public void Resize_PadMode_DefaultsToTransparentCanvas()
    {
        using var result = LegioImageBuilder.Load(Bands(400, 200))
            .Resize(100, 100, LegioScaleMode.Pad)
            .ToBitmap();

        Assert.Equal(100, result.Width);
        Assert.Equal(100, result.Height);
        Assert.Equal(0, result.GetPixel(50, 5).Alpha);
        Assert.Equal(255, result.GetPixel(50, 50).Alpha);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    public void Pad_FillsBackgroundUnderTransparentImageWithoutLetterboxing(int size)
    {
        using var source = new SKBitmap(8, 8);
        source.Erase(SKColors.Transparent);
        source.SetPixel(4, 4, SKColors.Blue);
        var png = TestImages.Encode(source, SKEncodedImageFormat.Png);

        using var result = LegioImageBuilder.Load(png).Pad(size, size, SKColors.Green).ToBitmap();

        Assert.Equal(SKColors.Green, result.GetPixel(0, 0));
    }

    [Fact]
    public void Pad_DefaultBackground_BecomesWhiteInJpeg()
    {
        var jpeg = LegioImageBuilder.Load(Bands(400, 200)).Pad(100, 100).SaveAs(LegioImageFormat.Jpeg, 95);

        using var decoded = TestImages.Decode(jpeg);
        var corner = decoded.GetPixel(50, 5);
        Assert.True(corner.Red > 245 && corner.Green > 245 && corner.Blue > 245, $"Expected white, got {corner}");
    }

    [Fact]
    public void Pad_WithoutUpscale_CentersSmallImage()
    {
        using var result = LegioImageBuilder.Load(Bands(30, 30))
            .Pad(100, 100, SKColors.Black, allowUpscale: false)
            .ToBitmap();

        Assert.Equal(100, result.Width);
        Assert.Equal(SKColors.Black, result.GetPixel(30, 30));
        Assert.Equal(TestImages.Green, Classify(result.GetPixel(50, 50)));
        Assert.Equal(SKColors.Black, result.GetPixel(70, 70));
    }

    [Fact]
    public void Pad_Anchor_PositionsImage()
    {
        using var result = LegioImageBuilder.Load(Bands(400, 200))
            .Pad(100, 100, SKColors.Black, anchor: LegioAnchor.Top)
            .ToBitmap();

        Assert.NotEqual(SKColors.Black, result.GetPixel(50, 5));
        Assert.Equal(SKColors.Black, result.GetPixel(50, 94));
    }

    [Fact]
    public void Resize_WithAnchorOverload_HonorsAllOptions()
    {
        using var result = LegioImageBuilder.Load(Bands(60, 30))
            .Resize(100, 100, LegioScaleMode.Pad, LegioResizeQuality.High, LegioAnchor.Bottom, SKColors.Black,
                allowUpscale: false)
            .ToBitmap();

        Assert.Equal(100, result.Width);
        Assert.Equal(100, result.Height);
        Assert.Equal(SKColors.Black, result.GetPixel(50, 50));
        Assert.Equal(TestImages.Green, Classify(result.GetPixel(50, 85)));
    }

    [Fact]
    public void Resize_InvalidMode_Throws()
    {
        var builder = LegioImageBuilder.Load(Bands(40, 20));

        Assert.Throws<ArgumentException>(() => builder.Resize(10, 10, (LegioScaleMode)99));
        Assert.Throws<ArgumentException>(() => builder.Fill(0, 10));
        Assert.Throws<ArgumentException>(() => builder.Pad(10, -1));
        Assert.Throws<ArgumentException>(() => builder.Fit(-1, 10));
    }

    [Theory]
    [InlineData(LegioScaleMode.Fit, 100, 50)]
    [InlineData(LegioScaleMode.Fill, 100, 100)]
    [InlineData(LegioScaleMode.Stretch, 100, 100)]
    [InlineData(LegioScaleMode.Pad, 100, 100)]
    public void ImageResizer_Resize_HonorsMode(LegioScaleMode mode, int expectedWidth, int expectedHeight)
    {
        var result = ImageResizer.Resize(Bands(400, 200), 100, 100, mode);

        using var decoded = TestImages.Decode(result);
        Assert.Equal(expectedWidth, decoded.Width);
        Assert.Equal(expectedHeight, decoded.Height);
    }

    [Fact]
    public void Processor_ResizeStream_FillProducesExactSize()
    {
        var processor = new LegioImageSkiaProcessor();
        using var input = new MemoryStream(Bands(400, 200));

        using var output = processor.Resize(input, 80, 80, LegioScaleMode.Fill);

        using var decoded = SKBitmap.Decode(output);
        Assert.Equal(80, decoded.Width);
        Assert.Equal(80, decoded.Height);
    }

    [Theory]
    [InlineData(1000, LegioResizeQuality.High)]
    [InlineData(1000, LegioResizeQuality.Maximum)]
    [InlineData(1000, LegioResizeQuality.Medium)]
    [InlineData(2401, LegioResizeQuality.High)]
    [InlineData(2401, LegioResizeQuality.Medium)]
    [InlineData(1999, LegioResizeQuality.High)]
    [InlineData(1001, LegioResizeQuality.High)]
    [InlineData(1201, LegioResizeQuality.High)]
    [InlineData(1201, LegioResizeQuality.Maximum)]
    public void Resize_StrongReduction_OfOnePixelStripes_IsUniformGray(int width, LegioResizeQuality quality)
    {
        // One-pixel stripes average to mid gray; aliasing shows up as dark/bright columns. Odd widths catch
        // reductions that skip pixels instead of averaging them.
        using var stripes = TestImages.CreateStripes(width, 6);
        var data = TestImages.Encode(stripes, SKEncodedImageFormat.Png);

        using var result = LegioImageBuilder.Load(data).Resize(300, 6, LegioScaleMode.Stretch, quality).ToBitmap();

        for (var x = 2; x < result.Width - 2; x++)
        {
            var value = result.GetPixel(x, 3).Red;
            Assert.InRange(value, 115, 140);
        }
    }

    [Fact]
    public void Resize_StrongReduction_OfCheckerboard_DoesNotAlias()
    {
        using var checker = new SKBitmap(new SKImageInfo(1001, 999, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        for (var y = 0; y < checker.Height; y++)
        for (var x = 0; x < checker.Width; x++)
            checker.SetPixel(x, y, (x + y) % 2 == 0 ? SKColors.Black : SKColors.White);
        var data = TestImages.Encode(checker, SKEncodedImageFormat.Png);

        using var result = LegioImageBuilder.Load(data).Resize(97, 97, LegioScaleMode.Stretch).ToBitmap();

        for (var y = 2; y < result.Height - 2; y += 3)
        for (var x = 2; x < result.Width - 2; x += 3)
            Assert.InRange(result.GetPixel(x, y).Red, 115, 140);
    }

    [Theory]
    [InlineData(2400, 1200, LegioResizeQuality.High)]
    [InlineData(2401, 1200, LegioResizeQuality.High)]
    [InlineData(2401, 1201, LegioResizeQuality.High)]
    [InlineData(1999, 700, LegioResizeQuality.High)]
    [InlineData(1001, 333, LegioResizeQuality.Maximum)]
    [InlineData(2401, 1200, LegioResizeQuality.Medium)]
    public void Resize_StepEdge_StaysInPlace(int width, int edgeX, LegioResizeQuality quality)
    {
        using var source = TestImages.CreateVerticalEdge(width, 6, edgeX);
        var data = TestImages.Encode(source, SKEncodedImageFormat.Png);

        using var result = LegioImageBuilder.Load(data).Resize(300, 6, LegioScaleMode.Stretch, quality).ToBitmap();

        var expected = edgeX * 300.0 / width;
        var actual = TestImages.EdgePositionInRow(result, 3);
        Assert.True(Math.Abs(actual - expected) < 0.1, $"Edge at {actual:F3}, expected {expected:F3}");
    }

    [Fact]
    public void Resize_HugeOutput_ThrowsInvalidOperationException()
    {
        var builder = LegioImageBuilder.Load(Bands(40, 20));

        Assert.Throws<InvalidOperationException>(() => builder.Resize(30000, 30000, LegioScaleMode.Stretch).ToBitmap());
        Assert.Throws<InvalidOperationException>(() => LegioImageBuilder.Load(Bands(40, 20)).Pad(20000, 100).ToBitmap());
        Assert.Throws<InvalidOperationException>(() => LegioImageBuilder.Load(Bands(40, 20)).Scale(500).ToBitmap());
    }

    [Fact]
    public void Resize_LargeButAllowedOutput_Works()
    {
        using var result = LegioImageBuilder.Load(Bands(40, 20)).Resize(4000, 10, LegioScaleMode.Stretch).ToBitmap();

        Assert.Equal(4000, result.Width);
    }

    [Fact]
    public void Scale_One_ReturnsSameSize()
    {
        using var result = LegioImageBuilder.Load(Bands(40, 20)).Scale(1.0).ToBitmap();

        Assert.Equal(40, result.Width);
        Assert.Equal(20, result.Height);
    }

    private static SKColor Classify(SKColor pixel) =>
        TestImages.Classify(pixel, TestImages.Red, TestImages.Green, TestImages.Blue, TestImages.Yellow);
}
