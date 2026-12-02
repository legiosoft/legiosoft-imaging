using LegioSoft.Imaging.Core.Enums;
using SkiaSharp;
using Xunit;

namespace LegioSoft.Imaging.Skia.Tests;

public class OrientationTests
{
    private const int StoredWidth = 64;
    private const int StoredHeight = 32;

    public enum Corner
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight
    }

    // Where the stored top-left (red) and top-right (green) quadrants appear once upright.
    public static TheoryData<int, Corner, Corner> Orientations => new()
    {
        { 1, Corner.TopLeft, Corner.TopRight },
        { 2, Corner.TopRight, Corner.TopLeft },
        { 3, Corner.BottomRight, Corner.BottomLeft },
        { 4, Corner.BottomLeft, Corner.BottomRight },
        { 5, Corner.TopLeft, Corner.BottomLeft },
        { 6, Corner.TopRight, Corner.BottomRight },
        { 7, Corner.BottomRight, Corner.TopRight },
        { 8, Corner.BottomLeft, Corner.TopLeft }
    };

    private static byte[] CreateTaggedJpeg(int orientation, int width = StoredWidth, int height = StoredHeight)
    {
        using var bitmap = TestImages.CreateQuadrants(width, height);
        return TestImages.WithExifOrientation(TestImages.Encode(bitmap, SKEncodedImageFormat.Jpeg), orientation);
    }

    private static SKColor At(SKBitmap bitmap, Corner corner)
    {
        var x = corner is Corner.TopLeft or Corner.BottomLeft ? bitmap.Width / 4 : 3 * bitmap.Width / 4;
        var y = corner is Corner.TopLeft or Corner.TopRight ? bitmap.Height / 4 : 3 * bitmap.Height / 4;
        return TestImages.Classify(bitmap.GetPixel(x, y), TestImages.Red, TestImages.Green, TestImages.Blue,
            TestImages.Yellow);
    }

    [Theory]
    [MemberData(nameof(Orientations))]
    public void AutoOrient_AppliesAllEightOrientations(int orientation, Corner red, Corner green)
    {
        var jpeg = CreateTaggedJpeg(orientation);

        using var result = LegioImageBuilder.Load(jpeg).AutoOrient().ToBitmap();

        var swaps = orientation >= 5;
        Assert.Equal(swaps ? StoredHeight : StoredWidth, result.Width);
        Assert.Equal(swaps ? StoredWidth : StoredHeight, result.Height);
        Assert.Equal(TestImages.Red, At(result, red));
        Assert.Equal(TestImages.Green, At(result, green));
    }

    [Theory]
    [MemberData(nameof(Orientations))]
    public void GetInfo_ReportsOrientationAndUprightSize(int orientation, Corner red, Corner green)
    {
        _ = red;
        _ = green;
        var info = LegioImageBuilder.Load(CreateTaggedJpeg(orientation)).GetInfo();

        var swaps = orientation >= 5;
        Assert.Equal((LegioImageOrientation)orientation, info.Orientation);
        Assert.Equal(StoredWidth, info.Width);
        Assert.Equal(StoredHeight, info.Height);
        Assert.Equal(swaps ? StoredHeight : StoredWidth, info.UprightWidth);
        Assert.Equal(swaps ? StoredWidth : StoredHeight, info.UprightHeight);
        Assert.Equal(swaps, info.OrientationSwapsDimensions);
    }

    [Theory]
    [MemberData(nameof(Orientations))]
    public void AutoOrient_ThenResize_UsesReducedDecodeCorrectly(int orientation, Corner red, Corner green)
    {
        // Large enough for a reduced JPEG decode; the result must match orienting at full size.
        var jpeg = CreateTaggedJpeg(orientation, 1600, 800);

        using var result = LegioImageBuilder.Load(jpeg).AutoOrient().Fit(120, 120).ToBitmap();

        var swaps = orientation >= 5;
        Assert.Equal(swaps ? 60 : 120, result.Width);
        Assert.Equal(swaps ? 120 : 60, result.Height);
        Assert.Equal(TestImages.Red, At(result, red));
        Assert.Equal(TestImages.Green, At(result, green));
    }

    [Fact]
    public void WithoutAutoOrient_PixelsStayAsStored()
    {
        using var result = LegioImageBuilder.Load(CreateTaggedJpeg(6)).ToBitmap();

        Assert.Equal(StoredWidth, result.Width);
        Assert.Equal(TestImages.Red, At(result, Corner.TopLeft));
    }

    [Fact]
    public void AutoOrient_UntaggedPng_IsNoOp()
    {
        using var bitmap = TestImages.CreateQuadrants(40, 20);
        var png = TestImages.Encode(bitmap, SKEncodedImageFormat.Png);

        var info = LegioImageBuilder.Load(png).GetInfo();
        using var result = LegioImageBuilder.Load(png).AutoOrient().ToBitmap();

        Assert.Equal(LegioImageOrientation.TopLeft, info.Orientation);
        Assert.Equal(40, info.UprightWidth);
        Assert.Equal(40, result.Width);
        Assert.Equal(TestImages.Red, At(result, Corner.TopLeft));
    }

    [Fact]
    public void AutoOrient_ThenCrop_UsesUprightCoordinates()
    {
        // Orientation 6: upright image is 32 wide, 64 tall; stored top-left (red) ends up top-right.
        using var result = LegioImageBuilder.Load(CreateTaggedJpeg(6))
            .AutoOrient()
            .Crop(16, 0, 16, 32)
            .ToBitmap();

        Assert.Equal(16, result.Width);
        Assert.Equal(32, result.Height);
        Assert.Equal(TestImages.Red,
            TestImages.Classify(result.GetPixel(8, 16), TestImages.Red, TestImages.Green, TestImages.Blue,
                TestImages.Yellow));
    }

    [Fact]
    public void AutoOrient_OutputCarriesNoOrientation()
    {
        var output = LegioImageBuilder.Load(CreateTaggedJpeg(6)).AutoOrient().SaveAs(LegioImageFormat.Jpeg);

        var info = LegioImageBuilder.Load(output).GetInfo();
        Assert.Equal(LegioImageOrientation.TopLeft, info.Orientation);
        Assert.Equal(StoredHeight, info.Width);
    }

    [Theory]
    [InlineData(90, Corner.TopRight, Corner.BottomRight)]
    [InlineData(180, Corner.BottomRight, Corner.BottomLeft)]
    [InlineData(270, Corner.BottomLeft, Corner.TopLeft)]
    public void Rotate_IsClockwise(int degrees, Corner red, Corner green)
    {
        // 40x20: stored red top-left, green top-right. Two colours and the size tell a rotation apart from a flip.
        using var bitmap = TestImages.CreateQuadrants(40, 20);
        var png = TestImages.Encode(bitmap, SKEncodedImageFormat.Png);

        using var result = LegioImageBuilder.Load(png).Rotate(degrees).ToBitmap();

        Assert.Equal(degrees == 180 ? 40 : 20, result.Width);
        Assert.Equal(degrees == 180 ? 20 : 40, result.Height);
        Assert.Equal(TestImages.Red, At(result, red));
        Assert.Equal(TestImages.Green, At(result, green));
    }

    [Theory]
    [InlineData(true, false, Corner.TopRight, Corner.TopLeft)]
    [InlineData(false, true, Corner.BottomLeft, Corner.BottomRight)]
    [InlineData(true, true, Corner.BottomRight, Corner.BottomLeft)]
    public void Flip_MirrorsTheRightAxes(bool horizontal, bool vertical, Corner red, Corner green)
    {
        using var bitmap = TestImages.CreateQuadrants(40, 20);
        var png = TestImages.Encode(bitmap, SKEncodedImageFormat.Png);

        using var result = LegioImageBuilder.Load(png).Flip(horizontal, vertical).ToBitmap();

        Assert.Equal(40, result.Width);
        Assert.Equal(20, result.Height);
        Assert.Equal(TestImages.Red, At(result, red));
        Assert.Equal(TestImages.Green, At(result, green));
    }

    [Theory]
    [MemberData(nameof(Orientations))]
    public void AutoOrient_WebPWithExif_IsApplied(int orientation, Corner red, Corner green)
    {
        using var bitmap = TestImages.CreateQuadrants(StoredWidth, StoredHeight);
        var webp = TestImages.WithWebPExifOrientation(TestImages.Encode(bitmap, SKEncodedImageFormat.Webp, 100),
            StoredWidth, StoredHeight, orientation);

        var info = LegioImageBuilder.Load(webp).GetInfo();
        using var result = LegioImageBuilder.Load(webp).AutoOrient().ToBitmap();

        Assert.Equal((LegioImageOrientation)orientation, info.Orientation);
        Assert.Equal(info.UprightWidth, result.Width);
        Assert.Equal(TestImages.Red, At(result, red));
        Assert.Equal(TestImages.Green, At(result, green));
    }

    [Fact]
    public void AutoOrient_PngExif_IsNotReportedBySkia()
    {
        // SkiaSharp 3.119 ignores the PNG eXIf chunk; documented as a limitation. If Skia starts honoring it,
        // this test fails and the docs should be updated.
        using var bitmap = TestImages.CreateQuadrants(StoredWidth, StoredHeight);
        var png = TestImages.WithPngExifOrientation(TestImages.Encode(bitmap, SKEncodedImageFormat.Png), 6);

        var info = LegioImageBuilder.Load(png).GetInfo();
        using var result = LegioImageBuilder.Load(png).AutoOrient().ToBitmap();

        Assert.Equal(LegioImageOrientation.TopLeft, info.Orientation);
        Assert.Equal(StoredWidth, result.Width);
    }

    [Theory]
    [MemberData(nameof(Orientations))]
    public void AutoOrient_ThenCrop_MatchesOrientingFirst(int orientation, Corner red, Corner green)
    {
        _ = red;
        _ = green;
        using var source = TestImages.CreateDetailed(60, 40);
        var jpeg = TestImages.WithExifOrientation(TestImages.Encode(source, SKEncodedImageFormat.Jpeg),
            orientation);
        var (x, y, w, h) = orientation >= 5 ? (5, 7, 20, 30) : (7, 5, 30, 20);

        // Crop is mapped into stored coordinates and the rotation runs on the crop only.
        using var fused = LegioImageBuilder.Load(jpeg).AutoOrient().Crop(x, y, w, h).ToBitmap();
        // A no-op step first forces the plain order: orient the whole image, then crop.
        using var plain = LegioImageBuilder.Load(jpeg).Apply(b => b).AutoOrient().Crop(x, y, w, h).ToBitmap();

        Assert.Equal((0.0, 0), TestImages.Compare(plain, fused));
    }

    [Fact]
    public void Rotate_IsPixelExact()
    {
        using var source = TestImages.CreateDetailed(37, 23);
        var png = TestImages.Encode(source, SKEncodedImageFormat.Png);

        using var roundTrip = LegioImageBuilder.Load(png).Rotate(90).Rotate(270).Flip().Flip().ToBitmap();
        using var original = LegioImageBuilder.Load(png).ToBitmap();

        Assert.Equal((0.0, 0), TestImages.Compare(original, roundTrip));
    }
}
