using LegioSoft.Imaging.Core.Classes;
using LegioSoft.Imaging.Core.Enums;
using SkiaSharp;
using Xunit;

namespace LegioSoft.Imaging.Skia.Tests;

public class BuilderApiTests
{
    private static byte[] Png(int width = 40, int height = 20)
    {
        using var bitmap = TestImages.CreateQuadrants(width, height);
        return TestImages.Encode(bitmap, SKEncodedImageFormat.Png);
    }

    private static byte[] Jpeg(int width = 40, int height = 20)
    {
        using var bitmap = TestImages.CreateQuadrants(width, height);
        return TestImages.Encode(bitmap, SKEncodedImageFormat.Jpeg);
    }

    [Fact]
    public void Apply_NewBitmap_DisposesInput()
    {
        SKBitmap? input = null;

        using var result = LegioImageBuilder.Load(Png())
            .Apply(bitmap =>
            {
                input = bitmap;
                return bitmap.Copy();
            })
            .ToBitmap();

        Assert.NotNull(input);
        Assert.Equal(IntPtr.Zero, input!.Handle);
        Assert.NotEqual(IntPtr.Zero, result.Handle);
        Assert.Equal(40, result.Width);
    }

    [Fact]
    public void Apply_SameInstance_IsNotDisposed()
    {
        using var result = LegioImageBuilder.Load(Png())
            .Apply(bitmap =>
            {
                bitmap.Erase(SKColors.Magenta);
                return bitmap;
            })
            .Resize(20, 10, LegioScaleMode.Stretch)
            .ToBitmap();

        Assert.Equal(SKColors.Magenta, result.GetPixel(10, 5));
    }

    [Fact]
    public void Apply_RunsInChainOrder()
    {
        var sizes = new List<(int, int)>();

        using var result = LegioImageBuilder.Load(Png())
            .Rotate(90)
            .Apply(bitmap =>
            {
                sizes.Add((bitmap.Width, bitmap.Height));
                return bitmap;
            })
            .ToBitmap();

        Assert.Equal([(20, 40)], sizes);
    }

    [Fact]
    public void Apply_ReturningNull_Throws()
    {
        var builder = LegioImageBuilder.Load(Png()).Apply(_ => null!);

        Assert.Throws<InvalidOperationException>(() => builder.SaveAs(LegioImageFormat.Png));
    }

    [Fact]
    public void Apply_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => LegioImageBuilder.Load(Png()).Apply(null!));
    }

    [Fact]
    public void ToBitmap_ReturnsProcessedSrgbBitmap()
    {
        using var bitmap = LegioImageBuilder.Load(Jpeg(400, 200)).Fill(64, 48).ToBitmap();

        Assert.Equal(64, bitmap.Width);
        Assert.Equal(48, bitmap.Height);
        Assert.True(bitmap.ColorSpace?.IsSrgb ?? false);
        Assert.Equal(SKAlphaType.Opaque, bitmap.AlphaType);
    }

    [Fact]
    public void ToImage_ReturnsProcessedImage()
    {
        using var image = LegioImageBuilder.Load(Png()).Rotate(90).ToImage();

        Assert.Equal(20, image.Width);
        Assert.Equal(40, image.Height);
        using var pixmap = image.PeekPixels();
        Assert.NotNull(pixmap);
    }

    [Fact]
    public void Builder_CanRunTwice()
    {
        var builder = LegioImageBuilder.Load(Jpeg(400, 200)).Fill(50, 50).Blur(3f);

        var first = builder.SaveAs(LegioImageFormat.Png);
        var second = builder.SaveAs(LegioImageFormat.Png);

        Assert.Equal(first, second);
    }

    [Theory]
    [InlineData(".png", LegioImageFormat.Png)]
    [InlineData(".PNG", LegioImageFormat.Png)]
    [InlineData(".jpg", LegioImageFormat.Jpeg)]
    [InlineData(".jpeg", LegioImageFormat.Jpeg)]
    [InlineData(".webp", LegioImageFormat.WebP)]
    public void Save_WithoutFormat_UsesFileExtension(string extension, LegioImageFormat expected)
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"save-ext-{Guid.NewGuid():N}{extension}");
        try
        {
            var input = expected == LegioImageFormat.Png ? Jpeg() : Png();
            LegioImageBuilder.Load(input).Save(path);

            Assert.Equal(expected, FormatDetector.DetectFormat(File.ReadAllBytes(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Save_UnknownExtension_FallsBackToInputFormat()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"save-ext-{Guid.NewGuid():N}.img");
        try
        {
            LegioImageBuilder.Load(Jpeg()).Save(path);

            Assert.Equal(LegioImageFormat.Jpeg, FormatDetector.DetectFormat(File.ReadAllBytes(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Save_ExplicitFormat_OverridesExtension()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"save-ext-{Guid.NewGuid():N}.jpg");
        try
        {
            LegioImageBuilder.Load(Jpeg()).Save(path, LegioImageFormat.Png);

            Assert.Equal(LegioImageFormat.Png, FormatDetector.DetectFormat(File.ReadAllBytes(path)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Crop_CopiesExactPixels()
    {
        using var source = TestImages.CreateDetailed(50, 40);
        var png = TestImages.Encode(source, SKEncodedImageFormat.Png);

        using var cropped = LegioImageBuilder.Load(png).Crop(7, 5, 20, 30).ToBitmap();
        using var full = LegioImageBuilder.Load(png).ToBitmap();

        Assert.Equal(20, cropped.Width);
        Assert.Equal(30, cropped.Height);
        for (var y = 0; y < 30; y++)
        for (var x = 0; x < 20; x++)
            Assert.Equal(full.GetPixel(x + 7, y + 5), cropped.GetPixel(x, y));
    }
}
