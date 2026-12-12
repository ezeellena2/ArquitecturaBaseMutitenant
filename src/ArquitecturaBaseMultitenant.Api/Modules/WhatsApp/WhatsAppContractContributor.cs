using System.Globalization;
using System.Resources;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using Microsoft.OpenApi;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

/// <summary>El módulo aporta sus ejemplos, países y errores; el núcleo no conoce su clave.</summary>
internal sealed class WhatsAppContractContributor : IHttpContractContributor
{
    private const string ChatLinkCodePath = "/api/me/whatsapp/chats/{linkId}/code";
    private const string ChatLinkPath = "/api/me/whatsapp/chats/{linkId}/link";
    private static readonly string[] CodePaths = ["/api/auth/login-code", "/api/auth/signup", "/api/auth/business-signup/code", "/api/me/login-methods", "/api/me/login-methods/{methodId}/code", "/api/account-recovery/code", ChatLinkCodePath];
    private static readonly string[] ResendPaths = ["/api/users/invitations/{invitationId}/resend", "/api/companies/{companyId}/invitations/{invitationId}/resend"];
    private static readonly string[] NewDestinationPaths = ["/api/auth/signup", "/api/auth/signup/verify", "/api/auth/business-signup/code", "/api/auth/business-signup/verify", "/api/me/login-methods", "/api/account-recovery/code", "/api/account-recovery/verify", "/api/account-recovery"];

    public void Describe(OpenApiDocument document)
    {
        foreach (var path in CodePaths)
            HttpContractDocumentation.Describe(document, path, HttpMethod.Post,
                "WhatsApp: cuota diaria persistente de códigos por UTC, una reserva por operación; replay no vuelve a gastar cuota. Error de entrega posterior a 202 se maneja en outbox.",
                [E(429, "WhatsApp.LoginCode.DailyLimit")]);
        // Desde Mi cuenta, cada cuenta pide hasta 10 códigos por WhatsApp en las últimas 24 horas (B3).
        foreach (var path in new[] { "/api/me/login-methods", "/api/me/login-methods/{methodId}/code", ChatLinkCodePath })
            HttpContractDocumentation.Describe(document, path, HttpMethod.Post,
                "WhatsApp: tope por cuenta de las últimas 24 horas, por horas; al llegar, 429 WhatsApp.LoginCode.AccountDailyLimit con retryAfter y Retry-After.",
                [E(429, WhatsAppCodeErrors.AccountDailyLimitCode)]);
        HttpContractDocumentation.AddErrors(document, ChatLinkCodePath, HttpMethod.Post,
            [E(409, WhatsAppErrors.ChatAlreadyLinkedCode), HttpContractDocumentation.CoreError(400, LoginChannelErrors.UnavailableCode),
                HttpContractDocumentation.CoreError(429, LoginCodeErrors.ResendTooSoonCode),
                HttpContractDocumentation.CoreError(429, LoginCodeErrors.TooManyRequestsCode)]);
        HttpContractDocumentation.AddErrors(document, ChatLinkPath, HttpMethod.Post,
            [HttpContractDocumentation.CoreError(400, LoginCodeErrors.InvalidCode), HttpContractDocumentation.CoreError(400, LoginCodeErrors.ExpiredCode),
                HttpContractDocumentation.CoreError(400, LoginCodeErrors.AlreadyUsedCode), HttpContractDocumentation.CoreError(400, LoginCodeErrors.TooManyAttemptsCode)]);
        // B9: reenviar una invitación por WhatsApp emite otra plantilla desde el número de Plataforma y cuenta en los topes de
        // «Cargar teléfonos». Las rutas son del núcleo y piden sesión: se suma el texto y el error sin tocar su seguridad.
        foreach (var path in ResendPaths)
            if (HttpContractDocumentation.Find(document, path, HttpMethod.Post) is { } resend)
            {
                const string Limit = "WhatsApp: reenviar una invitación por WhatsApp cuenta en los topes diarios de las invitaciones por WhatsApp (por organización y global, últimas 24 horas, por horas); al llegar, 429 WhatsApp.PhoneImport.DailyLimit con retryAfter y Retry-After, sin revocar la pendiente ni mandar nada.";
                resend.Description = string.IsNullOrEmpty(resend.Description) ? Limit : resend.Description + " " + Limit;
                HttpContractDocumentation.AddErrors(document, path, HttpMethod.Post, [E(429, WhatsAppErrors.PhoneImportDailyLimitCode)]);
            }
        foreach (var path in NewDestinationPaths)
            HttpContractDocumentation.Describe(document, path, HttpMethod.Post,
                "País habilitado se valida solo para destino nuevo; cambiar AllowedCountries no invalida un Phone ya verificado.",
                [E(400, WhatsAppErrors.CountryNotAllowedCode, "phone")]);
        foreach (var item in document.Paths.Values)
            foreach (var operation in item.Operations?.Values.AsEnumerable() ?? [])
                if (operation.RequestBody?.Content?.TryGetValue("application/json", out var media) == true)
                    foreach (var example in media.Examples?.Values ?? [])
                        if (example.Value is JsonObject value && value["channel"]?.GetValue<string>() == "<phone-channel-key>")
                            value["channel"] = "whatsapp";
        if (document.Paths.TryGetValue("/api/auth/methods", out var methods) && methods.Operations?.TryGetValue(HttpMethod.Get, out var listing) == true
            && listing.Responses?.TryGetValue("200", out var response) == true && response.Content?.TryGetValue("application/json", out var content) == true)
            content.Examples = new Dictionary<string, IOpenApiExample>
            {
                ["moduloDisponible"] = new OpenApiExample { Value = JsonNode.Parse("{\"channels\":[{\"key\":\"email\",\"countries\":[]},{\"key\":\"google\",\"countries\":[]},{\"key\":\"whatsapp\",\"countries\":[\"AR\"],\"contactPhone\":\"+5491123456789\"}]}") },
                ["moduloApagado"] = new OpenApiExample { Value = JsonNode.Parse("{\"channels\":[{\"key\":\"email\",\"countries\":[]}]}") },
            };
        HttpContractDocumentation.Describe(document, "/webhooks/whatsapp", HttpMethod.Get,
            "Ruta técnica global condicional. hub.mode=subscribe y VerifyToken correcto: challenge text/plain. Sin configuración/disponibilidad o módulo retirado: 404 común. Sin sesión.",
            [E(401, "WhatsApp.Webhook.InvalidSignature"), E(429, WhatsAppErrors.WebhookTooManyRequestsCode), HttpContractDocumentation.CoreError(404, "Http.NotFound")]);
        HttpContractDocumentation.Describe(document, "/webhooks/whatsapp", HttpMethod.Post,
            "Meta JSON; X-Hub-Signature-256=sha256=<HMAC> sobre bytes originales, antes de confiar en el JSON. Máximo 5242880 bytes, rate limit del webhook. Sin Idempotency-Key: deduplicar IDs Meta por tipo de evento, responder duplicados 200. 200 solo después de persistir lote; worker durable, sin sesión.",
            [E(400, "WhatsApp.Webhook.InvalidPayload"), E(401, "WhatsApp.Webhook.InvalidSignature"), E(413, "WhatsApp.Webhook.PayloadTooLarge"), E(429, WhatsAppErrors.WebhookTooManyRequestsCode), HttpContractDocumentation.CoreError(404, "Http.NotFound")],
            examples: new Dictionary<string, JsonNode>
            {
                ["mensajeEntrante"] = JsonNode.Parse("{\"object\":\"whatsapp_business_account\",\"entry\":[{\"id\":\"example-waba\",\"changes\":[{\"field\":\"messages\",\"value\":{\"messaging_product\":\"whatsapp\",\"metadata\":{\"display_phone_number\":\"5491123456789\",\"phone_number_id\":\"example-platform-number-id\"},\"messages\":[{\"from\":\"5491198765432\",\"id\":\"wamid.example\",\"timestamp\":\"1791457200\",\"type\":\"text\",\"text\":{\"body\":\"Hola\"}}]}}]}]}")!,
            });
    }

    private static HttpContractError E(int status, string code, string? field = null)
    {
        var resources = new ResourceManager("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources.WhatsAppTexts", typeof(WhatsAppWebhookRequest).Assembly);
        return new HttpContractError(status, code, field,
            resources.GetString(code, CultureInfo.GetCultureInfo("es")) ?? code,
            resources.GetString(code, CultureInfo.GetCultureInfo("en")) ?? code);
    }
}
