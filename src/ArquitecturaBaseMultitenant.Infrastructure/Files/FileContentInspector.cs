using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

internal sealed class FileContentInspector(BoundedPdfReader pdf) : IFileContentInspector
{
    private const int MaximumSide = 16_384;
    private const int MaximumPixels = 32 * 1024 * 1024;
    private const int ThumbnailSide = 320;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public Task<FileContentInspection?> InspectAsync(Stream content, CancellationToken ct) => InspectAsync(content, preserveProtectedPdf: false, ct);

    public Task<FileContentInspection?> InspectForPrivateDocumentReviewAsync(Stream content, CancellationToken ct) =>
        InspectAsync(content, preserveProtectedPdf: true, ct);

    private async Task<FileContentInspection?> InspectAsync(Stream content, bool preserveProtectedPdf, CancellationToken ct)
    {
        content.Position = 0;
        if (content.Length == 0) return null;
        var header = new byte[32];
        var read = await content.ReadAtLeastAsync(header, (int)Math.Min(content.Length, header.Length), false, ct);
        if (read == 0) return null;
        content.Position = 0;
        try
        {
            if (FileSignaturePolicy.Matches(FileMediaTypes.Pdf, header.AsSpan(0, read)))
            {
                var result = await pdf.InspectAsync(content, ct);
                var accepted = result.Kind == PdfInspectionKind.Plain || preserveProtectedPdf &&
                    result.Kind is PdfInspectionKind.RequiresPassword or PdfInspectionKind.RestrictionsOnly or PdfInspectionKind.LimitExceeded;
                return accepted ? new FileContentInspection(FileMediaTypes.Pdf) : null;
            }
            var signature = header.AsSpan(0, read);
            if (MatchesImage(signature))
                return InspectImage(content);
            if (FileDocumentInspection.Recognizes(signature)) return FileDocumentInspection.Inspect(content, signature);
            if (FileAudioVideoInspection.Recognizes(signature)) return FileAudioVideoInspection.Inspect(content, signature);
            return InspectText(content);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or FormatException or ArgumentException or InvalidOperationException
            or System.Xml.XmlException)
        {
            return null;
        }
    }

    public Task<Stream?> CreateThumbnailAsync(Stream content, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        content.Position = 0;
        using var input = new SKManagedStream(content, false);
        using var codec = SKCodec.Create(input);
        if (codec is null || !ValidImageSize(codec.Info)) return Task.FromResult<Stream?>(null);
        var info = codec.Info;
        var size = codec.GetScaledDimensions(Math.Min(1f, ThumbnailSide / (float)Math.Max(info.Width, info.Height)));
        using var bitmap = new SKBitmap(new SKImageInfo(size.Width, size.Height));
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success) return Task.FromResult<Stream?>(null);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<Stream?>(RenderThumbnail(bitmap, info, codec.EncodedOrigin));
    }

    private static bool ValidImageSize(SKImageInfo info) =>
        info.Width is > 0 and <= MaximumSide && info.Height is > 0 and <= MaximumSide
        && (long)info.Width * info.Height <= MaximumPixels;

    private static bool MatchesImage(ReadOnlySpan<byte> header)
    {
        foreach (var type in FileMediaTypes.Images)
            if (FileSignaturePolicy.Matches(type, header)) return true;
        return false;
    }

    private static FileContentInspection? InspectImage(Stream content)
    {
        using var input = new SKManagedStream(content, false);
        using var codec = SKCodec.Create(input);
        if (codec is null || !ValidImageSize(codec.Info)) return null;
        var type = codec.EncodedFormat switch
        {
            SKEncodedImageFormat.Jpeg => FileMediaTypes.Jpeg,
            SKEncodedImageFormat.Png => FileMediaTypes.Png,
            SKEncodedImageFormat.Webp => FileMediaTypes.Webp,
            _ => null,
        };
        return type is null ? null : SwapAxes(codec.EncodedOrigin)
            ? new FileContentInspection(type, codec.Info.Height, codec.Info.Width)
            : new FileContentInspection(type, codec.Info.Width, codec.Info.Height);
    }

    private static FileContentInspection? InspectText(Stream content)
    {
        using var reader = new StreamReader(content, Utf8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var buffer = new char[4096];
        int read;
        while ((read = reader.Read(buffer)) != 0)
            if (buffer.AsSpan(0, read).Contains('\0')) return null;
        return new FileContentInspection(FileMediaTypes.PlainText);
    }

    private static bool SwapAxes(SKEncodedOrigin origin) => origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
        or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

    private static MemoryStream? RenderThumbnail(SKBitmap bitmap, SKImageInfo original, SKEncodedOrigin origin)
    {
        // El decoder puede redondear al escalado nativo más cercano. La miniatura conserva la proporción original.
        var scale = Math.Min(1d, ThumbnailSide / (double)Math.Max(original.Width, original.Height));
        var width = Math.Max(1, (int)Math.Round(original.Width * scale));
        var height = Math.Max(1, (int)Math.Round(original.Height * scale));
        var swap = SwapAxes(origin);
        using var surface = SKSurface.Create(new SKImageInfo(swap ? height : width, swap ? width : height));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        Orient(canvas, width, height, origin);
        canvas.DrawBitmap(bitmap, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear));
        using var image = surface.Snapshot();
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 75);
        return jpeg is null ? null : new MemoryStream(jpeg.ToArray(), writable: false);
    }

    private static void Orient(SKCanvas canvas, int width, int height, SKEncodedOrigin origin)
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
}
