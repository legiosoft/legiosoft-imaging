# Installation

## Packages

### LegioSoft.Imaging.WebP

```bash
dotnet add package LegioSoft.Imaging.Core
dotnet add package LegioSoft.Imaging.WebP
```

WebP encoding/decoding using native libwebp 1.6.0.

### LegioSoft.Imaging.Skia

```bash
dotnet add package LegioSoft.Imaging.Skia
```

Full image processing with SkiaSharp 3.119.2.

### LegioSoft.Imaging.Core

```bash
dotnet add package LegioSoft.Imaging.Core
```

Core interfaces and types. No dependencies.

### LegioSoft.Imaging.SVG

SVG parsing and rendering to `SKBitmap` with SkiaSharp 3.119.2. Not published to NuGet yet and not part of
`LegioSoft.sln`; build or pack `src/LegioSoft.Imaging.SVG` directly.

There is no all-in-one `LegioSoft.Imaging` package; reference the packages you need.

## Platform Support

| Platform | .NET 6.0+ |
|----------|-----------|
| Windows x64 | ✅ |
| Windows ARM64 | ✅ |
| Linux x64 | ✅ |
| Linux ARM64 | ✅ |
| macOS x64 | ✅ |
| macOS ARM64 | ✅ |

## Choosing a Package

| Need | Package |
|------|---------|
| WebP only | LegioSoft.Imaging.WebP |
| Full processing | LegioSoft.Imaging.Skia |
| Core types | LegioSoft.Imaging.Core |
