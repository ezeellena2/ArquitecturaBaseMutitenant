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

    internal BrowserMedia Stage(string phoneNumberId, string fixture)
    {
        var (name, mimeType, content) = fixture switch
        {
            "photo" or "badPhotoHash" or "unavailablePhoto" => ("frente.png", FileMediaTypes.Png, Photo),
            "photoAlt" => ("detalle.png", FileMediaTypes.Png, PhotoAlt),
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
