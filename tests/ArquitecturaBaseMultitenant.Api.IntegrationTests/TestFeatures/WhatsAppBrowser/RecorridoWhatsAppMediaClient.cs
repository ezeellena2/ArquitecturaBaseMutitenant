using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.Extensions.Hosting;
using PdfSharp.Pdf;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.WhatsAppBrowser;

/// <summary>Medios fijos del recorrido privado, conservados solo en memoria y asociados al número simulado.</summary>
public sealed class RecorridoWhatsAppMediaClient : IWhatsAppMediaClient
{
    private static readonly byte[] Photo = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAIAAAABCAIAAAB7QOjdAAAAD0lEQVR4nGN4YKDwwEABAAnXAmHOtsFRAAAAAElFTkSuQmCC");
    private static readonly byte[] PhotoAlt = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAACCAIAAAAW4yFwAAAAEElEQVR4nGNQSDjAoJBwAAAIyAKBGdbgRAAAAABJRU5ErkJggg==");
    // PNG de 500 × 108 con «Operación FTR-7341». No se ofrece como adjunto de una respuesta de formulario.
    private static readonly byte[] ReceiptPhoto = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAfQAAABsAQMAAACmWtJTAAAAAXNSR0IArs4c6QAAAARnQU1BAACxjwv8YQUAAAAGUExURQAAAP///6XZn90AAAAJcEhZcwAADsMAAA7DAcdvqGQAAAI0SURBVFjD7dmxbtswEAbgC1iASwFm7FCYr5CxQ1C+UkYPRkhBBfpaZD3kNVh06HpbOAhk76QYoGrJruEhBkouhiF8osT77wYbylULofn39RmuWJL8Ndu/Nt98880333zzN+bRXOSTnF0LBS1/OvgC8AiiFA+abok260Uf7/7ysVQeRu81+WHZO7Bz/3PmLXunSlzzAGbu9zNv2IMs3qZFnwXqsrB6OhkzaLpIXgryuOxlOuX5odNX1Rdn46If1KD2HRUN91SJaELpyncx82hH75a9zuoHFK+wo0o4FQYw32DmI38DC6veg3EShYcCMiQ6bjr1ylNB+gz2w6JPpkjyINg/gwgIqvJ8OKEUme/t53W/3cgORR93SoT4KB3lzcF0/oYfPqnh3u7W/bBRAc1v3OkuxCK7dPBjOMjr9LCSn8l/1JEzvjUv7PvKUzgl7Z+eTviQ2VNSt6aEUPrKc3OQl3jGA1CDQOWn8wNuTkWvgHjex2O/ERmeyXfxH7x7OPK6m3wIa57zw+9PKe3x2PsMXLfgQZ31cjz/BZ/1CU/9Q/VTk9fhUL83H23hEK977l/Ozy/y8S0/ladUkFfduqf5wfn1aIWf8qvmPplM8wNPzC/unzu0cOifylP/kAdxcn5y/wqqH/X42L+VH9hTW697mhqBbiHR+k92nB+29oq9U+uephbVDDXlb2um+VX5LNlHs+7LOCAuWs3flr90Nd9888033/x7+St/P79m+1v4/+A/938AwOQ7CstdM2sAAAAASUVORK5CYII=");
    private static readonly Lazy<byte[]> Document = new(() => CreatePdf());
    private static readonly Lazy<byte[]> Receipt = new(() => CreatePdf(RecorridoDocumentReader.ReceiptTitle));
    private static readonly Lazy<byte[]> Unclassified = new(() => CreatePdf(RecorridoDocumentReader.UnknownTitle));
    // Ogg Opus mono de 80 ms de silencio, generado con FFmpeg. La transcripción la provee la fixture Testing.
    private static readonly byte[] Audio = Convert.FromBase64String(
        "T2dnUwACAAAAAAAAAAB7rQdgAAAAAHqU4DYBE09wdXNIZWFkAQE4AUAfAAAAAABPZ2dTAAAAAAAAAAAAAHutB2ABAAAA5DLyZAE8T3B1c1RhZ3MMAAAATGF2ZjYzLjEuMTAwAQAAABwAAABlbmNvZGVyPUxhdmM2My4xLjEwMCBsaWJvcHVzT2dnUwAEOBAAAAAAAAB7rQdgAgAAAIC2dYwFBwYGBgYIC+Y7I6tgCAissw7GCAissw7GCAissw7GCAissw7G");
    private readonly ConcurrentDictionary<(string PhoneNumberId, string MediaId), FixtureMedia> _media = new();
    private long _nextId;

    public RecorridoWhatsAppMediaClient(IHostEnvironment environment)
    {
        if (!environment.IsEnvironment("Testing"))
            throw new InvalidOperationException("Simulated WhatsApp media requires Testing.");
    }

    internal static bool IsFixture(string name) =>
        name is "photo" or "photoAlt" or "document" or "badPhotoHash" or "unavailablePhoto";

    internal static async Task<bool> IsReceiptPhotoAsync(Stream content, CancellationToken ct)
    {
        // El byte adicional detecta contenido agregado incluso en un stream sin longitud conocida.
        var buffer = new byte[ReceiptPhoto.Length + 1];
        var count = await content.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        return buffer.AsSpan(0, count).SequenceEqual(ReceiptPhoto);
    }

    internal BrowserMedia Stage(string phoneNumberId, string fixture)
    {
        var (name, mimeType, content) = fixture switch
        {
            "photo" or "badPhotoHash" or "unavailablePhoto" => ("frente.png", FileMediaTypes.Png, Photo),
            "photoAlt" => ("detalle.png", FileMediaTypes.Png, PhotoAlt),
            "ftrReceipt" => ("comprobante-ftr.png", FileMediaTypes.Png, ReceiptPhoto),
            "document" => ("comprobante.pdf", FileMediaTypes.Pdf, Document.Value),
            "e25Receipt" => ("comprobante-e25.pdf", FileMediaTypes.Pdf, Receipt.Value),
            "e25Unknown" => ("sin-clasificar-e25.pdf", FileMediaTypes.Pdf, Unclassified.Value),
            "audio" => ("consulta.ogg", FileMediaTypes.AudioOgg, Audio),
            _ => throw new InvalidOperationException("Unknown synthetic WhatsApp medium."),
        };
        var id = NextId();
        var advertised = new BrowserMedia(id, name, mimeType, Convert.ToHexStringLower(SHA256.HashData(content)));
        // El hash coincide entre el webhook y los metadatos. Sólo la lectura de bytes revela la inconsistencia.
        var delivered = fixture == "badPhotoHash" ? PhotoAlt : content;
        _media[(phoneNumberId, id)] = new FixtureMedia(advertised, delivered, fixture == "unavailablePhoto");
        return advertised;
    }

    public async Task<WhatsAppMediaDownloadResult<T>> DownloadAsync<T>(string mediaId, string phoneNumberId, string token,
        Func<WhatsAppMediaDownload, CancellationToken, Task<T>> consume, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!MatchesFixtureToken(phoneNumberId, token) || !_media.TryGetValue((phoneNumberId, mediaId), out var media))
            return new(WhatsAppMediaOutcome.Rejected);
        if (media.Unavailable) return new(WhatsAppMediaOutcome.Unavailable);

        await using var content = new MemoryStream(media.Content, writable: false);
        var download = new WhatsAppMediaDownload(mediaId, media.Descriptor.MimeType, content.Length, media.Descriptor.Sha256, content);
        var value = await consume(download, ct);
        return new(WhatsAppMediaOutcome.Success, value);
    }

    public async Task<WhatsAppMediaUploadResult> UploadAsync(string phoneNumberId, string token, Stream content,
        string mediaType, string fileName, CancellationToken ct)
    {
        await using (content)
        {
            ct.ThrowIfCancellationRequested();
            if (!MatchesFixtureToken(phoneNumberId, token)) return new(WhatsAppMediaOutcome.Rejected);
            await content.CopyToAsync(Stream.Null, ct);
            return new(WhatsAppMediaOutcome.Success, NextId());
        }
    }

    private string NextId() => Interlocked.Increment(ref _nextId).ToString(CultureInfo.InvariantCulture);

    private static bool MatchesFixtureToken(string phoneNumberId, string token) => phoneNumberId == WhatsAppBrowserControl.NumberId
        ? token == RecorridoWhatsAppModule.PlatformToken
        : phoneNumberId.StartsWith(WhatsAppBrowserControl.OrganizationNumberPrefix, StringComparison.Ordinal)
            && token == WhatsAppBrowserControl.OrganizationToken;

    private static byte[] CreatePdf(string? title = null)
    {
        using var document = new PdfDocument();
        if (title is not null) document.Info.Title = title;
        document.AddPage();
        using var output = new MemoryStream();
        document.Save(output, closeStream: false);
        return output.ToArray();
    }

    private sealed record FixtureMedia(BrowserMedia Descriptor, byte[] Content, bool Unavailable);

    internal sealed record BrowserMedia(string Id, string FileName, string MimeType, string Sha256)
    {
        public override string ToString() => nameof(BrowserMedia);
    }
}
