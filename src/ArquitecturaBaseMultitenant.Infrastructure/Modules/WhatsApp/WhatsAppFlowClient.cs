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
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using Microsoft.Extensions.Options;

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
    private const string VerifyFields = "id,name,status,validation_errors,whatsapp_business_account,health_status";
    private const string DeprecationFields = "id,name,status,whatsapp_business_account";
    private const int MaxAccountPages = 50;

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

        var read = await ReadRemoteFlowAsync(metaFlowId, token, VerifyFields, ct);
        if (read.ValidationPointers.Count > 0)
        {
            return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.ValidationFailed, ValidationPointers: read.ValidationPointers,
                ErrorCode: WhatsAppErrors.FlowValidationFailedCode);
        }

        if (read.Flow is not { } flow)
        {
            return new WhatsAppFlowVerifyResult(read.Outcome, ErrorCode: read.ErrorCode);
        }

        if (flow.OwnerWabaId is { Length: > 0 } ownerWaba && !string.Equals(ownerWaba, wabaId, StringComparison.Ordinal))
        {
            return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.Success, WhatsAppFlowRemoteStatus.Mismatch);
        }

        if (flow.MissingPayment)
        {
            return new WhatsAppFlowVerifyResult(WhatsAppFlowHttpOutcome.DefinitiveFailure,
                ErrorCode: WhatsAppErrors.FlowAccountUnavailableCode);
        }

        switch (flow.Status)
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

    public async Task<WhatsAppFlowDeprecationOutcome> DeprecateAsync(string wabaId, string metaFlowId, string flowName, string token,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(metaFlowId);
        ArgumentException.ThrowIfNullOrWhiteSpace(flowName);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        var response = await SendGraphAsync(HttpMethod.Post,
            Uri.EscapeDataString(metaFlowId) + "/deprecate", token, content: null, ct);
        using (var document = response.Document)
        {
            switch (response.Outcome)
            {
                case WhatsAppFlowHttpOutcome.Uncertain:
                    return WhatsAppFlowDeprecationOutcome.Uncertain;

                case WhatsAppFlowHttpOutcome.Success:
                    // Solo un 2xx con success es definitivo. Un 2xx que no dice nada pudo haber surtido efecto y una consulta inmediata
                    // puede ver todavía el estado viejo: queda sin confirmar, y se consulta antes de repetir. Uno con success:false es una
                    // respuesta de Meta, no una duda: se consulta como un 4xx, así un Flow que sigue publicado cuenta como rechazo y los
                    // intentos se acaban, en vez de repetir el POST cada 5 minutos para siempre.
                    var acknowledged = document is not null && WhatsAppMetaJson.TryProperty(document.RootElement, "success", out var success)
                        ? success.ValueKind
                        : JsonValueKind.Undefined;
                    if (acknowledged == JsonValueKind.True) return WhatsAppFlowDeprecationOutcome.Deprecated;
                    if (acknowledged != JsonValueKind.False) return WhatsAppFlowDeprecationOutcome.Uncertain;
                    break;
            }
        }

        // Lección 1 (R1021a #1): un 4xx (o un 2xx con success:false) no se lee como «sin efecto» ni se repite a ciegas. Se consulta el
        // Flow por id, nombre y WABA: si ya está deprecado o no existe es éxito; otro estado, otro Flow o un token sin acceso es un rechazo.
        return await CheckDeprecationAsync(wabaId, metaFlowId, flowName, token, ct) switch
        {
            WhatsAppFlowDeprecationCheck.Deprecated or WhatsAppFlowDeprecationCheck.Missing => WhatsAppFlowDeprecationOutcome.Deprecated,
            WhatsAppFlowDeprecationCheck.Uncertain => WhatsAppFlowDeprecationOutcome.Uncertain,
            _ => WhatsAppFlowDeprecationOutcome.Rejected,
        };
    }

    public async Task<WhatsAppFlowDeprecationCheck> CheckDeprecationAsync(string wabaId, string metaFlowId, string flowName, string token,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wabaId);
        ArgumentException.ThrowIfNullOrWhiteSpace(metaFlowId);
        ArgumentException.ThrowIfNullOrWhiteSpace(flowName);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        var read = await ReadRemoteFlowAsync(metaFlowId, token, DeprecationFields, ct);
        if (read.AccessDenied) return WhatsAppFlowDeprecationCheck.NoAccess;
        if (read.Flow is null)
        {
            // Meta responde lo mismo por un Flow que no existe y por uno que este token no puede ver: eso solo no prueba que falte.
            return read.Outcome == WhatsAppFlowHttpOutcome.DefinitiveFailure
                ? await FindInAccountAsync(wabaId, metaFlowId, token, ct)
                : WhatsAppFlowDeprecationCheck.Uncertain;
        }

        // Solo cuenta el Flow del binding: el mismo id, el mismo nombre técnico y la misma WABA. El token no entra en la identidad. Un dato
        // que Meta no mandó no dice que sea otro.
        var (id, name, ownerWabaId, status, _) = read.Flow;
        if (Differs(id, metaFlowId) || Differs(name, flowName) || Differs(ownerWabaId, wabaId)) return WhatsAppFlowDeprecationCheck.Mismatch;
        if (id is null || name is null || ownerWabaId is null) return WhatsAppFlowDeprecationCheck.Uncertain;

        return status switch
        {
            "PUBLISHED" or "THROTTLED" or "BLOCKED" => WhatsAppFlowDeprecationCheck.Published,
            "DEPRECATED" => WhatsAppFlowDeprecationCheck.Deprecated,
            "DRAFT" => WhatsAppFlowDeprecationCheck.Draft,
            _ => WhatsAppFlowDeprecationCheck.Uncertain,
        };

        static bool Differs(string? remote, string expected) => remote is not null && !string.Equals(remote, expected, StringComparison.Ordinal);
    }

    /// <summary>
    /// Busca en los Flows de la cuenta uno que la consulta no encontró. Solo falta de verdad si el listado se leyó entero, con el mismo
    /// token, y no está: si está, o si alguna página no se pudo leer, sigue la duda.
    /// </summary>
    private async Task<WhatsAppFlowDeprecationCheck> FindInAccountAsync(string wabaId, string metaFlowId, string token, CancellationToken ct)
    {
        string? after = null;
        for (var page = 0; page < MaxAccountPages; page++)
        {
            var listed = await SendGraphAsync(HttpMethod.Get, Uri.EscapeDataString(wabaId) + "/flows?fields=id&limit=100"
                + (after is null ? string.Empty : "&after=" + Uri.EscapeDataString(after)), token, content: null, ct);
            using var document = listed.Document;
            if (listed.AccessDenied) return WhatsAppFlowDeprecationCheck.NoAccess;
            if (listed.Outcome != WhatsAppFlowHttpOutcome.Success || document is null
                || !WhatsAppMetaJson.TryArray(document.RootElement, "data", out var flows))
            {
                return WhatsAppFlowDeprecationCheck.Uncertain;
            }

            foreach (var flow in flows.EnumerateArray())
            {
                if (WhatsAppMetaJson.Text(flow, "id") is not { } id || string.Equals(id, metaFlowId, StringComparison.Ordinal))
                {
                    return WhatsAppFlowDeprecationCheck.Uncertain;
                }
            }

            if (!WhatsAppMetaJson.TryNextCursor(document.RootElement, out after)) return WhatsAppFlowDeprecationCheck.Uncertain;
            if (after is null) return WhatsAppFlowDeprecationCheck.Missing;
        }

        return WhatsAppFlowDeprecationCheck.Uncertain;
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
        catch (Exception exception) when (ExternalHttpFailureClassifier.TryClassify(exception, ct, out _))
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

    /// <summary>
    /// La lectura del estado de un Flow (<c>GET /{flow-id}?fields=…</c>), una sola para la verificación de la publicación (E14) y la
    /// consulta antes de deprecar (E17, B10): devuelve el id, el nombre, la WABA dueña y el estado, sin el texto de Meta.
    /// </summary>
    private async Task<RemoteFlowRead> ReadRemoteFlowAsync(string metaFlowId, string token, string fields, CancellationToken ct)
    {
        var response = await SendGraphAsync(HttpMethod.Get, Uri.EscapeDataString(metaFlowId) + "?fields=" + fields, token, content: null, ct);
        using var document = response.Document;
        if (response.Outcome != WhatsAppFlowHttpOutcome.Success || document is null)
        {
            return new RemoteFlowRead(response.Outcome, response.ValidationPointers, response.ErrorCode, Flow: null)
            {
                AccessDenied = response.AccessDenied,
            };
        }

        var root = document.RootElement;
        var flow = new RemoteFlow(
            WhatsAppMetaJson.Text(root, "id"),
            WhatsAppMetaJson.Text(root, "name"),
            WhatsAppMetaJson.TryProperty(root, "whatsapp_business_account", out var owner) ? WhatsAppMetaJson.Text(owner, "id") : null,
            WhatsAppMetaJson.Text(root, "status")?.ToUpperInvariant(),
            WhatsAppMetaJson.TryProperty(root, "health_status", out var health) && HasMissingPaymentError(health));
        return new RemoteFlowRead(WhatsAppFlowHttpOutcome.Success, [], null, flow);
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
                    { AccessDenied = true }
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

            using (document) return ReadRefusal(method, response.StatusCode, document.RootElement);
        }
        catch (Exception exception) when (ExternalHttpFailureClassifier.TryClassify(exception, ct, out _))
        {
            return new GraphCallResult(WhatsAppFlowHttpOutcome.Uncertain, null, [], null);
        }
    }

    private static GraphCallResult ReadRefusal(HttpMethod method, HttpStatusCode status, JsonElement root)
    {
        var error = WhatsAppMetaJson.ReadError(root);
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

        return new GraphCallResult(WhatsAppFlowHttpOutcome.DefinitiveFailure, null, [], WhatsAppErrors.FlowProviderRejectedCode)
        {
            AccessDenied = status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                || WhatsAppSendFailures.ForMetaError(error.Code) is WhatsAppSendFailures.TokenInvalid or WhatsAppSendFailures.PermissionMissing,
        };
    }

    private static string[] ExtractValidationPointers(JsonElement root)
    {
        if (!WhatsAppMetaJson.TryArray(root, "validation_errors", out var errors) || errors.GetArrayLength() == 0)
            return [];

        var pointers = new List<string>();
        foreach (var entry in errors.EnumerateArray())
        {
            var before = pointers.Count;
            if (WhatsAppMetaJson.TryArray(entry, "pointers", out var pointerList) && pointerList.GetArrayLength() > 0)
            {
                foreach (var pointer in pointerList.EnumerateArray())
                {
                    if (WhatsAppMetaJson.Text(pointer, "path") is { } path && !string.IsNullOrWhiteSpace(path))
                    {
                        pointers.Add(path);
                    }
                }
            }
            if (pointers.Count == before)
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
        string? ErrorCode)
    {
        /// <summary>Meta rechazó el token o le falta un permiso: no dice nada del Flow ni de la cuenta que se pidió.</summary>
        public bool AccessDenied { get; init; }
    }

    private sealed record RemoteFlow(string? Id, string? Name, string? OwnerWabaId, string? Status, bool MissingPayment);

    private sealed record RemoteFlowRead(
        WhatsAppFlowHttpOutcome Outcome,
        IReadOnlyList<string> ValidationPointers,
        string? ErrorCode,
        RemoteFlow? Flow)
    {
        public bool AccessDenied { get; init; }
    }
}
