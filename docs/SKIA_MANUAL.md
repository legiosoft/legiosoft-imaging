# LegioSoft.Imaging.Skia

Full-featured image processing library built on SkiaSharp. Provides a fluent builder API for resize (fit, fill/cover, pad/contain, stretch), crop, EXIF auto-orientation, rotate, flip, blur and other filters, with color-managed (sRGB) output.

## Installation

```bash
dotnet add package LegioSoft.Imaging.Skia
```

## Features

- **Fluent Builder API** - Chain operations; nothing is decoded until you save
- **Resize** - Fit, Fill (cover + crop, with anchor), Pad (contain, with background), Stretch; to width/height; scale factor
- **Fast decoding** - JPEG/WebP photos are decoded directly at a reduced size when the chain starts with a resize
- **EXIF orientation** - `AutoOrient()` handles all 8 orientations (including mirrored); `GetInfo()` reports orientation and upright size
- **Color management** - Wide-gamut photos (Display P3, Adobe RGB) are converted to sRGB instead of losing their profile
- **Crop / Transform** - Crop, rotate (90/180/270, pixel-exact), flip
- **Filters** - Gaussian blur (sigma 0.1-250, clamped edges, fast path for large sigmas), grayscale, sepia, sharpen
- **Color Adjustments** - Brightness, contrast, invert
- **Formats** - Input: PNG, JPEG, WebP | Output: PNG, JPEG, WebP
- **JPEG transparency** - Transparent areas are flattened onto white (or your `Background`) instead of black
- **Escape hatch** - `Apply(...)` for custom SkiaSharp steps, `ToBitmap()` / `ToImage()` without encoding
- **Memory Efficient** - Intermediate bitmaps are disposed automatically
- **Secure** - Dimension (16K x 16K) and memory (512 MB) limits, parameter validation

## Quick Start

```csharp
using LegioSoft.Imaging.Core.Enums;
using LegioSoft.Imaging.Skia;

// Upright, within a 1280 px box, JPEG
LegioImageBuilder.Load("photo.jpg")
    .AutoOrient()
    .Fit(1280, 1280)
    .Save("display.jpg", quality: 85);

// Square avatar
byte[] avatar = LegioImageBuilder.Load(bytes)
    .Fill(640, 640)
    .SaveAs(LegioImageFormat.Jpeg, 86);
```

## Load Images

```csharp
LegioImageBuilder.Load("image.jpg");                    // file
LegioImageBuilder.Load(File.ReadAllBytes("image.jpg")); // bytes
LegioImageBuilder.Load(stream);                         // stream (read into memory)

// Metadata from the header only (no pixel decoding)
var info = LegioImageBuilder.Load(bytes).GetInfo();
// info.Width, info.Height       stored size
// info.Orientation              EXIF orientation (LegioImageOrientation, TopLeft when untagged)
// info.UprightWidth/Height      size once the orientation is applied
// info.Format, info.HasAlpha, info.ByteSize
```

## Resize

```csharp
.Resize(800, 600)                          // Fit (default mode)
.Resize(800, 600, LegioScaleMode.Fit)      // within 800x600, keeps aspect ratio
.Resize(800, 600, LegioScaleMode.Fill)     // exactly 800x600: cover, then crop the overflow (centered)
.Resize(800, 600, LegioScaleMode.Pad)      // exactly 800x600: fit, then center on a transparent canvas
.Resize(800, 600, LegioScaleMode.Stretch)  // exactly 800x600, aspect ratio ignored

// Dedicated methods with all options
.Fit(1280, 1280)                               // enlarges smaller images (like ImageSharp ResizeMode.Max)
.Fit(1280, 1280, allowUpscale: false)          // only ever shrinks
.Fill(640, 640)                                // cover + center crop
.Fill(640, 640, LegioAnchor.Top)               // keep the top (e.g. portraits)
.Pad(1280, 1280, SKColor.Parse("F7FBF8"))      // contain on a colored canvas
.Pad(1280, 1280)                               // transparent canvas (white when saved as JPEG)
.Resize(800, 600, LegioScaleMode.Pad, LegioResizeQuality.High, LegioAnchor.Bottom,
        background: SKColors.Black, allowUpscale: false)

// Keep aspect ratio
.ResizeToWidth(1200)
.ResizeToHeight(800)
.Scale(0.5)
```

| Mode | Output size | Aspect ratio | Notes |
|------|-------------|--------------|-------|
| Fit | at most width x height | kept | enlarges smaller images unless `allowUpscale: false` |
| Fill | exactly width x height | kept | crops the overflow; `LegioAnchor` picks the kept part |
| Pad | exactly width x height | kept | letterboxes on `background` (default transparent); anchor places the image |
| Stretch | exactly width x height | ignored | |

**Quality levels** (`LegioResizeQuality`):

| Level | Sampling |
|-------|----------|
| Low | single bilinear pass (fastest, aliases on strong reductions) |
| Medium | bilinear with mipmaps (fast, slightly soft) |
| High (default) | exact 2:1 box halving while the reduction is above 2x, then Mitchell cubic (Catmull-Rom when enlarging) |
| Maximum | currently the same as High |

The default (High) keeps strong reductions sharp with little aliasing (one-pixel stripes reduce to an even gray at any size), so there is no need to pick Medium for large reductions. The final cubic step (at most 2x) can still alias very fine patterns slightly.

## EXIF Orientation

Camera and phone photos often store pixels sideways plus an EXIF orientation tag. By default the builder processes images **as stored**. Call `AutoOrient()` - as the first operation - to make them upright:

```csharp
LegioImageBuilder.Load(idDocumentBytes)
    .AutoOrient()           // all 8 EXIF orientations, including mirrored ones
    .Fit(800, 800)
    .SaveAs(LegioImageFormat.Jpeg, 75);
```

AutoOrient runs at its position in the chain, so coordinates passed to later operations (for example `Crop`) refer to the upright image (`info.UprightWidth` x `info.UprightHeight`). Output files never carry EXIF, so the result looks the same in every viewer.

The orientation is read from JPEG and WebP EXIF data. PNG `eXIf` chunks are ignored (SkiaSharp does not report them), so PNGs are always treated as upright.

## Crop, Rotate, Flip

```csharp
.Crop(x: 100, y: 100, width: 400, height: 400)   // must lie inside the image
.Rotate(90)                                     // clockwise; 0, 90, 180, 270
.Flip(horizontal: true, vertical: false)
```

Rotations and flips are pixel-exact.

## Filters

```csharp
.Blur(42f)        // Gaussian sigma in pixels, 0.1-250
.Blur(5)          // int overload: same as Blur(5f), range 1-100, default 5
.Grayscale()
.Sepia()
.Sharpen(50)      // amount 0-100, default 50
```

The blur value is the Gaussian **sigma** (standard deviation); the visible blur reaches about 3 x sigma. Edges are clamped, so they do not fade to transparent or black. Sigmas of 16 and above are computed on a reduced copy and enlarged again: visually identical to a full-resolution blur (mean difference below one 8-bit level for sigma 42), but much cheaper. A heavy privacy blur is e.g. `.Pad(1280, 1280, background).Blur(42f)`.

## Color Adjustments

```csharp
.Brightness(30)   // -255 to 255
.Contrast(20)     // -100 to 100
.Invert()
```

## Custom Steps and Raw Results

```csharp
// Run your own SkiaSharp code inside the chain
builder.Apply(bitmap =>
{
    using var canvas = new SKCanvas(bitmap);
    using var paint = new SKPaint { Color = SKColors.Red };
    canvas.DrawRect(0, 0, 20, 20, paint);
    return bitmap;              // same instance: kept
});

builder.Apply(bitmap => MakeNewBitmap(bitmap));   // new instance: the builder disposes the input

// Get the processed result without encoding (no PNG round-trip)
using SKBitmap bitmap = builder.ToBitmap();      // caller owns and disposes
using SKImage image = builder.ToImage();         // caller owns and disposes
```

Ownership rule for `Apply`: the builder owns the bitmap passed in and disposes it after the call unless the function returns that same instance; the returned bitmap becomes owned by the builder. The callback must return a bitmap. The pipeline starts with a 32-bit sRGB bitmap, with premultiplied alpha or opaque pixels.

## Colors

- Images are decoded into **sRGB**. Embedded ICC profiles (Display P3 from iPhones, Adobe RGB, ...) are converted, so colors stay correct.
- Built-in operations preserve the working color space. A bitmap supplied by `Apply` can carry a different color space through later operations and into `ToBitmap()` or `ToImage()`. Encoding converts the result to sRGB.
- Output is sRGB without an embedded ICC profile (untagged means sRGB everywhere; saves about 0.5 KB per file).

## Save

```csharp
.Save("output.jpg")                              // format from the extension (.jpg/.jpeg, .png, .webp)
.Save("output.img")                              // unknown extension: original format
.Save("output.png", LegioImageFormat.Png)        // explicit format wins
.Save("output.jpg", quality: 90)

byte[] data = builder.SaveAs(LegioImageFormat.Jpeg, 90);
using Stream stream = builder.SaveAsStream(LegioImageFormat.Png);

// JPEG has no transparency: transparent areas are flattened onto white by default
builder.Background(SKColors.Black).SaveAs(LegioImageFormat.Jpeg);
```

`Quality(int)` sets the default quality (0-100, default 90). PNG is always lossless. Output never contains EXIF/XMP metadata.

Every terminal call (`Save`, `SaveAs`, `SaveAsStream`, `ToBitmap`, `ToImage`) runs the whole chain again, so one builder can produce several outputs.

## Performance

When the chain starts with `AutoOrient`/`Rotate`/`Flip` steps, one `Crop` and/or a resize, that part runs as a single step:

- JPEG and WebP images can be decoded directly at the smallest codec-supported size that covers the resize output. JPEG supports scale factors in eighths. A 12 MP phone photo resized to 640 px can be decoded at 1/4 size. The builder uses the full decode if the codec cannot produce the chosen size or a crop edge would split a reduced pixel.
- The crop and resize are mapped back to the stored orientation, so only the needed region is resampled and the rotation runs on the small result. With rotate/orient + crop and no resize, only the crop is copied and rotated.
- A crop followed by a resize is one resampling pass that never samples outside the crop.

Put the resize first to benefit:

```csharp
// Crop and resize in one pass, with reduced decoding when the crop aligns
LegioImageBuilder.Load(photo).AutoOrient().Crop(x, y, size, size).Resize(1080, 1080, LegioScaleMode.Stretch)

// Slower: the grayscale runs on the full-size image
LegioImageBuilder.Load(photo).Grayscale().Fit(640, 640)
```

## Common Patterns

### Thumbnail

```csharp
LegioImageBuilder.Load("photo.jpg")
    .Fill(200, 200)
    .Quality(80)
    .Save("thumbnail.jpg");
```

### Profile Picture Derivatives

```csharp
var background = SKColor.Parse("F7FBF8");
byte[] thumb   = LegioImageBuilder.Load(bytes).Fill(640, 640).SaveAs(LegioImageFormat.Jpeg, 86);
byte[] display = LegioImageBuilder.Load(bytes).Pad(1280, 1280, background).SaveAs(LegioImageFormat.Jpeg, 88);
byte[] blurred = LegioImageBuilder.Load(bytes).Pad(1280, 1280, background).Blur(42f).SaveAs(LegioImageFormat.Jpeg, 82);
```

### User-Chosen Square Crop

```csharp
byte[] cropped = LegioImageBuilder.Load(bytes)
    .Rotate(rotation)
    .Crop(x, y, size, size)
    .Resize(1080, 1080, LegioScaleMode.Stretch)
    .SaveAs(LegioImageFormat.Jpeg, 90);
```

### WebP Optimization

```csharp
var data = LegioImageBuilder.Load("large.jpg")
    .AutoOrient()
    .Fit(1920, 1920, allowUpscale: false)
    .SaveAs(LegioImageFormat.WebP, 85);
```

## Supported Formats

**Input**: PNG, JPEG, WebP

**Output**: PNG, JPEG, WebP

| Format | Type | Best For |
|--------|------|----------|
| PNG | Lossless | Graphics, screenshots, images with transparency |
| JPEG | Lossy | Photographs |
| WebP | Lossy/Lossless | Modern web images, better compression than JPEG |

## Parameter Ranges

| Parameter | Range | Default |
|-----------|-------|---------|
| Quality | 0-100 | 90 |
| Blur sigma (`Blur(float)`) | 0.1-250 | - |
| Blur radius (`Blur(int)`, same scale) | 1-100 | 5 |
| Sharpen amount | 0-100 | 50 |
| Brightness | -255 to 255 | 0 |
| Contrast | -100 to 100 | 0 |
| Rotation | 0, 90, 180, 270 | - |

## Size Limits

The library never allocates a bitmap larger than 16,384 pixels on a side or 512 MB (input or output); exceeding it throws `InvalidOperationException`. To reject large uploads cheaply, before any pixels are decoded, pass limits to `Load`:

```csharp
var limits = new LegioImageLimits { MaxWidth = 8000, MaxHeight = 8000, MaxMegapixels = 40 };
var builder = LegioImageBuilder.Load(upload, limits);   // reads only the header; throws if too large
```

## Exceptions

| Exception | When |
|-----------|------|
| `ArgumentNullException` | null data, stream, limits or callback |
| `ArgumentException` | invalid parameters (non-positive sizes, out-of-range blur/quality/brightness, a crop outside the image - thrown when the chain runs), empty data |
| `NotSupportedException` | data that is not a recognized image format (on `Load`), or saving as BMP/GIF |
| `InvalidOperationException` | an image that cannot be decoded, exceeds the size limits or `LegioImageLimits`, cannot be allocated or encoded, or an `Apply` callback that returns null |
| `FileNotFoundException` | `Load(path)` with a missing file |

`Save(path)` finishes processing and encoding before opening the destination. An I/O failure during the write can still leave a partial file.

Decoding throws `InvalidOperationException` when Skia reports incomplete or corrupt input. JPEG decoding also checks that the compressed data is large enough for the declared dimensions. Skia can still accept some damaged files, such as a PNG missing its end chunk or a truncated JPEG with an end marker and enough remaining data to pass the size check. `GetInfo()` and `Load(..., limits)` read image headers. The JPEG data check runs when decoding pixels.

## Upgrading from 1.0.x

### Breaking change: `Resize` honors its mode, and the default mode is Fit

In 1.0.x `Resize(w, h, mode)` ignored `mode` and always stretched to exactly w x h. Now:

- `Resize(800, 600)` (default mode `Fit`) keeps the aspect ratio and may return e.g. 800x450.
- `Resize(w, h, LegioScaleMode.Fill)` crops and `LegioScaleMode.Pad` letterboxes.
- To keep the 1.0.x result, pass `LegioScaleMode.Stretch` explicitly.

### Other behaviour changes

- `Blur` edges are clamped instead of fading out, and `Blur(int)` accepts 1-100 (was 1-20).
- Images are converted to sRGB on decode; JPEG output of transparent images is white underneath instead of black.
- `Save(path)` without a format uses the file extension.
- Work-arounds for missing features (cover/contain math, PNG round-trips to get a bitmap, manual EXIF rotation, hand-written privacy blur) can be replaced with `Fill`, `Pad`, `ToBitmap`, `AutoOrient` and `Blur(float)`.

## Platform Support

- Windows (x64)
- Linux (x64, ARM64)
- macOS (x64, ARM64)

## Dependencies

- .NET 6.0, 7.0, 8.0, 9.0, 10.0
- LegioSoft.Imaging.Core
- SkiaSharp 3.119.2 (with native assets for Windows, macOS and Linux)

## Documentation

- [Package README](../src/LegioSoft.Imaging.Skia/README.md) - Same content, shipped with the NuGet package
- [SkiaExample](../examples/SkiaExample) - Working code examples

## Security Features

- **Image validation** - Checks dimensions (max 16K x 16K) and memory limits (512MB)
- **Format detection** - Secure signature validation (via Core package)
- **Bounds checking** - Validates all operation parameters
- **Input validation** - Validates files, streams, and byte arrays before processing

## License

Apache License 2.0
