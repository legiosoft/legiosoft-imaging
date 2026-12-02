# LegioSoft.Imaging

Modular .NET image processing library.

## Installation

### WebP Only

```bash
dotnet add package LegioSoft.Imaging.Core
dotnet add package LegioSoft.Imaging.WebP
```

### Full Processing

```bash
dotnet add package LegioSoft.Imaging.Skia
```

There is no all-in-one `LegioSoft.Imaging` package (the meta package was removed and is not published);
reference the packages you need.

**Supported Frameworks**: .NET 6.0, 7.0, 8.0, 9.0, 10.0

## Skia Package

Full-featured image processing with fluent builder API. Complete guide: [Skia manual](docs/SKIA_MANUAL.md).

> **Breaking change in 1.1.0:** `Resize(w, h, mode)` now honors `mode`, and the default mode is `Fit`
> (keeps the aspect ratio). In 1.0.x every call stretched to exactly w x h; pass `LegioScaleMode.Stretch`
> to keep that behaviour. See [Upgrading from 1.0.x](docs/SKIA_MANUAL.md#upgrading-from-10x).

### Quick Start

```csharp
using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia;

// Load, process, save (format from the file extension)
LegioImageBuilder.Load("photo.jpg")
    .AutoOrient()
    .Fit(1920, 1080)
    .Save("output.jpg");

// Multiple operations
LegioImageBuilder.Load("image.png")
    .Fill(800, 800)
    .Rotate(90)
    .Grayscale()
    .Save("processed.jpg", LegioImageFormat.Jpeg, 90);
```

### Load

```csharp
// From file, bytes, or stream
LegioImageBuilder.Load("image.jpg")
LegioImageBuilder.Load(File.ReadAllBytes("image.jpg"))
LegioImageBuilder.Load(stream)

// Get metadata (header only)
var info = LegioImageBuilder.Load("image.jpg").GetInfo();
// info.Width, info.Height, info.Format, info.HasAlpha, info.ByteSize
// info.Orientation (EXIF), info.UprightWidth, info.UprightHeight
```

### Resize

```csharp
.Resize(800, 600)                          // Fit (default): within bounds, keeps aspect ratio
.Resize(800, 600, LegioScaleMode.Fill)     // exactly 800x600: cover + center crop
.Resize(800, 600, LegioScaleMode.Pad)      // exactly 800x600: fit + center on a transparent canvas
.Resize(800, 600, LegioScaleMode.Stretch)  // exactly 800x600, aspect ratio ignored

.Fit(1280, 1280, allowUpscale: false)      // only shrink (default true: smaller images are enlarged)
.Fill(640, 640, LegioAnchor.Top)           // choose the kept region
.Pad(1280, 1280, SKColor.Parse("F7FBF8"))  // background color

// Maintain aspect ratio
.ResizeToWidth(1200)
.ResizeToHeight(800)
.Scale(0.5)

// Resize quality
.Resize(800, 600, quality: LegioResizeQuality.High)
```

**Quality Levels**: Low (bilinear), Medium (mipmapped bilinear), High (default: exact 2:1 box halving + Mitchell cubic; sharp, little aliasing), Maximum (currently same as High)

When the chain starts with a resize (optionally after `AutoOrient`/`Rotate`/`Flip`/one `Crop`), JPEG and WebP images are decoded directly at a reduced size that is never smaller than the output.

### Orientation, Crop, Rotate, Flip

```csharp
.AutoOrient()                         // apply EXIF orientation (all 8 values); call it first
.Crop(100, 100, 400, 400)
.Rotate(90)                           // clockwise: 0, 90, 180, or 270
.Flip(horizontal: true, vertical: false)
```

Without `AutoOrient()` images are processed as stored. Orientation is read from JPEG and WebP EXIF; PNG `eXIf` is ignored.

### Limits

```csharp
// Reject oversized uploads from the header, before decoding
var builder = LegioImageBuilder.Load(upload, new LegioImageLimits { MaxMegapixels = 40 });
```

Independently, no bitmap larger than 16,384 px per side or 512 MB is ever allocated (`InvalidOperationException`).

### Filters & Color

```csharp
.Grayscale()
.Sepia()
.Blur(42f)        // Gaussian sigma 0.1-250 (clamped edges, fast path for large sigmas)
.Blur(5)          // int overload, same scale, 1-100, default 5
.Sharpen(50)      // Amount 0-100, default 50
.Brightness(30)   // Range -255 to 255
.Contrast(20)     // Range -100 to 100
.Invert()
```

### Custom Steps and Raw Output

```csharp
.Apply(bitmap => DoSomething(bitmap))   // SkiaSharp step; the input is disposed unless returned
using SKBitmap bitmap = builder.ToBitmap();
using SKImage image = builder.ToImage();
```

### Colors

Images are decoded into sRGB (Display P3 / Adobe RGB profiles are converted), stay sRGB through every
operation, and are written as sRGB without an ICC profile. JPEG output of transparent images is flattened
onto white, or onto `.Background(color)`.

### Quality

```csharp
.Quality(85)  // 0-100, default 90
```

**Recommended ranges:**
- JPEG: 70-85
- WebP: 80-90
- PNG: Always 100 (lossless)

### Save

```csharp
// Format from extension (.jpg/.jpeg, .png, .webp; otherwise the input format)
.Save("output.jpg")

// Specify format
.Save("output.png", LegioImageFormat.Png)

// With quality
.Save("output.jpg", LegioImageFormat.Jpeg, 90)

// As byte array
byte[] data = builder.SaveAs(LegioImageFormat.Jpeg, 90);

// As stream
using var stream = builder.SaveAsStream(LegioImageFormat.Png);
```

## WebP Package

### Building Native Libraries

For building libwebp native libraries for all platforms, see [Build Manual](docs/BUILD_WEBP.md).

**Quick Summary:**
- **Windows**: Built with Visual Studio Build Tools (x64)
- **Linux**: Built with Docker (x64, ARM64, glibc)
- **macOS**: Downloaded from Google releases (x64, ARM64)

### Encode

```csharp
using LegioSoft.Imaging.WebP;

// RGBA to WebP
byte[] rgbaData = new byte[width * height * 4];
byte[] webpData = WebPImage.Encode(rgbaData, width, height, 85);
File.WriteAllBytes("output.webp", webpData);

// RGB to WebP
byte[] rgbData = new byte[width * height * 3];
byte[] webpData = WebPImage.EncodeRGB(rgbData, width, height, 85);

// Lossless
byte[] webpData = WebPImage.EncodeLossless(rgbaData, width, height);

// Advanced options
var options = new WebPEncodeOptions
{
    Preset = WebPPreset.PHOTO,
    Quality = 85.0f,
    Method = 6,
    SnsStrength = 75,
    FilterStrength = 80
};
byte[] webpData = WebPImage.EncodeAdvanced(rgbaData, width, height, options);
```

### Decode

```csharp
// Decode to RGBA
byte[] webpData = File.ReadAllBytes("input.webp");
byte[] rgbaData = WebPImage.Decode(webpData);

// With colorspace
byte[] rgbData = WebPImage.Decode(webpData, WEBP_CSP_MODE.MODE_RGB);
byte[] bgraData = WebPImage.Decode(webpData, WEBP_CSP_MODE.MODE_BGRA);

// From file/stream
byte[] data = WebPImage.Decode("input.webp");
byte[] data = WebPImage.Decode(stream);
```

### Transform

```csharp
byte[] scaled = WebPImage.Scale(webpData, 400, 300);
byte[] cropped = WebPImage.Crop(webpData, 100, 100, 400, 300);
byte[] flipped = WebPImage.Flip(webpData);
```

### Info

```csharp
WebPInfo info = WebPImage.GetInfo(webpData);
// info.Width, info.Height, info.HasAlpha, info.HasAnimation

bool isValid = WebPImage.IsValidWebP(data);
string version = WebPImage.GetVersion(); // "1.6.0"
```

## Core Package

```csharp
using LegioSoft.Imaging.Core.Classes;

// Detect format by signature (PNG, JPEG, WebP, BMP, GIF)
var imageData = File.ReadAllBytes("image.jpg");
var format = FormatDetector.DetectFormat(imageData);
```

## Examples

### Thumbnail

```csharp
LegioImageBuilder.Load("photo.jpg")
    .ResizeToWidth(200)
    .Quality(80)
    .Save("thumb.jpg");
```

### Profile Picture

```csharp
LegioImageBuilder.Load("photo.jpg")
    .AutoOrient()
    .Fill(500, 500)
    .Brightness(10)
    .Contrast(15)
    .Save("profile.jpg", LegioImageFormat.Jpeg, 90);
```

### Web Optimization

```csharp
var data = LegioImageBuilder.Load("large.jpg")
    .ResizeToWidth(1920)
    .SaveAs(LegioImageFormat.WebP, 85);
File.WriteAllBytes("optimized.webp", data);
```

### Batch Process

```csharp
foreach (var file in Directory.GetFiles("input", "*.jpg"))
{
    var name = Path.GetFileNameWithoutExtension(file);
    LegioImageBuilder.Load(file)
        .Resize(1920, 1080, LegioScaleMode.Fit)
        .Quality(85)
        .Save($"output/{name}_resized.jpg");
}
```

## Packages

| Package | Depends on | Purpose |
|---------|------------|---------|
| LegioSoft.Imaging.Skia | Core, SkiaSharp 3.119.2 | Full image processing |
| LegioSoft.Imaging.WebP | Core, bundled native libwebp 1.6.0 | WebP encode/decode |
| LegioSoft.Imaging.Core | - | Interfaces and types |
| LegioSoft.Imaging.SVG | SkiaSharp 3.119.2 | SVG rendering (not published; not in `LegioSoft.sln`) |

There is no all-in-one `LegioSoft.Imaging` package.

## Formats

**Input**: PNG, JPEG, WebP

**Output**: PNG, JPEG, WebP

| Format | Type | Best For |
|--------|------|----------|
| PNG | Lossless | Graphics, screenshots, images with transparency |
| JPEG | Lossy | Photographs, photos |
| WebP | Lossy/Lossless | Modern web images, better compression than JPEG |

## Platforms

- Windows x64
- Linux x64, ARM64
- macOS x64, ARM64

## License

Apache License 2.0

## Repository

https://github.com/legiosoft/legiosoft-imaging
