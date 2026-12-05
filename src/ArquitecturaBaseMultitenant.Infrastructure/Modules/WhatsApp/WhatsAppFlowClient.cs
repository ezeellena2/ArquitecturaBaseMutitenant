using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Timeout;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Cliente HTTP hacia la Graph API de Meta para publicar y verificar WhatsApp Flows y descargar su asset desde el CDN oficial sin
/// redirecciones ni credenciales (E14, §14 y B6; molde <see cref="WhatsAppTemplateClient"/>).
/// </summary>
internal sealed class WhatsAppFlowClient(
    HttpClient graphClient,
    IHttpClientFactory httpClients,
    IOptions<WhatsAppOptions> options) : IWhatsAppFlowClient
{
    public const string AssetClientName = "WhatsAppFlowAsset";
    private const int MissingPaymentMethodCode = 141006;

    public async Task<WhatsAppFlowAccountCheckResult> CheckWabaPhonesAsync(string wabaId, string token, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        var response = await SendGraphAsync(HttpMethod.Get,
            Uri.EscapeDataString(wabaId) + "/phone_numbers?fields=id,health_status&limit=50", token, content: null, ct);
        if (response.Outcome != WhatsAppFlowHttpOutcome.Success || response.Document is null)
        {
            return new WhatsAppFlowAccountCheckResult(response.Outcome, response.ErrorCode);
        }

        using var document = response.Document;
        var root = document.RootElement;
        if (!WhatsAppMetaJson.TryArray(root, "data", out var data) || data.GetArrayLength() == 0)
        {
            return new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, WhatsAppErrors.FlowAccountUnavailableCode);
        }

        foreach (var phone in data.EnumerateArray())
        {
            if (WhatsAppMetaJson.TryProperty(phone, "health_status", out var health) && HasMissingPaymentError(health))
            {
                return new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, WhatsAppErrors.FlowAccountUnavailableCode);
            }
        }

        return new WhatsAppFlowAccountCheckResult(WhatsAppFlowHttpOutcome.Success);
    }

    public async Task<WhatsAppFlowCreateResult> CreateAsync(string wabaId, string token, string flowName, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentException.ThrowIfNullOrWhiteSpace(flowName);

        var payload = new JsonObject
        {
            ["name"] = flowName,
            ["categories"] = new JsonArray("OTHER"),
        };

        var response = await SendGraphAsync(HttpMethod.Post,
            Uri.EscapeDataString(wabaId) + "/flows", token, JsonContent.Create(payload), ct);
        if (response.Outcome != WhatsAppFlowHttpOutcome.Success || response.Document is null)
        {
            return new WhatsAppFlowCreateResult(response.Outcome, null, response.ErrorCode);
        }

        using var document = response.Document;
        var id = Identifier(document.RootElement);
        // §14: un Create 2xx sin id confirmado es incierto y nunca se adopta por nombre.
        return id is not null
            ? new WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome.Success, id)
            : new WhatsAppFlowCreateResult(WhatsAppFlowHttpOutcome.Uncertain);
    }

    public async Task<WhatsAppFlowUploadResult> UploadFlowJsonAsync(string metaFlowId, string token, byte[] flowJsonUtf8, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(metaFlowId);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentNullException.ThrowIfNull(flowJsonUtf8);

        using var multipart = new MultipartFormDataContent();
        using var namePart = new StringContent("flow.json");
        using var typePart = new StringContent("FLOW_JSON");
        using var filePart = new ByteArrayContent(flowJsonUtf8);
        filePart.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        multipart.Add(namePart, "name");
        multipart.Add(typePart, "asset_type");
        multipart.Add(filePart, "file", "flow.json");

        var response = await SendGraphAsync(HttpMethod.Post,
            Uri.EscapeDataString(metaFlowId) + "/assets", token, multipart, ct);
        if (response.ValidationPointers.Count > 0)
        {
            response.Document?.Dispose();
            return new WhatsAppFlowUploadResult(WhatsAppFlowHttpOutcome.ValidationFailed, response.ValidationPointers,
                WhatsAppErrors.FlowValidationFailedCode);
        }

        response.Document?.Dispose();
        return new WhatsAppFlowUploadResult(response.Outcome, [], response.ErrorCode);
    }

    public async Task<WhatsAppFlowPublishResult> PublishAsync(string metaFlowId, string token, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(metaFlowId);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        var response = await SendGraphAsync(HttpMethod.Post,
            Uri.EscapeDataString(metaFlowId) + "/publish", token, content: null, ct);
        if (response.ValidationPointers.Count > 0)
        {
            response.Document?.Dispose();
            return new WhatsAppFlowPublishResult(WhatsAppFlowHttpOutcome.ValidationFailed, response.ValidationPointers,
                WhatsAppErrors.FlowValidationFailedCode);
        }

        response.Document?.Dispose();
        return new WhatsAppFlowPublishResult(response.Outcome, [], response.ErrorCode);
    }

    public async Task<WhatsAppFlowVerifyResult> VerifyAsync(string wabaId, string metaFlowId, string token, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(metaFlowId);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        var response = await SendGraphAsync(HttpMethod.Get,
            Uri.EscapeDataString(metaFlowId) + "?fields=id,name,status,validation_errors,whatsapp_business_account,health_status",
            token, content: null, ct);
        if (response.ValidationPointers.Count > 0)
        {
            response.Document?.Dispose();
            return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.ValidationFailed, ValidationPointers: response.ValidationPointers,
                ErrorCode: WhatsAppErrors.FlowValidationFailedCode);
        }

        if (response.Outcome != WhatsAppFlowHttpOutcome.Success || response.Document is null)
        {
            return new WhatsAppFlowVerifyResult(response.Outcome, ErrorCode: response.ErrorCode);
        }

        string? status;
        using (var document = response.Document)
        {
            var root = document.RootElement;
            if (WhatsAppMetaJson.TryProperty(root, "whatsapp_business_account", out var wabaObj)
                && WhatsAppMetaJson.Text(wabaObj, "id") is { Length: > 0 } ownerWaba
                && !string.Equals(ownerWaba, wabaId, StringComparison.Ordinal))
            {
                return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Mismatch);
            }

            if (WhatsAppMetaJson.TryProperty(root, "health_status", out var health) && HasMissingPaymentError(health))
            {
                return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.DefinitiveFailure,
                    ErrorCode: WhatsAppErrors.FlowAccountUnavailableCode);
            }

            status = WhatsAppMetaJson.Text(root, "status")?.ToUpperInvariant();
        }

        switch (status)
        {
            case "PUBLISHED":
                {
                    var phoneHealth = await CheckWabaPhonesAsync(wabaId, token, ct);
                    if (phoneHealth.Outcome == WhatsAppFlowHttpOutcome.DefinitiveFailure)
                    {
                        return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, ErrorCode: phoneHealth.ErrorCode);
                    }
                    if (phoneHealth.Outcome == WhatsAppFlowHttpOutcome.Uncertain)
                    {
                        return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Uncertain, ErrorCode: phoneHealth.ErrorCode);
                    }

                    return await DownloadAndHashFlowAssetAsync(metaFlowId, token, ct);
                }

            case "DRAFT":
                return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Draft);

            case "THROTTLED" or "PENDING":
                return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Pending);

            case "DEPRECATED" or "BLOCKED":
                return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.DefinitiveFailure,
                    ErrorCode: WhatsAppErrors.FlowProviderRejectedCode);

            default:
                return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Uncertain);
        }
    }

    public async Task<WhatsAppFlowPreviewResult> GetPreviewAsync(string metaFlowId, string token, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(metaFlowId);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        var response = await SendGraphAsync(HttpMethod.Get,
            Uri.EscapeDataString(metaFlowId) + "?fields=preview.invalidate(false)", token, content: null, ct);
        if (response.Outcome != WhatsAppFlowHttpOutcome.Success || response.Document is null)
        {
            response.Document?.Dispose();
            return new WhatsAppFlowPreviewResult(
                response.Outcome == WhatsAppFlowHttpOutcome.Success ? WhatsAppFlowHttpOutcome.Uncertain : response.Outcome,
                ErrorCode: response.ErrorCode);
        }

        using var document = response.Document;
        if (!WhatsAppMetaJson.TryProperty(document.RootElement, "preview", out var previewNode))
        {
            return new WhatsAppFlowPreviewResult(WhatsAppFlowHttpOutcome.Uncertain);
        }

        var previewUrl = WhatsAppMetaJson.Text(previewNode, "preview_url");
        var expiresAtText = WhatsAppMetaJson.Text(previewNode, "expires_at");
        if (!WhatsAppFlowPreviewLinkBuilder.TryParseMetaPreviewUri(previewUrl, out _)
            || !TryParseMetaInstantUtc(expiresAtText, out var expiresAtUtc))
        {
            return new WhatsAppFlowPreviewResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, ErrorCode: WhatsAppErrors.FlowPreviewUnavailableCode);
        }

        return new WhatsAppFlowPreviewResult(WhatsAppFlowHttpOutcome.Success, previewUrl, expiresAtUtc);
    }

    internal static bool TryParseMetaInstantUtc(string? raw, out DateTime instantUtc)
    {
        instantUtc = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var normalized = raw.Trim();
        // Meta suele enviar desplazamientos como +0000 sin dos puntos: lo normalizamos a +00:00 para ISO-8601 estricto.
        if (normalized.Length >= 24
            && normalized[^5] is '+' or '-'
            && char.IsAsciiDigit(normalized[^4])
            && char.IsAsciiDigit(normalized[^3])
            && char.IsAsciiDigit(normalized[^2])
            && char.IsAsciiDigit(normalized[^1]))
        {
            normalized = normalized[..^2] + ":" + normalized[^2..];
        }

        if (!DateTimeOffset.TryParse(normalized, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
        {
            return false;
        }

        instantUtc = parsed.UtcDateTime;
        return true;
    }

    private async Task<WhatsAppFlowVerifyResult> DownloadAndHashFlowAssetAsync(string metaFlowId, string token, CancellationToken ct)
    {
        var assetsResponse = await SendGraphAsync(HttpMethod.Get,
            Uri.EscapeDataString(metaFlowId) + "/assets", token, content: null, ct);
        if (assetsResponse.Outcome != WhatsAppFlowHttpOutcome.Success || assetsResponse.Document is null)
        {
            return new WhatsAppFlowVerifyResult(assetsResponse.Outcome, ErrorCode: assetsResponse.ErrorCode);
        }

        string? downloadUrl = null;
        using (var assetsDoc = assetsResponse.Document)
        {
            if (WhatsAppMetaJson.TryArray(assetsDoc.RootElement, "data", out var items))
            {
                foreach (var item in items.EnumerateArray())
                {
                    if (string.Equals(WhatsAppMetaJson.Text(item, "asset_type"), "FLOW_JSON", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = WhatsAppMetaJson.Text(item, "download_url");
                        break;
                    }
                }
            }
        }

        if (!TryValidateAllowedAssetUri(downloadUrl, out var assetUri))
        {
            return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Mismatch);
        }

        try
        {
            var assetClient = httpClients.CreateClient(AssetClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, assetUri);
            using var response = await assetClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

            // Sin redirecciones: cualquier 3xx se trata como discordancia.
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Mismatch);
            }

            if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Uncertain);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Mismatch);
            }

            if (response.Content.Headers.ContentLength > WhatsAppFlowLimits.MaxFlowJsonBytes)
            {
                return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Mismatch);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var memory = new MemoryStream();
            var buffer = new byte[8192];
            var total = 0;
            while (true)
            {
                var read = await stream.ReadAsync(buffer, ct);
                if (read == 0) break;
                total += read;
                if (total > WhatsAppFlowLimits.MaxFlowJsonBytes)
                {
                    return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Mismatch);
                }
                memory.Write(buffer, 0, read);
            }

            var sha256 = Convert.ToHexStringLower(SHA256.HashData(memory.GetBuffer().AsSpan(0, total)));
            return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Published, AssetSha256: sha256);
        }
        catch (HttpRequestException)
        {
            return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Uncertain);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Uncertain);
        }
        catch (TimeoutRejectedException)
        {
            return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Uncertain);
        }
        catch (ExecutionRejectedException)
        {
            return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Uncertain);
        }
    }

    internal static bool TryValidateAllowedAssetUri(string? rawUrl, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var parsed)) return false;
        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrEmpty(parsed.UserInfo)) return false;

        var host = parsed.Host;
        var allowed = string.Equals(host, "mmg.whatsapp.net", StringComparison.OrdinalIgnoreCase)
            || (host.EndsWith(".fbcdn.net", StringComparison.OrdinalIgnoreCase) && host.Length > ".fbcdn.net".Length);
        if (!allowed) return false;

        uri = parsed;
        return true;
    }

    private async Task<GraphCallResult> SendGraphAsync(
        HttpMethod method,
        string relativePath,
        string token,
        HttpContent? content,
        CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, options.Value.GraphApiVersion + "/" + relativePath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (content is not null) request.Content = content;

        try
        {
            using var response = await graphClient.SendAsync(request, ct);
            if ((int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return new GraphCallResult(WhatsAppFlowHttpOutcome.Uncertain, null, [], null);
            }

            JsonDocument document;
            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            }
            catch (JsonException)
            {
                // Un 401 sin JSON sigue siendo rechazo de credenciales; 2xx o 4xx ilegible en Flows se verifica ante la duda.
                return response.StatusCode == HttpStatusCode.Unauthorized
                    ? new GraphCallResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, null, [], WhatsAppErrors.FlowProviderRejectedCode)
                    : new GraphCallResult(WhatsAppFlowHttpOutcome.Uncertain, null, [], null);
            }

            var pointers = ExtractValidationPointers(document.RootElement);
            if (pointers.Length > 0)
            {
                return new GraphCallResult(WhatsAppFlowHttpOutcome.ValidationFailed, document, pointers, WhatsAppErrors.FlowValidationFailedCode);
            }

            if (response.IsSuccessStatusCode)
            {
                return new GraphCallResult(WhatsAppFlowHttpOutcome.Success, document, [], null);
            }

            using (document)
            {
                var error = WhatsAppMetaJson.ReadError(document.RootElement);
                if (error.Code == MissingPaymentMethodCode || error.Subcode == MissingPaymentMethodCode)
                {
                    return new GraphCallResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, null, [], WhatsAppErrors.FlowAccountUnavailableCode);
                }

                // Un límite o una pausa de Meta en una lectura no dice nada del Flow: se vuelve a consultar, igual que un 429. En un
                // POST, Meta no lo procesó y queda el rechazo, que se puede volver a publicar sin duda.
                if (method == HttpMethod.Get && WhatsAppSendFailures.IsTemporaryMetaError(error.Code))
                {
                    return new GraphCallResult(WhatsAppFlowHttpOutcome.Uncertain, null, [], null);
                }

                return new GraphCallResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, null, [], WhatsAppErrors.FlowProviderRejectedCode);
            }
        }
        catch (HttpRequestException)
        {
            return new GraphCallResult(WhatsAppFlowHttpOutcome.Uncertain, null, [], null);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new GraphCallResult(WhatsAppFlowHttpOutcome.Uncertain, null, [], null);
        }
        catch (TimeoutRejectedException)
        {
            return new GraphCallResult(WhatsAppFlowHttpOutcome.Uncertain, null, [], null);
        }
        catch (ExecutionRejectedException)
        {
            return new GraphCallResult(WhatsAppFlowHttpOutcome.Uncertain, null, [], null);
        }
    }

    private static string[] ExtractValidationPointers(JsonElement root)
    {
        if (!WhatsAppMetaJson.TryArray(root, "validation_errors", out var errors) || errors.GetArrayLength() == 0)
            return [];

        var pointers = new List<string>();
        foreach (var entry in errors.EnumerateArray())
        {
            if (WhatsAppMetaJson.TryArray(entry, "pointers", out var pointerList) && pointerList.GetArrayLength() > 0)
            {
                foreach (var pointer in pointerList.EnumerateArray())
                {
                    if (WhatsAppMetaJson.Text(pointer, "path") is { Length: > 0 } path)
                    {
                        pointers.Add(path);
                    }
                }
            }
            else
            {
                // validation_errors sin puntero puntual sigue siendo rechazo de validación del Flow.
                pointers.Add("screens");
            }
        }

        return [.. pointers];
    }

    private static bool HasMissingPaymentError(JsonElement health)
    {
        if (!string.Equals(WhatsAppMetaJson.Text(health, "can_send_message"), "BLOCKED", StringComparison.OrdinalIgnoreCase))
            return false;

        if (ContainsErrorCode(health, MissingPaymentMethodCode)) return true;

        if (WhatsAppMetaJson.TryArray(health, "entities", out var entities))
        {
            foreach (var entity in entities.EnumerateArray())
            {
                if (ContainsErrorCode(entity, MissingPaymentMethodCode)) return true;
            }
        }

        return false;
    }

    private static bool ContainsErrorCode(JsonElement element, int targetCode)
    {
        if (!WhatsAppMetaJson.TryArray(element, "errors", out var errors)) return false;
        foreach (var error in errors.EnumerateArray())
        {
            if (WhatsAppMetaJson.Int32(error, "error_code") == targetCode) return true;
        }
        return false;
    }

    private static string? Identifier(JsonElement element) =>
        WhatsAppMetaJson.Text(element, "id") is { Length: > 0 and <= WhatsAppTextLimits.MetaIdentifier } id && id.All(char.IsAsciiDigit)
            ? id
            : null;

    private sealed record GraphCallResult(
        WhatsAppFlowHttpOutcome Outcome,
        JsonDocument? Document,
        IReadOnlyList<string> ValidationPointers,
        string? ErrorCode);
}
