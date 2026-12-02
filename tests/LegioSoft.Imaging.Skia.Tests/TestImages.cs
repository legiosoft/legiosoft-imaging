using SkiaSharp;

namespace LegioSoft.Imaging.Skia.Tests;

/// <summary>
/// Builds test images in memory (patterns, EXIF-tagged JPEGs, color-managed images).
/// </summary>
internal static class TestImages
{
    public static readonly SKColor Red = new(220, 30, 30);
    public static readonly SKColor Green = new(30, 200, 40);
    public static readonly SKColor Blue = new(30, 40, 220);
    public static readonly SKColor Yellow = new(240, 220, 20);

    public static string AssetPath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "TestAssets", fileName);

    /// <summary>
    /// Four solid quadrants: top-left red, top-right green, bottom-left blue, bottom-right yellow.
    /// </summary>
    public static SKBitmap CreateQuadrants(int width, int height)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint();
        paint.Color = Red;
        canvas.DrawRect(0, 0, width / 2f, height / 2f, paint);
        paint.Color = Green;
        canvas.DrawRect(width / 2f, 0, width / 2f, height / 2f, paint);
        paint.Color = Blue;
        canvas.DrawRect(0, height / 2f, width / 2f, height / 2f, paint);
        paint.Color = Yellow;
        canvas.DrawRect(width / 2f, height / 2f, width / 2f, height / 2f, paint);
        return bitmap;
    }

    /// <summary>
    /// Three vertical bands: left third red, middle third green, right third blue.
    /// </summary>
    public static SKBitmap CreateVerticalBands(int width, int height)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint();
        paint.Color = Red;
        canvas.DrawRect(0, 0, width / 3f, height, paint);
        paint.Color = Green;
        canvas.DrawRect(width / 3f, 0, width / 3f, height, paint);
        paint.Color = Blue;
        canvas.DrawRect(2 * width / 3f, 0, width - 2 * width / 3f, height, paint);
        return bitmap;
    }

    /// <summary>
    /// A photo-like image with gradients, shapes and fine detail.
    /// </summary>
    public static SKBitmap CreateDetailed(int width, int height)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        using var canvas = new SKCanvas(bitmap);
        using var shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(width, height),
            [new SKColor(20, 60, 160), new SKColor(240, 200, 120)], SKShaderTileMode.Clamp);
        using var paint = new SKPaint();
        paint.Shader = shader;
        canvas.DrawRect(0, 0, width, height, paint);
        paint.Shader = null;
        paint.IsAntialias = true;
        var random = new Random(42);
        for (var i = 0; i < 40; i++)
        {
            paint.Color = new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            canvas.DrawCircle(random.Next(width), random.Next(height), random.Next(5, Math.Max(6, width / 6)), paint);
        }

        return bitmap;
    }

    public static byte[] Encode(SKBitmap bitmap, SKEncodedImageFormat format, int quality = 95)
    {
        using var data = bitmap.Encode(format, quality);
        return data.ToArray();
    }

    public static SKBitmap Decode(byte[] data) =>
        SKBitmap.Decode(data) ?? throw new InvalidOperationException("Test image could not be decoded");

    /// <summary>
    /// Inserts an EXIF APP1 segment holding only the Orientation tag right after the JPEG SOI marker.
    /// </summary>
    public static byte[] WithExifOrientation(byte[] jpeg, int orientation)
    {
        if (jpeg.Length < 2 || jpeg[0] != 0xFF || jpeg[1] != 0xD8)
            throw new ArgumentException("Not a JPEG", nameof(jpeg));

        byte[] tiff =
        [
            (byte)'M', (byte)'M', 0x00, 0x2A, // big-endian TIFF header
            0x00, 0x00, 0x00, 0x08, // offset of IFD0
            0x00, 0x01, // one entry
            0x01, 0x12, // tag 0x0112 Orientation
            0x00, 0x03, // type SHORT
            0x00, 0x00, 0x00, 0x01, // count 1
            0x00, (byte)orientation, 0x00, 0x00, // value
            0x00, 0x00, 0x00, 0x00 // no next IFD
        ];
        byte[] exifHeader = [(byte)'E', (byte)'x', (byte)'i', (byte)'f', 0x00, 0x00];
        var segmentLength = 2 + exifHeader.Length + tiff.Length;

        using var output = new MemoryStream();
        output.Write(jpeg, 0, 2);
        output.Write([0xFF, 0xE1, (byte)(segmentLength >> 8), (byte)(segmentLength & 0xFF)]);
        output.Write(exifHeader);
        output.Write(tiff);
        output.Write(jpeg, 2, jpeg.Length - 2);
        return output.ToArray();
    }

    private static byte[] ExifTiff(int orientation) =>
    [
        (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08,
        0x00, 0x01, 0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, (byte)orientation, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00
    ];

    /// <summary>
    /// Rewraps a simple (VP8) WebP as an extended (VP8X) WebP with an EXIF chunk holding the orientation.
    /// </summary>
    public static byte[] WithWebPExifOrientation(byte[] webp, int width, int height, int orientation)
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

        var vp8X = new byte[10];
        vp8X[0] = 0x08; // EXIF present
        vp8X[4] = (byte)(width - 1);
        vp8X[5] = (byte)((width - 1) >> 8);
        vp8X[6] = (byte)((width - 1) >> 16);
        vp8X[7] = (byte)(height - 1);
        vp8X[8] = (byte)((height - 1) >> 8);
        vp8X[9] = (byte)((height - 1) >> 16);

        using var payload = new MemoryStream();
        payload.Write("WEBP"u8);
        payload.Write(Chunk("VP8X", vp8X));
        payload.Write(webp, 12, webp.Length - 12); // original image chunk(s)
        payload.Write(Chunk("EXIF", ExifTiff(orientation)));

        using var riff = new MemoryStream();
        riff.Write("RIFF"u8);
        riff.Write(BitConverter.GetBytes((int)payload.Length));
        riff.Write(payload.ToArray());
        return riff.ToArray();
    }

    /// <summary>
    /// Inserts a PNG eXIf chunk holding the orientation after IHDR.
    /// </summary>
    public static byte[] WithPngExifOrientation(byte[] png, int orientation)
    {
        static uint Crc(byte[] data)
        {
            var crc = 0xFFFFFFFFu;
            foreach (var b in data)
            {
                crc ^= b;
                for (var k = 0; k < 8; k++)
                    crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }

            return crc ^ 0xFFFFFFFFu;
        }

        var tiff = ExifTiff(orientation);
        var typeAndData = "eXIf"u8.ToArray().Concat(tiff).ToArray();
        const int afterHeader = 8 + 8 + 13 + 4; // signature + IHDR chunk

        using var output = new MemoryStream();
        output.Write(png, 0, afterHeader);
        output.Write([(byte)(tiff.Length >> 24), (byte)(tiff.Length >> 16), (byte)(tiff.Length >> 8), (byte)tiff.Length]);
        output.Write(typeAndData);
        var crc = Crc(typeAndData);
        output.Write([(byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc]);
        output.Write(png, afterHeader, png.Length - afterHeader);
        return output.ToArray();
    }

    /// <summary>
    /// One-pixel black/white vertical stripes (the worst case for aliasing).
    /// </summary>
    public static SKBitmap CreateStripes(int width, int height)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            bitmap.SetPixel(x, y, x % 2 == 0 ? SKColors.Black : SKColors.White);
        return bitmap;
    }

    /// <summary>
    /// Black left of <paramref name="edgeX"/>, white from it on.
    /// </summary>
    public static SKBitmap CreateVerticalEdge(int width, int height, int edgeX)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Opaque));
        bitmap.Erase(SKColors.White);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint();
        paint.Color = SKColors.Black;
        canvas.DrawRect(0, 0, edgeX, height, paint);
        return bitmap;
    }

    /// <summary>
    /// Position of a dark-to-light step along a row: the number of pixels that are dark, measured from the
    /// left (sub-pixel, from the gray levels).
    /// </summary>
    public static double EdgePositionInRow(SKBitmap bitmap, int y) =>
        Enumerable.Range(0, bitmap.Width).Sum(x => 1 - bitmap.GetPixel(x, y).Red / 255.0);

    /// <summary>
    /// Position of a dark-to-light step along a column, measured from the top.
    /// </summary>
    public static double EdgePositionInColumn(SKBitmap bitmap, int x) =>
        Enumerable.Range(0, bitmap.Height).Sum(y => 1 - bitmap.GetPixel(x, y).Red / 255.0);

    /// <summary>
    /// Returns the reference color closest to the given pixel.
    /// </summary>
    public static SKColor Classify(SKColor pixel, params SKColor[] palette) =>
        palette.OrderBy(color => Distance(color, pixel)).First();

    public static int Distance(SKColor a, SKColor b) =>
        Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue);

    /// <summary>
    /// Mean and maximum absolute per-channel difference between two same-sized bitmaps.
    /// </summary>
    public static (double Mean, int Max) Compare(SKBitmap a, SKBitmap b)
    {
        if (a.Width != b.Width || a.Height != b.Height)
            throw new ArgumentException($"Size mismatch: {a.Width}x{a.Height} vs {b.Width}x{b.Height}");

        long total = 0;
        var max = 0;
        for (var y = 0; y < a.Height; y++)
        {
            for (var x = 0; x < a.Width; x++)
            {
                var p = a.GetPixel(x, y);
                var q = b.GetPixel(x, y);
                var dr = Math.Abs(p.Red - q.Red);
                var dg = Math.Abs(p.Green - q.Green);
                var db = Math.Abs(p.Blue - q.Blue);
                total += dr + dg + db;
                max = Math.Max(max, Math.Max(dr, Math.Max(dg, db)));
            }
        }

        return ((double)total / (3L * a.Width * a.Height), max);
    }
}
