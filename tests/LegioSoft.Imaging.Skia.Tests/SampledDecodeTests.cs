using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia.Core;
using SkiaSharp;
using Xunit;

namespace LegioSoft.Imaging.Skia.Tests;

/// <summary>
/// The builder decodes JPEG/WebP at a reduced size when the chain starts with a reducing resize.
/// A leading no-op Apply forces the full-size decode, so both paths can be compared.
/// </summary>
public class SampledDecodeTests
{
    private static byte[] LargeJpeg()
    {
        using var bitmap = TestImages.CreateDetailed(2400, 1800);
        return TestImages.Encode(bitmap, SKEncodedImageFormat.Jpeg, 92);
    }

    private static SKBitmap FullDecode(byte[] data, Func<LegioImageBuilder, LegioImageBuilder> chain) =>
        chain(LegioImageBuilder.Load(data).Apply(bitmap => bitmap)).ToBitmap();

    private static SKBitmap ReducedDecode(byte[] data, Func<LegioImageBuilder, LegioImageBuilder> chain) =>
        chain(LegioImageBuilder.Load(data)).ToBitmap();

    public static TheoryData<string> Chains => new()
    {
        "fill", "fit", "pad", "stretch", "width", "height", "scale", "crop-resize", "rotate-crop-resize",
        "flip-fill"
    };

    private static LegioImageBuilder ApplyChain(LegioImageBuilder builder, string chain) => chain switch
    {
        "fill" => builder.Fill(320, 320),
        "fit" => builder.Fit(400, 400),
        "pad" => builder.Pad(400, 400, SKColors.White),
        "stretch" => builder.Resize(300, 200, LegioScaleMode.Stretch),
        "width" => builder.ResizeToWidth(500),
        "height" => builder.ResizeToHeight(300),
        "scale" => builder.Scale(0.2),
        "crop-resize" => builder.Crop(300, 200, 1500, 1500).Resize(540, 540, LegioScaleMode.Stretch),
        "rotate-crop-resize" => builder.Rotate(90).Crop(100, 300, 1600, 1600).Resize(400, 400, LegioScaleMode.Stretch),
        "flip-fill" => builder.Flip().Fill(300, 200, LegioAnchor.Left),
        _ => throw new ArgumentOutOfRangeException(nameof(chain))
    };

    [Theory]
    [MemberData(nameof(Chains))]
    public void ReducedDecode_MatchesFullDecode(string chain)
    {
        var data = LargeJpeg();

        using var full = FullDecode(data, builder => ApplyChain(builder, chain));
        using var reduced = ReducedDecode(data, builder => ApplyChain(builder, chain));

        Assert.Equal(full.Width, reduced.Width);
        Assert.Equal(full.Height, reduced.Height);
        var (mean, max) = TestImages.Compare(full, reduced);
        Assert.True(mean < 1.0, $"{chain}: mean difference {mean:F2}");
        Assert.True(max < 80, $"{chain}: max difference {max}");
    }

    public static TheoryData<string> EdgeChains => new()
    {
        "rotate-crop-resize", "crop-resize", "fill", "fit", "flip-rotate-fit"
    };

    /// <summary>
    /// A 2403 px wide JPEG reduces to a partial last pixel (ceil(2403 * n / 8)); the content scale must still
    /// be exactly n / 8, otherwise the output is slightly stretched and edges move.
    /// </summary>
    [Theory]
    [MemberData(nameof(EdgeChains))]
    public void ReducedDecode_OddSizedJpeg_KeepsEdgesInPlace(string chain)
    {
        // Vertical step edge at x = 1000 (black left of it, white from it on).
        using var source = TestImages.CreateVerticalEdge(2403, 1601, 1000);
        var jpeg = TestImages.Encode(source, SKEncodedImageFormat.Jpeg, 100);

        LegioImageBuilder Chain(LegioImageBuilder builder) => chain switch
        {
            "rotate-crop-resize" => builder.Rotate(90).Crop(100, 500, 1000, 1000).Resize(300, 300, LegioScaleMode.Stretch),
            "crop-resize" => builder.Crop(500, 100, 1000, 1000).Resize(300, 300, LegioScaleMode.Stretch),
            "fill" => builder.Fill(400, 400),
            "fit" => builder.Fit(600, 600),
            "flip-rotate-fit" => builder.Flip().Rotate(270).Fit(600, 600),
            _ => throw new ArgumentOutOfRangeException(nameof(chain))
        };

        using var full = FullDecode(jpeg, Chain);
        using var reduced = ReducedDecode(jpeg, Chain);

        Assert.Equal(full.Width, reduced.Width);
        Assert.Equal(full.Height, reduced.Height);
        var horizontalEdge = chain is "rotate-crop-resize" or "flip-rotate-fit";
        for (var i = 10; i < (horizontalEdge ? full.Width : full.Height) - 10; i += 37)
        {
            var expected = horizontalEdge ? TestImages.EdgePositionInColumn(full, i) : TestImages.EdgePositionInRow(full, i);
            var actual = horizontalEdge ? TestImages.EdgePositionInColumn(reduced, i) : TestImages.EdgePositionInRow(reduced, i);
            Assert.True(Math.Abs(expected - actual) < 0.2, $"{chain}: edge at {actual:F3}, full decode {expected:F3}");
        }
    }

    /// <summary>
    /// Crop at x = 500 decoded at 3/8 starts at reduced x = 187.5, between two pixels. The crop must not be
    /// trimmed to whole reduced pixels, or everything inside it shifts by up to half a reduced pixel.
    /// </summary>
    [Theory]
    [InlineData(500, 300, 700)]
    [InlineData(501, 299, 1100)]
    [InlineData(333, 77, 900)]
    public void CropResize_NonGridAlignedCrop_KeepsEdgePosition(int cropX, int cropY, int edgeX)
    {
        using var source = TestImages.CreateVerticalEdge(2400, 1600, edgeX);
        var jpeg = TestImages.Encode(source, SKEncodedImageFormat.Jpeg, 100);

        LegioImageBuilder Chain(LegioImageBuilder builder) =>
            builder.Crop(cropX, cropY, 1000, 1000).Resize(375, 375, LegioScaleMode.Stretch);

        using var full = FullDecode(jpeg, Chain);
        using var fused = ReducedDecode(jpeg, Chain);

        var expected = (edgeX - cropX) * 0.375;
        for (var y = 20; y < 360; y += 50)
        {
            var fullEdge = TestImages.EdgePositionInRow(full, y);
            var fusedEdge = TestImages.EdgePositionInRow(fused, y);
            Assert.True(Math.Abs(fullEdge - expected) < 0.15, $"full decode edge {fullEdge:F3}, expected {expected:F3}");
            Assert.True(Math.Abs(fusedEdge - expected) < 0.15, $"fused crop edge {fusedEdge:F3}, expected {expected:F3}");
        }
    }

    [Fact]
    public void CropResize_NonGridAlignedJpeg_DoesNotSampleOutsideCrop()
    {
        using var source = new SKBitmap(new SKImageInfo(384, 384, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        source.Erase(SKColors.Black);
        using (var canvas = new SKCanvas(source))
        using (var paint = new SKPaint { Color = SKColors.White })
            canvas.DrawRect(71, 0, 242, 384, paint);

        var jpeg = TestImages.Encode(source, SKEncodedImageFormat.Jpeg, 100);
        using var result = LegioImageBuilder.Load(jpeg).Crop(71, 55, 242, 240)
            .Resize(30, 30, LegioScaleMode.Stretch).ToBitmap();

        Assert.Equal(SKColors.White, result.GetPixel(0, 15));
        Assert.Equal(SKColors.White, result.GetPixel(29, 15));
    }

    [Fact]
    public void GetContentScale_TinyJpeg_UsesTheLargestNumeratorForASize()
    {
        using var source = TestImages.CreateDetailed(5, 3);
        using var codec = ImageLoader.CreateCodec(TestImages.Encode(source, SKEncodedImageFormat.Jpeg));

        for (var n = 1; n <= 8; n++)
        {
            var size = codec.GetScaledDimensions(n / 8f);
            var largest = Enumerable.Range(1, 8).Last(k => (5 * k + 7) / 8 == size.Width && (3 * k + 7) / 8 == size.Height);
            var (scaleX, scaleY) = ImageLoader.GetContentScale(codec, size);
            Assert.Equal(largest / 8f, scaleX);
            Assert.Equal(largest / 8f, scaleY);
        }
    }

    [Fact]
    public void FusedCropResize_DoesNotSampleOutsideTheCrop_Png()
    {
        // White square inside red; crop exactly the white square.
        using var source = new SKBitmap(new SKImageInfo(1000, 800, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        source.Erase(SKColors.Red);
        using (var canvas = new SKCanvas(source))
        using (var paint = new SKPaint())
        {
            paint.Color = SKColors.White;
            canvas.DrawRect(203, 101, 501, 499, paint);
        }

        var png = TestImages.Encode(source, SKEncodedImageFormat.Png);

        using var fused = LegioImageBuilder.Load(png).Crop(203, 101, 501, 499).Resize(150, 150, LegioScaleMode.Stretch).ToBitmap();
        using var plain = LegioImageBuilder.Load(png).Apply(b => b).Crop(203, 101, 501, 499)
            .Resize(150, 150, LegioScaleMode.Stretch).ToBitmap();

        Assert.Equal((0.0, 0), TestImages.Compare(plain, fused));
        foreach (var (x, y) in new[] { (0, 0), (149, 0), (0, 149), (149, 149), (75, 0), (0, 75), (149, 75), (75, 149) })
            Assert.Equal(SKColors.White, fused.GetPixel(x, y));
    }

    [Theory]
    [InlineData(LegioScaleMode.Stretch)]
    [InlineData(LegioScaleMode.Fill)]
    public void FusedCropResize_ReducedJpeg_DoesNotBleedAcrossTheCrop(LegioScaleMode mode)
    {
        // Crop edges on the 16 px MCU grid so JPEG itself keeps the colours apart.
        using var source = new SKBitmap(new SKImageInfo(2400, 1600, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        source.Erase(SKColors.Red);
        using (var canvas = new SKCanvas(source))
        using (var paint = new SKPaint())
        {
            paint.Color = SKColors.White;
            canvas.DrawRect(320, 160, 1280, 1280, paint);
        }

        var jpeg = TestImages.Encode(source, SKEncodedImageFormat.Jpeg, 95);

        using var result = LegioImageBuilder.Load(jpeg).Crop(320, 160, 1280, 1280).Resize(200, 200, mode).ToBitmap();

        foreach (var (x, y) in new[] { (0, 0), (199, 0), (0, 199), (199, 199), (100, 0), (0, 100), (199, 100), (100, 199) })
        {
            var pixel = result.GetPixel(x, y);
            Assert.True(pixel.Green >= 245 && pixel.Blue >= 245, $"({x},{y}) = {pixel}");
        }
    }

    [Fact]
    public void DecodeReducedOrFull_FallsBackToFullDecode()
    {
        var data = LargeJpeg();
        using var codec = ImageLoader.CreateCodec(data);

        // 7x7 is not a size the JPEG codec can produce.
        using var bitmap = ImageLoader.DecodeReducedOrFull(codec, new SKSizeI(7, 7), out var reduced);

        Assert.False(reduced);
        Assert.Equal(2400, bitmap.Width);
        Assert.Equal(1800, bitmap.Height);
    }

    [Fact]
    public void GetContentScale_Jpeg_IsExactEighths()
    {
        using var source = TestImages.CreateDetailed(2403, 1601);
        using var codec = ImageLoader.CreateCodec(TestImages.Encode(source, SKEncodedImageFormat.Jpeg));

        var size = ImageLoader.ChooseScaledSize(codec, 0.3);

        Assert.NotNull(size);
        var (scaleX, scaleY) = ImageLoader.GetContentScale(codec, size!.Value);
        Assert.Equal(0.375f, scaleX);
        Assert.Equal(0.375f, scaleY);
        Assert.Equal(new SKSizeI(902, 601), size.Value); // ceil(2403 * 3 / 8), ceil(1601 * 3 / 8)
    }

    [Fact]
    public void AnimatedWebP_Fill_UsesFirstFrame()
    {
        var webp = CreateAnimatedWebP(400, 300, SKColors.Red, SKColors.Blue);

        using var result = LegioImageBuilder.Load(webp).Fill(100, 100).ToBitmap();

        Assert.Equal(100, result.Width);
        Assert.True(TestImages.Distance(result.GetPixel(50, 50), SKColors.Red) < 30, result.GetPixel(50, 50).ToString());
    }

    private static byte[] CreateAnimatedWebP(int width, int height, params SKColor[] frames)
    {
        static byte[] Chunk(string id, byte[] data)
        {
            using var chunk = new MemoryStream();
            chunk.Write(System.Text.Encoding.ASCII.GetBytes(id));
            chunk.Write(BitConverter.GetBytes(data.Length));
            chunk.Write(data);
            if (data.Length % 2 == 1)
                chunk.WriteByte(0);
            return chunk.ToArray();
        }

        static void Put24(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
        }

        var vp8X = new byte[10];
        vp8X[0] = 0x02; // animation
        Put24(vp8X, 4, width - 1);
        Put24(vp8X, 7, height - 1);

        using var payload = new MemoryStream();
        payload.Write("WEBP"u8);
        payload.Write(Chunk("VP8X", vp8X));
        payload.Write(Chunk("ANIM", new byte[6]));
        foreach (var color in frames)
        {
            using var frame = new SKBitmap(width, height);
            frame.Erase(color);
            var encoded = TestImages.Encode(frame, SKEncodedImageFormat.Webp, 90);
            var header = new byte[16];
            Put24(header, 6, width - 1);
            Put24(header, 9, height - 1);
            Put24(header, 12, 100);
            payload.Write(Chunk("ANMF", header.Concat(encoded.Skip(12)).ToArray()));
        }

        using var riff = new MemoryStream();
        riff.Write("RIFF"u8);
        riff.Write(BitConverter.GetBytes((int)payload.Length));
        riff.Write(payload.ToArray());
        return riff.ToArray();
    }

    [Fact]
    public void ChooseScaledSize_PicksSmallestSizeNotBelowTarget()
    {
        var data = File.ReadAllBytes(TestImages.AssetPath("example.jpeg"));
        using var codec = ImageLoader.CreateCodec(data);

        var forFill640 = ImageLoader.ChooseScaledSize(codec, 640.0 / 3024);
        var for1280 = ImageLoader.ChooseScaledSize(codec, 1280.0 / 4032);
        var forFull = ImageLoader.ChooseScaledSize(codec, 0.95);

        Assert.Equal(new SKSizeI(756, 1008), forFill640);
        Assert.NotNull(for1280);
        Assert.True(for1280!.Value.Height >= 1280);
        Assert.True(for1280.Value.Height < 4032);
        Assert.Null(forFull);
    }

    [Theory]
    [InlineData(0.13)]
    [InlineData(0.26)]
    [InlineData(0.3)]
    [InlineData(0.51)]
    [InlineData(0.8)]
    public void ChooseScaledSize_NeverGoesBelowRequestedScale(double scale)
    {
        var data = LargeJpeg();
        using var codec = ImageLoader.CreateCodec(data);

        var size = ImageLoader.ChooseScaledSize(codec, scale);

        if (size != null)
        {
            Assert.True(size.Value.Width >= 2400 * scale - 1e-6, $"{size.Value.Width} < {2400 * scale}");
            Assert.True(size.Value.Height >= 1800 * scale - 1e-6, $"{size.Value.Height} < {1800 * scale}");
        }
    }

    [Fact]
    public void ChooseScaledSize_Png_ReturnsNull()
    {
        using var bitmap = TestImages.CreateDetailed(800, 600);
        using var codec = ImageLoader.CreateCodec(TestImages.Encode(bitmap, SKEncodedImageFormat.Png));

        Assert.Null(ImageLoader.ChooseScaledSize(codec, 0.2));
    }

    [Fact]
    public void ReducedDecode_WebP_MatchesFullDecode()
    {
        using var bitmap = TestImages.CreateDetailed(1600, 1200);
        var webp = TestImages.Encode(bitmap, SKEncodedImageFormat.Webp, 95);

        using var full = FullDecode(webp, builder => builder.Fill(200, 200));
        using var reduced = ReducedDecode(webp, builder => builder.Fill(200, 200));

        Assert.Equal(200, reduced.Width);
        var (mean, _) = TestImages.Compare(full, reduced);
        Assert.True(mean < 3.0, $"mean difference {mean:F2}");
    }

    [Fact]
    public void CropBeforeResize_OutOfBounds_StillThrows()
    {
        var builder = LegioImageBuilder.Load(LargeJpeg()).Crop(2000, 0, 1000, 1000).Resize(100, 100);

        Assert.Throws<ArgumentException>(() => builder.ToBitmap());
    }

    [Fact]
    public void ExampleJpeg_Fill640_HasExactSize()
    {
        var data = File.ReadAllBytes(TestImages.AssetPath("example.jpeg"));

        using var result = LegioImageBuilder.Load(data).Fill(640, 640).ToBitmap();

        Assert.Equal(640, result.Width);
        Assert.Equal(640, result.Height);
    }
}
