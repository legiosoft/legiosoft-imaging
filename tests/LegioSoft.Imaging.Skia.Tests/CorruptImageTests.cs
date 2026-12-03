using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia.Core;
using SkiaSharp;
using Xunit;

namespace LegioSoft.Imaging.Skia.Tests;

/// <summary>
/// Incomplete or corrupt images must throw InvalidOperationException on every decode path (full decode,
/// reduced decode for a leading resize, crop-only prefix, ToBitmap/ToImage) and never come out as a
/// gray-padded "successful" image.
/// </summary>
public class CorruptImageTests
{
    private static readonly Lazy<byte[]> Photo = new(() => File.ReadAllBytes(TestImages.AssetPath("example.jpeg")));

    public static TheoryData<string> Paths => new() { "save", "fill", "fit-small", "crop", "orient-crop-resize", "bitmap", "image" };

    private static void Run(byte[] data, string path)
    {
        switch (path)
        {
            case "save":
                LegioImageBuilder.Load(data).SaveAs(LegioImageFormat.Jpeg);
                break;
            case "fill": // reduced decode
                LegioImageBuilder.Load(data).Fill(64, 64).SaveAs(LegioImageFormat.Jpeg);
                break;
            case "fit-small": // reduced decode at the smallest scale
                LegioImageBuilder.Load(data).Fit(16, 16).SaveAs(LegioImageFormat.Png);
                break;
            case "crop":
                LegioImageBuilder.Load(data).Rotate(90).Crop(0, 0, 8, 8).SaveAs(LegioImageFormat.Png);
                break;
            case "orient-crop-resize":
                LegioImageBuilder.Load(data).AutoOrient().Crop(0, 0, 12, 12).Resize(6, 6, LegioScaleMode.Stretch)
                    .SaveAs(LegioImageFormat.Png);
                break;
            case "bitmap":
                LegioImageBuilder.Load(data).Fill(32, 32).ToBitmap().Dispose();
                break;
            case "image":
                LegioImageBuilder.Load(data).ToImage().Dispose();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(path));
        }
    }

    public static TheoryData<double, string> TruncatedJpegCases()
    {
        var data = new TheoryData<double, string>();
        foreach (var fraction in new[] { 0.1, 0.5, 0.9 })
        foreach (var path in new[] { "save", "fill", "fit-small", "crop", "orient-crop-resize", "bitmap", "image" })
            data.Add(fraction, path);
        return data;
    }

    [Theory]
    [MemberData(nameof(TruncatedJpegCases))]
    public void TruncatedJpeg_Throws(double fraction, string path)
    {
        var data = Photo.Value[..(int)(Photo.Value.Length * fraction)];

        var ex = Assert.ThrowsAny<InvalidOperationException>(() => Run(data, path));
        Assert.Contains("incomplete or corrupted", ex.Message);
    }

    /// <summary>
    /// Header says 4000x3000, but only a 16x16 image's worth of data follows, terminated by EOI. Skia decodes
    /// this "successfully" as gray; the library must reject it.
    /// </summary>
    [Theory]
    [MemberData(nameof(Paths))]
    public void JpegWithLyingHeader_Throws(string path)
    {
        var data = CreateLyingJpeg(withEoi: true);

        var ex = Assert.ThrowsAny<InvalidOperationException>(() => Run(data, path));
        Assert.Contains("incomplete or corrupted", ex.Message);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public void JpegWithLyingHeaderAndNoEoi_Throws(string path)
    {
        var data = CreateLyingJpeg(withEoi: false);

        Assert.ThrowsAny<InvalidOperationException>(() => Run(data, path));
    }

    [Fact]
    public void JpegWithLyingHeader_RejectedWhenDecodingBytesAndStreams()
    {
        var data = CreateLyingJpeg(withEoi: true);
        using var stream = new MemoryStream(data);

        Assert.ThrowsAny<InvalidOperationException>(() => ImageLoader.LoadBitmap(data));
        Assert.ThrowsAny<InvalidOperationException>(() => ImageLoader.LoadBitmap(stream));
    }

    [Fact]
    public void JpegWithLyingHeader_LoadWithLimitsStillReadsHeader()
    {
        var builder = LegioImageBuilder.Load(CreateLyingJpeg(withEoi: true), LegioImageLimits.Default);
        var info = builder.GetInfo();

        Assert.Equal(4000, info.Width);
        Assert.Equal(3000, info.Height);
        Assert.ThrowsAny<InvalidOperationException>(() => builder.ToBitmap());
    }

    [Fact]
    public void ValidJpeg_DecodingFromStreamRestoresTheOriginalPosition()
    {
        using var stream = new MemoryStream(Photo.Value);
        stream.Position = 5;

        using var result = ImageLoader.LoadBitmap(stream);

        Assert.Equal(3024, result.Width);
        Assert.Equal(5, stream.Position);
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Png, 0.5)]
    [InlineData(SKEncodedImageFormat.Png, 0.9)]
    [InlineData(SKEncodedImageFormat.Webp, 0.5)]
    [InlineData(SKEncodedImageFormat.Webp, 0.9)]
    public void TruncatedPngAndWebP_Throw(SKEncodedImageFormat format, double fraction)
    {
        using var source = TestImages.CreateDetailed(800, 600);
        var encoded = TestImages.Encode(source, format, 90);
        var data = encoded[..(int)(encoded.Length * fraction)];

        foreach (var path in new[] { "save", "fill", "fit-small", "crop", "bitmap", "image" })
            Assert.ThrowsAny<InvalidOperationException>(() => Run(data, path));
    }

    [Theory]
    [InlineData(3000, 2000, 0.1)]
    [InlineData(3000, 2000, 0.5)]
    public void PngWithLyingHeader_Throws(int width, int height, double keep)
    {
        // Real 300x200 pixel data, IHDR patched to a larger size.
        using var source = TestImages.CreateDetailed(300, 200);
        var png = TestImages.Encode(source, SKEncodedImageFormat.Png);
        var patched = (byte[])png.Clone();
        WriteBigEndian(patched, 16, width);
        WriteBigEndian(patched, 20, height);
        FixIhdrCrc(patched);
        var data = patched[..(int)(patched.Length * keep)].Concat(png[^12..]).ToArray(); // keep IEND

        foreach (var path in new[] { "save", "fill", "bitmap" })
            Assert.ThrowsAny<InvalidOperationException>(() => Run(data, path));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(95)]
    [InlineData(60)]
    [InlineData(10)]
    public void ValidJpegs_PassTheIntegrityCheck(int quality)
    {
        // Solid colour is the most compressible content: it must not trip the lower bound.
        using var solid = new SKBitmap(new SKImageInfo(4000, 3000, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        solid.Erase(SKColors.SteelBlue);
        var jpeg = TestImages.Encode(solid, SKEncodedImageFormat.Jpeg, quality);

        JpegIntegrity.Validate(jpeg);
        JpegIntegrity.Validate(Photo.Value);
        using var result = LegioImageBuilder.Load(jpeg).Fit(100, 100).ToBitmap();
        Assert.Equal(100, result.Width);
    }

    /// <summary>
    /// 4096x4096 4:2:0 flat progressive JPEG (jpegtran -optimize, DC scan without successive approximation):
    /// 49,190 bytes of scan data against a theoretical minimum of 49,152. Valid, so it must pass.
    /// </summary>
    [Fact]
    public void FlatProgressiveJpeg_NearTheBound_IsAccepted()
    {
        var data = File.ReadAllBytes(TestImages.AssetPath("flat-progressive-4096.jpg"));

        JpegIntegrity.Validate(data);
        using var result = LegioImageBuilder.Load(data).Fit(64, 64).ToBitmap();
        using var full = LegioImageBuilder.Load(data).Apply(b => b).Crop(0, 0, 16, 16).ToBitmap();

        Assert.Equal(64, result.Width);
        Assert.True(TestImages.Distance(result.GetPixel(32, 32), new SKColor(70, 130, 180)) <= 9,
            result.GetPixel(32, 32).ToString());
        Assert.Equal(16, full.Width);
    }

    [Fact]
    public void ReducedDecodeFallback_DoesNotMaskCorruptData()
    {
        var data = Photo.Value[..(Photo.Value.Length / 2)];
        using var codec = SKCodec.Create(SKData.CreateCopy(data));
        var size = codec.GetScaledDimensions(0.25f);

        var ex = Assert.Throws<ImageDecodeException>(() => ImageLoader.DecodeReducedOrFull(codec, size, out _));
        Assert.Equal(SKCodecResult.IncompleteInput, ex.Result);
    }

    private static byte[] CreateLyingJpeg(bool withEoi)
    {
        using var bitmap = new SKBitmap(16, 16);
        bitmap.Erase(SKColors.Coral);
        var jpeg = TestImages.Encode(bitmap, SKEncodedImageFormat.Jpeg, 90);
        for (var i = 0; i < jpeg.Length - 9; i++)
        {
            if (jpeg[i] == 0xFF && jpeg[i + 1] is 0xC0 or 0xC2)
            {
                jpeg[i + 5] = 3000 >> 8;
                jpeg[i + 6] = 3000 & 0xFF;
                jpeg[i + 7] = 4000 >> 8;
                jpeg[i + 8] = 4000 & 0xFF;
                break;
            }
        }

        return withEoi ? jpeg : jpeg[..^2];
    }

    private static void WriteBigEndian(byte[] buffer, int offset, int value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static void FixIhdrCrc(byte[] png)
    {
        var crc = 0xFFFFFFFFu;
        for (var i = 12; i < 12 + 4 + 13; i++)
        {
            crc ^= png[i];
            for (var k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }

        WriteBigEndian(png, 29, (int)(crc ^ 0xFFFFFFFFu));
    }
}
