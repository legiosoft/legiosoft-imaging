using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia.Core;
using SkiaSharp;
using Xunit;

namespace LegioSoft.Imaging.Skia.Tests;

public class LimitsAndSaveTests
{
    private static byte[] Png(int width, int height)
    {
        using var bitmap = TestImages.CreateQuadrants(width, height);
        return TestImages.Encode(bitmap, SKEncodedImageFormat.Png);
    }

    [Fact]
    public void Load_WithLimits_RejectsLargeImagesFromHeader()
    {
        var data = Png(300, 200);

        Assert.Throws<InvalidOperationException>(() =>
            LegioImageBuilder.Load(data, new LegioImageLimits { MaxWidth = 299 }));
        Assert.Throws<InvalidOperationException>(() =>
            LegioImageBuilder.Load(data, new LegioImageLimits { MaxHeight = 199 }));
        Assert.Throws<InvalidOperationException>(() =>
            LegioImageBuilder.Load(data, new LegioImageLimits { MaxPixels = 59_999 }));
        Assert.Throws<InvalidOperationException>(() =>
            LegioImageBuilder.Load(data, new LegioImageLimits { MaxMegapixels = 0.05 }));
    }

    [Fact]
    public void Load_WithLimits_AcceptsImagesWithinLimits()
    {
        var data = Png(300, 200);
        var limits = new LegioImageLimits { MaxWidth = 300, MaxHeight = 200, MaxPixels = 60_000 };

        using var result = LegioImageBuilder.Load(data, limits).Fit(30, 30).ToBitmap();
        using var fromStream = LegioImageBuilder.Load(new MemoryStream(data), limits).ToBitmap();

        Assert.Equal(30, result.Width);
        Assert.Equal(300, fromStream.Width);
        Assert.Equal(0.06, limits.MaxMegapixels, 6);
    }

    [Fact]
    public void Load_WithLimits_FromFile()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"limits-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, Png(100, 50));
        try
        {
            Assert.Throws<InvalidOperationException>(() =>
                LegioImageBuilder.Load(path, new LegioImageLimits { MaxWidth = 50 }));
            Assert.NotNull(LegioImageBuilder.Load(path, new LegioImageLimits { MaxWidth = 100 }));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Limits_InvalidValues_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LegioImageLimits { MaxWidth = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new LegioImageLimits { MaxHeight = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new LegioImageLimits { MaxPixels = 0 });
        Assert.Throws<ArgumentNullException>(() => LegioImageBuilder.Load(Png(10, 10), null!));
        Assert.Equal(16384, LegioImageLimits.Default.MaxWidth);
    }

    [Fact]
    public void Limits_Default_IsNotShared()
    {
        var limits = LegioImageLimits.Default;
        limits.MaxWidth = 10;
        limits.MaxPixels = 10;

        Assert.NotSame(limits, LegioImageLimits.Default);
        Assert.Equal(16384, LegioImageLimits.Default.MaxWidth);
        Assert.Equal(512L * 1024 * 1024 / 4, LegioImageLimits.Default.MaxPixels);
        Assert.NotNull(LegioImageBuilder.Load(Png(300, 200), LegioImageLimits.Default));
    }

    [Fact]
    public void BitmapFactory_OversizedOrUnallocatable_ThrowsInvalidOperationException()
    {
        Assert.Throws<InvalidOperationException>(() =>
            BitmapFactory.Allocate(new SKImageInfo(30000, 30000, SKImageInfo.PlatformColorType)));
        Assert.Throws<InvalidOperationException>(() =>
            BitmapFactory.Allocate(new SKImageInfo(16000, 16000, SKImageInfo.PlatformColorType)));
        Assert.Throws<InvalidOperationException>(() =>
            BitmapFactory.Allocate(new SKImageInfo(0, 10, SKImageInfo.PlatformColorType)));
    }

    [Fact]
    public void Save_UnsupportedFormat_DoesNotCreateFile()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"save-fail-{Guid.NewGuid():N}.bmp");

        Assert.Throws<NotSupportedException>(() => LegioImageBuilder.Load(Png(20, 10)).Save(path, LegioImageFormat.Bmp));

        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Save_ProcessingFailure_LeavesExistingFileUntouched()
    {
        var path = Path.Combine(Directory.GetCurrentDirectory(), $"save-keep-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(path, [1, 2, 3]);
        try
        {
            Assert.Throws<ArgumentException>(() =>
                LegioImageBuilder.Load(Png(20, 10)).Crop(15, 0, 10, 10).Save(path));

            Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Rotate_ThenCrop_WithoutResize_MatchesPlainOrder()
    {
        using var source = TestImages.CreateDetailed(300, 200);
        var png = TestImages.Encode(source, SKEncodedImageFormat.Png);

        using var fused = LegioImageBuilder.Load(png).Rotate(90).Flip().Crop(20, 30, 100, 150).ToBitmap();
        using var plain = LegioImageBuilder.Load(png).Apply(b => b).Rotate(90).Flip().Crop(20, 30, 100, 150).ToBitmap();

        Assert.Equal(100, fused.Width);
        Assert.Equal(150, fused.Height);
        Assert.Equal((0.0, 0), TestImages.Compare(plain, fused));
    }
}
