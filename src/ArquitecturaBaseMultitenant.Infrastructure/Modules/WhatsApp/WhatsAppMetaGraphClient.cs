using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Http;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Envío HTTP común hacia la Graph API de Meta para <see cref="WhatsAppTemplateClient"/> y <see cref="WhatsAppGraphClient"/>:
/// arma la ruta versionada, agrega <c>Bearer</c> y JSON cuando corresponde, parsea la respuesta de forma segura y traduce fallas
/// de red, timeout, JSON inválido o códigos de Meta a <see cref="Error"/> sin exponer mensajes libres de Meta. Cada cliente sigue
/// pasando su propio <see cref="HttpClient"/> tipado para conservar su pipeline de resiliencia.
/// </summary>
internal static class WhatsAppMetaGraphClient
{
    internal static async Task<Result<JsonDocument>> SendAsync(
        HttpClient client,
        string graphApiVersion,
        HttpMethod method,
        string path,
        string? token,
        object? body,
        Func<WhatsAppMetaError, Error?>? mapError,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(client);
        using var request = new HttpRequestMessage(method, graphApiVersion + "/" + path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        return await SendAsync(client, request, mapError, ct);
    }

    internal static async Task<Result<JsonDocument>> SendAsync(HttpClient client, HttpRequestMessage request,
        Func<WhatsAppMetaError, Error?>? mapError, CancellationToken ct)
    {
        try
        {
            using var response = await client.SendAsync(request, ct);
            JsonDocument document;
            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                document = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            }
            catch (JsonException)
            {
                // Un 401 sin cuerpo JSON (un proxy, una página de error) sigue siendo un token rechazado.
                return WhatsAppErrors.NumberMetaRejected(response.StatusCode == HttpStatusCode.Unauthorized ? "401" : "invalid_response");
            }

            if (response.IsSuccessStatusCode) return document;
            using (document)
            {
                var error = WhatsAppMetaJson.ReadError(document.RootElement);
                var fallback = response.StatusCode == HttpStatusCode.Unauthorized ? "401" : "http";
                if (!error.HasErrorObject) return WhatsAppErrors.NumberMetaRejected(fallback);
                if (mapError?.Invoke(error) is { } mapped) return mapped;
                return WhatsAppErrors.NumberMetaRejected(error.CodeText ?? fallback);
            }
        }
        catch (Exception exception) when (ExternalHttpFailureClassifier.TryClassify(exception, ct, out var failure))
        {
            return WhatsAppErrors.NumberMetaRejected(failure switch
            {
                ExternalHttpFailureKind.Timeout => "timeout",
                ExternalHttpFailureKind.ResilienceRejected => "unavailable",
                _ => "network",
            });
        }
    }
}
