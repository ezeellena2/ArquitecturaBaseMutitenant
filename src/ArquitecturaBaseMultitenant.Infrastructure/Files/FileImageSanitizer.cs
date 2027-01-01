using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

/// <summary>Endereza, convierte a sRGB, achica de forma opcional y vuelve a codificar imágenes sin metadatos de cámara, de a una por copia.</summary>
internal static class FileImageSanitizer
{
    internal const int MaximumSide = 16_384;
    internal const int MaximumPixels = 32 * 1024 * 1024;
    private const int JpegQuality = 85;
    private static readonly SemaphoreSlim Slot = new(1, 1);

    internal static bool ValidImageSize(SKImageInfo info) =>
        info.Width is > 0 and <= MaximumSide && info.Height is > 0 and <= MaximumSide
        && (long)info.Width * info.Height <= MaximumPixels;

    internal static bool SwapAxes(SKEncodedOrigin origin) => origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
        or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

    internal static void Orient(SKCanvas canvas, int width, int height, SKEncodedOrigin origin)
    {
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Translate(width, 0); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.BottomRight: canvas.Translate(width, height); canvas.RotateDegrees(180); break;
            case SKEncodedOrigin.BottomLeft: canvas.Translate(0, height); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.RightTop: canvas.Translate(height, 0); canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: canvas.Translate(height, width); canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.LeftBottom: canvas.Translate(0, width); canvas.RotateDegrees(270); break;
        }
    }

    internal static async Task<FileContentInspection?> SanitizeAsync(
        Stream content,
        Stream destination,
        ImageSanitization options,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(options);
        ct.ThrowIfCancellationRequested();
        // Limpiar una imagen de 32 Mi px puede ocupar unos 390 MB: se procesa de a una por copia.
        await Slot.WaitAsync(ct);
        try
        {
            using var writer = new FileImageWriter(destination);
            var clean = SanitizeCore(content, writer, options, ct);
            // Va acá y no adentro, donde una falla cuenta como imagen dañada: un disco lleno es un error del servidor.
            writer.ThrowIfFailed();
            await destination.FlushAsync(ct);
            return clean;
        }
        finally
        {
            Slot.Release();
        }
    }

    private static FileContentInspection? SanitizeCore(
        Stream content,
        SKWStream writer,
        ImageSanitization options,
        CancellationToken ct)
    {
        var pngOrigin = PngOrientation.Read(content);
        content.Position = 0;
        try
        {
            using var input = new SKManagedStream(content, disposeManagedStream: false);
            using var codec = SKCodec.Create(input);
            if (codec is null || !AcceptsInput(codec, options)) return null;
            if (OutputFormat(codec.EncodedFormat) is not { } output) return null;

            var origin = codec.EncodedFormat == SKEncodedImageFormat.Png ? pngOrigin : codec.EncodedOrigin;
            var swap = SwapAxes(origin);
            var orientedWidth = swap ? codec.Info.Height : codec.Info.Width;
            var orientedHeight = swap ? codec.Info.Width : codec.Info.Height;
            var (targetWidth, targetHeight) = FitDimensions(orientedWidth, orientedHeight, options);
            var drawWidth = swap ? targetHeight : targetWidth;
            var drawHeight = swap ? targetWidth : targetHeight;

            var opaque = output.Format == SKEncodedImageFormat.Jpeg || codec.Info.AlphaType == SKAlphaType.Opaque;
            var needsTransform = origin != SKEncodedOrigin.TopLeft || targetWidth != orientedWidth || targetHeight != orientedHeight;
            var (decodeWidth, decodeHeight) = DecodeDimensions(codec, drawWidth, drawHeight);

            ct.ThrowIfCancellationRequested();
            using var srgb = SKColorSpace.CreateSrgb();
            using var decoded = new SKBitmap(new SKImageInfo(decodeWidth, decodeHeight, SKImageInfo.PlatformColorType,
                opaque ? SKAlphaType.Opaque : SKAlphaType.Premul, srgb));
            if (!Decode(codec, decoded)) return null;
            // Para abrir una imagen entrelazada Skia guarda hasta 256 MB más: se sueltan antes de reservar la enderezada.
            codec.Dispose();

            if (!needsTransform)
                return Encode(decoded, output.Format, output.MediaType, options, writer, ct);

            ct.ThrowIfCancellationRequested();
            using var transformed = Transform(decoded, targetWidth, targetHeight, drawWidth, drawHeight, origin);
            // Liberar la imagen decodificada antes de codificar evita mantener ambos buffers al mismo tiempo.
            decoded.Dispose();
            return Encode(transformed, output.Format, output.MediaType, options, writer, ct);
        }
        catch (Exception error) when (error is InvalidDataException or FormatException or ArgumentException or InvalidOperationException)
        {
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }

    private static bool AcceptsInput(SKCodec codec, ImageSanitization options)
    {
        var info = codec.Info;
        if (!ValidImageSize(info) || options.RequirePng && codec.EncodedFormat != SKEncodedImageFormat.Png) return false;
        if (options.MaxInputSide is { } limit && Math.Max(info.Width, info.Height) > limit) return false;
        if (options.MinSquareSide is not { } min) return true;
        return info.Width == info.Height && info.Width >= min
            && options.MaxWidth is { } side && options.MaxHeight == side && (long)side * side <= MaximumPixels;
    }

    private static (SKEncodedImageFormat Format, string MediaType)? OutputFormat(SKEncodedImageFormat input) => input switch
    {
        SKEncodedImageFormat.Jpeg => (SKEncodedImageFormat.Jpeg, FileMediaTypes.Jpeg),
        SKEncodedImageFormat.Png => (SKEncodedImageFormat.Png, FileMediaTypes.Png),
        SKEncodedImageFormat.Webp => (SKEncodedImageFormat.Png, FileMediaTypes.Png),
        _ => null,
    };

    private static (int Width, int Height) FitDimensions(int width, int height, ImageSanitization options)
    {
        if (options.MinSquareSide is not null && options.MaxWidth is { } side) return (side, side);
        var scale = 1d;
        if (options.MaxWidth is { } maxWidth && width > maxWidth)
            scale = Math.Min(scale, maxWidth / (double)width);
        if (options.MaxHeight is { } maxHeight && height > maxHeight)
            scale = Math.Min(scale, maxHeight / (double)height);
        if (scale >= 1d) return (width, height);

        var scaledWidth = Math.Max(1, (int)Math.Round(width * scale, MidpointRounding.AwayFromZero));
        var scaledHeight = Math.Max(1, (int)Math.Round(height * scale, MidpointRounding.AwayFromZero));
        if (options.MaxWidth is { } boundWidth) scaledWidth = Math.Min(scaledWidth, boundWidth);
        if (options.MaxHeight is { } boundHeight) scaledHeight = Math.Min(scaledHeight, boundHeight);
        return (scaledWidth, scaledHeight);
    }

    private static (int Width, int Height) DecodeDimensions(SKCodec codec, int drawWidth, int drawHeight)
    {
        var width = codec.Info.Width;
        var height = codec.Info.Height;
        if (drawWidth >= width && drawHeight >= height) return (width, height);

        var desiredScale = Math.Max(drawWidth / (float)width, drawHeight / (float)height);
        var scaled = codec.GetScaledDimensions(Math.Min(1f, desiredScale));
        return scaled.Width >= drawWidth && scaled.Height >= drawHeight ? (scaled.Width, scaled.Height) : (width, height);
    }

    // Si un PNG anota un color como transparente (tRNS) y hay que convertir los demás, Skia deja ese color debajo de lo transparente y al
    // achicar asoma como un borde claro. Por eso primero se decodifica tal cual y después se aplica la transparencia, en el mismo búfer.
    // Así tampoco se guarda lo que alguien borró con goma, que sigue escondido ahí abajo.
    private static bool Decode(SKCodec codec, SKBitmap target)
    {
        var space = ShowsColorsAsTheyAre(codec) ? codec.Info.ColorSpace : target.ColorSpace;
        if (target.AlphaType == SKAlphaType.Opaque)
            return codec.GetPixels(target.Info.WithColorSpace(space), target.GetPixels()) == SKCodecResult.Success;

        using var raw = new SKPixmap(target.Info.WithAlphaType(SKAlphaType.Unpremul), target.GetPixels(), target.RowBytes);
        return codec.GetPixels(raw.Info.WithColorSpace(space), raw.GetPixels()) == SKCodecResult.Success
            && raw.ReadPixels(target.Info, target.GetPixels(), target.RowBytes);
    }

    // Un PNG puede anotar solo su gamma. Si anda cerca de 2,2, los navegadores muestran los colores tal cual, y convertirlos oscurecería los
    // tonos bajos: un gris 20 pasaría a 12.
    private static bool ShowsColorsAsTheyAre(SKCodec codec) =>
        codec.EncodedFormat == SKEncodedImageFormat.Png && codec.Info.ColorSpace is { } space
        && space.GetNumericalTransferFunction(out var curve) && curve is { A: 1, B: 0, C: 0, D: 0, E: 0, F: 0 }
        && Math.Abs(curve.G - 2.2f) <= 0.1f && space.ToColorSpaceXyz(out var gamut) && gamut.Equals(SKColorSpaceXyz.Srgb);

    private static SKBitmap Transform(
        SKBitmap source,
        int targetWidth,
        int targetHeight,
        int drawWidth,
        int drawHeight,
        SKEncodedOrigin origin)
    {
        var target = new SKBitmap(source.Info.WithSize(targetWidth, targetHeight));
        try
        {
            using var canvas = new SKCanvas(target);
            canvas.Clear(source.AlphaType == SKAlphaType.Opaque ? SKColors.White : SKColors.Transparent);
            Orient(canvas, drawWidth, drawHeight, origin);
            using var pixels = source.PeekPixels();
            using var image = SKImage.FromPixels(pixels);
            using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
            var sampling = drawWidth < source.Width || drawHeight < source.Height
                ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)
                : new SKSamplingOptions(SKFilterMode.Nearest);
            canvas.DrawImage(image, new SKRect(0, 0, drawWidth, drawHeight), sampling, paint);
            return target;
        }
        catch
        {
            target.Dispose();
            throw;
        }
    }

    private static FileContentInspection? Encode(
        SKBitmap bitmap,
        SKEncodedImageFormat format,
        string mediaType,
        ImageSanitization options,
        SKWStream writer,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        // Los píxeles ya fueron convertidos a sRGB al decodificar; quitar el perfil evita escribir chunks iCCP/APP2.
        var stripped = bitmap.Info.WithColorSpace(null);
        using var pixmap = new SKPixmap(stripped, bitmap.GetPixels(), bitmap.RowBytes);
        var encoded = format switch
        {
            SKEncodedImageFormat.Jpeg => pixmap.Encode(writer, new SKJpegEncoderOptions(JpegQuality)),
            SKEncodedImageFormat.Png => pixmap.Encode(writer, SKPngEncoderOptions.Default),
            _ => false,
        };
        if (!encoded) return null;
        ct.ThrowIfCancellationRequested();
        return new FileContentInspection(mediaType, bitmap.Width, bitmap.Height)
        {
            RelativeLuminance = options.MeasureLuminance ? MeasureLuminance(bitmap) : null,
        };
    }

    // Ya en sRGB y al tamaño de salida. Ponderar por opacidad evita oscurecer un dibujo con márgenes transparentes.
    private static double MeasureLuminance(SKBitmap bitmap)
    {
        Span<float> linear = stackalloc float[256];
        var transfer = SKColorSpaceTransferFn.Srgb;
        for (var i = 0; i < linear.Length; i++) linear[i] = transfer.Transform(i / 255f);

        double light = 0;
        long opacity = 0;
        foreach (var pixel in bitmap.Pixels)
        {
            light += pixel.Alpha * (0.2126 * linear[pixel.Red] + 0.7152 * linear[pixel.Green] + 0.0722 * linear[pixel.Blue]);
            opacity += pixel.Alpha;
        }
        return opacity == 0 ? 0 : Math.Clamp(light / opacity, 0, 1);
    }
}
