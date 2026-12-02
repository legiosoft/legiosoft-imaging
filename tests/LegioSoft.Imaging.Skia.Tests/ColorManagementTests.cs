using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia.Core;
using SkiaSharp;
using Xunit;

namespace LegioSoft.Imaging.Skia.Tests;

public class ColorManagementTests
{
    // An sRGB color well inside both gamuts; stored as Display P3 / Adobe RGB it has clearly different values.
    private static readonly SKColor SrgbColor = new(200, 60, 40);

    public static TheoryData<string, SKEncodedImageFormat> WideGamutCases => new()
    {
        { "p3", SKEncodedImageFormat.Jpeg },
        { "p3", SKEncodedImageFormat.Png },
        { "p3", SKEncodedImageFormat.Webp },
        { "adobe", SKEncodedImageFormat.Jpeg },
        { "adobe", SKEncodedImageFormat.Png }
    };

    private static SKColorSpace CreateColorSpace(string name) => name switch
    {
        "p3" => SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.DisplayP3),
        "adobe" => SKColorSpace.CreateRgb(new SKColorSpaceTransferFn(2.2f, 1, 0, 0, 0, 0, 0), SKColorSpaceXyz.AdobeRgb),
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    /// <summary>
    /// Encodes a solid image whose pixels are stored in a wide-gamut color space, with its ICC profile.
    /// </summary>
    private static byte[] CreateTaggedImage(string colorSpace, SKEncodedImageFormat format, out SKColor storedValues)
    {
        var info = new SKImageInfo(48, 32, SKColorType.Rgba8888, SKAlphaType.Opaque, CreateColorSpace(colorSpace));
        using var bitmap = new SKBitmap(info);
        bitmap.Erase(SrgbColor); // Skia converts the sRGB color into the bitmap's color space.
        var data = TestImages.Encode(bitmap, format, 100);

        // What a decoder that ignores the profile would show.
        using var codec = SKCodec.Create(new MemoryStream(data));
        var rawInfo = new SKImageInfo(48, 32, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var raw = new SKBitmap(rawInfo);
        codec.GetPixels(rawInfo, raw.GetPixels());
        storedValues = raw.GetPixel(24, 16);
        return data;
    }

    [Theory]
    [MemberData(nameof(WideGamutCases))]
    public void Load_WideGamutImage_IsConvertedToSrgb(string colorSpace, SKEncodedImageFormat format)
    {
        var data = CreateTaggedImage(colorSpace, format, out var storedValues);
        Assert.True(TestImages.Distance(storedValues, SrgbColor) > 15,
            $"Test setup: stored values {storedValues} should differ from {SrgbColor}");

        using var result = LegioImageBuilder.Load(data).ToBitmap();

        Assert.True(result.ColorSpace?.IsSrgb ?? false);
        var pixel = result.GetPixel(24, 16);
        Assert.True(TestImages.Distance(pixel, SrgbColor) <= 6, $"Expected ~{SrgbColor}, got {pixel}");
    }

    [Theory]
    [InlineData(LegioImageFormat.Jpeg)]
    [InlineData(LegioImageFormat.Png)]
    [InlineData(LegioImageFormat.WebP)]
    public void SaveAs_WideGamutInput_WritesSrgbPixelsWithoutProfile(LegioImageFormat outputFormat)
    {
        var data = CreateTaggedImage("p3", SKEncodedImageFormat.Jpeg, out _);

        var output = LegioImageBuilder.Load(data)
            .Resize(24, 16, LegioScaleMode.Stretch)
            .SaveAs(outputFormat, 100);

        using var codec = SKCodec.Create(new MemoryStream(output));
        Assert.True(codec.Info.ColorSpace == null || codec.Info.ColorSpace.IsSrgb);
        var rawInfo = new SKImageInfo(24, 16, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var raw = new SKBitmap(rawInfo);
        codec.GetPixels(rawInfo, raw.GetPixels());
        var pixel = raw.GetPixel(12, 8);
        Assert.True(TestImages.Distance(pixel, SrgbColor) <= 8, $"Expected ~{SrgbColor}, got {pixel}");
    }

    [Fact]
    public void Operations_KeepSrgbColorSpaceOnEveryIntermediate()
    {
        var data = CreateTaggedImage("p3", SKEncodedImageFormat.Png, out _);
        var seen = new List<SKColorSpace?>();

        using var result = LegioImageBuilder.Load(data)
            .Apply(Track)
            .Crop(2, 2, 40, 28)
            .Apply(Track)
            .Rotate(90)
            .Apply(Track)
            .Flip()
            .Apply(Track)
            .Resize(20, 20, LegioScaleMode.Pad)
            .Apply(Track)
            .Fill(10, 12)
            .Apply(Track)
            .Blur(2f)
            .Apply(Track)
            .Grayscale()
            .Sharpen()
            .Brightness(10)
            .ToBitmap();

        seen.Add(result.ColorSpace);
        Assert.All(seen, colorSpace => Assert.True(colorSpace?.IsSrgb ?? false));
        return;

        SKBitmap Track(SKBitmap bitmap)
        {
            seen.Add(bitmap.ColorSpace);
            return bitmap;
        }
    }

    [Fact]
    public void ImageSaver_ConvertsNonSrgbBitmap()
    {
        var info = new SKImageInfo(8, 8, SKColorType.Rgba8888, SKAlphaType.Opaque, CreateColorSpace("p3"));
        using var bitmap = new SKBitmap(info);
        bitmap.Erase(SrgbColor);

        var png = ImageSaver.SaveBitmap(bitmap, LegioImageFormat.Png);

        using var codec = SKCodec.Create(new MemoryStream(png));
        Assert.True(codec.Info.ColorSpace == null || codec.Info.ColorSpace.IsSrgb);
        using var decoded = TestImages.Decode(png);
        Assert.True(TestImages.Distance(decoded.GetPixel(4, 4), SrgbColor) <= 4, decoded.GetPixel(4, 4).ToString());
    }
}
