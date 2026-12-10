using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

internal sealed class WhatsAppMediaClient(HttpClient client, IOptions<WhatsAppOptions> options, TimeProvider clock)
    : IWhatsAppMediaClient
{
    private const int MaxMetadataBytes = 32 * 1024;
    private static readonly TimeSpan MediaTimeout = TimeSpan.FromSeconds(90);

    public async Task<WhatsAppMediaDownloadResult<T>> DownloadAsync<T>(string mediaId, string phoneNumberId, string token,
        Func<WhatsAppMediaDownload, CancellationToken, Task<T>> consume, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consume);
        if (!WhatsAppMetaJson.IsNumericIdentifier(mediaId) || !WhatsAppMetaJson.IsNumericIdentifier(phoneNumberId))
            return new(WhatsAppMediaOutcome.Rejected);

        using var deadline = new CancellationTokenSource(MediaTimeout, clock);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        try
        {
            using var request = AuthorizedRequest(HttpMethod.Get,
                new Uri($"{options.Value.GraphApiVersion}/{mediaId}?phone_number_id={phoneNumberId}", UriKind.Relative), token);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token);
            if (!response.IsSuccessStatusCode)
                return new(Classify(response.StatusCode), MetaErrorCode: await ReadErrorCodeAsync(response.Content, budget.Token));

            using var document = await ReadJsonAsync(response.Content, budget.Token);
            var source = document is null ? null : ReadSource(document.RootElement, mediaId);
            if (source is null) return new(WhatsAppMediaOutcome.Rejected);

            return await ConsumeAsync(source, token, consume, budget.Token);
        }
        catch (Exception error) when (ExternalHttpFailureClassifier.TryClassify(error, ct, out _))
        {
            return new(WhatsAppMediaOutcome.Unavailable);
        }
    }

    public async Task<WhatsAppMediaUploadResult> UploadAsync(string phoneNumberId, string token, Stream content,
        string mediaType, string fileName, CancellationToken ct)
    {
        using var file = new StreamContent(content);
        if (!WhatsAppMetaJson.IsNumericIdentifier(phoneNumberId)
            || !MediaTypeHeaderValue.TryParse(mediaType, out var type)
            || string.IsNullOrWhiteSpace(fileName) || fileName.Any(char.IsControl))
            return new(WhatsAppMediaOutcome.Rejected);

        file.Headers.ContentType = type;
        using var product = new StringContent("whatsapp");
        using var typePart = new StringContent(type.MediaType!);
        using var multipart = new MultipartFormDataContent();
        multipart.Add(product, "messaging_product");
        multipart.Add(typePart, "type");
        multipart.Add(file, "file", fileName);
        using var request = AuthorizedRequest(HttpMethod.Post,
            new Uri($"{options.Value.GraphApiVersion}/{phoneNumberId}/media", UriKind.Relative), token);
        request.Content = multipart;
        using var deadline = new CancellationTokenSource(MediaTimeout, clock);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, budget.Token);
            if (!response.IsSuccessStatusCode)
                return new(Classify(response.StatusCode), MetaErrorCode: await ReadErrorCodeAsync(response.Content, budget.Token));

            using var document = await ReadJsonAsync(response.Content, budget.Token);
            var id = document is null ? null : WhatsAppMetaJson.NumericIdentifier(document.RootElement);
            return id is null ? new(WhatsAppMediaOutcome.Unavailable) : new(WhatsAppMediaOutcome.Success, id);
        }
        catch (Exception error) when (ExternalHttpFailureClassifier.TryClassify(error, ct, out _))
        {
            return new(WhatsAppMediaOutcome.Unavailable);
        }
    }

    private async Task<WhatsAppMediaDownloadResult<T>> ConsumeAsync<T>(MediaSource source, string token,
        Func<WhatsAppMediaDownload, CancellationToken, Task<T>> consume, CancellationToken ct)
    {
        using var request = AuthorizedRequest(HttpMethod.Get, source.Uri, token);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            // Una URL vencida también devuelve 404. El próximo intento pide el metadato de nuevo.
            return new(response.StatusCode == HttpStatusCode.NotFound ? WhatsAppMediaOutcome.Unavailable : Classify(response.StatusCode));
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var value = await consume(new(source.Id, source.MediaType, source.ByteLength, source.Sha256, stream), ct);
        return new(WhatsAppMediaOutcome.Success, value);
    }

    private MediaSource? ReadSource(JsonElement root, string expectedId)
    {
        var id = WhatsAppMetaJson.NumericIdentifier(root);
        var mediaType = WhatsAppMetaJson.Text(root, "mime_type");
        var sha256 = WhatsAppMetaJson.Text(root, "sha256");
        if (id != expectedId || string.IsNullOrWhiteSpace(mediaType) || string.IsNullOrWhiteSpace(sha256)
            || !TryReadByteLength(root, out var byteLength)
            || !WhatsAppMediaHostPolicy.TryGetAllowedUri(WhatsAppMetaJson.Text(root, "url"), options.Value.MediaHosts, out var uri))
            return null;

        return new(uri, expectedId, mediaType, byteLength, sha256);
    }

    private static bool TryReadByteLength(JsonElement root, out long length)
    {
        length = 0;
        if (!WhatsAppMetaJson.TryProperty(root, "file_size", out var field)) return false;
        var parsed = field.ValueKind == JsonValueKind.Number
            ? field.TryGetInt64(out length)
            : long.TryParse(WhatsAppMetaJson.Text(root, "file_size"), NumberStyles.None, CultureInfo.InvariantCulture, out length);
        return parsed && length > 0;
    }

    private static HttpRequestMessage AuthorizedRequest(HttpMethod method, Uri uri, string token) =>
        new(method, uri) { Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) } };

    private static WhatsAppMediaOutcome Classify(HttpStatusCode status) =>
        status is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout || (int)status >= 500
            ? WhatsAppMediaOutcome.Unavailable
            : WhatsAppMediaOutcome.Rejected;

    private static async Task<int?> ReadErrorCodeAsync(HttpContent content, CancellationToken ct)
    {
        using var document = await ReadJsonAsync(content, ct);
        return document is null ? null : WhatsAppMetaJson.ReadError(document.RootElement).Code;
    }

    private static async Task<JsonDocument?> ReadJsonAsync(HttpContent content, CancellationToken ct)
    {
        if (content.Headers.ContentLength > MaxMetadataBytes) return null;
        await content.LoadIntoBufferAsync(MaxMetadataBytes, ct);
        await using var stream = await content.ReadAsStreamAsync(ct);
        try { return await JsonDocument.ParseAsync(stream, cancellationToken: ct); }
        catch (JsonException) { return null; }
    }

    private sealed record MediaSource(Uri Uri, string Id, string MediaType, long ByteLength, string Sha256);
}
