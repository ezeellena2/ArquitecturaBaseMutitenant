using System.Globalization;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations;

internal sealed class IntegrationsContractContributor : IHttpContractContributor
{
    private const string Organization = "/api/organization/integrations";
    private const string Platform = "/api/platform/tenants/{tenantId}/integrations";
    private const string Settings = "/api/platform/settings";

    public void Describe(OpenApiDocument document)
    {
        foreach (var (path, item) in document.Paths.Where(pair => IsIntegrationPath(pair.Key)))
        {
            foreach (var (method, operation) in item.Operations ?? [])
            {
                var platform = path.StartsWith(Platform, StringComparison.Ordinal);
                var idempotent = method == HttpMethod.Post &&
                    (path == Organization || path == Platform || path.EndsWith("/rotate", StringComparison.Ordinal));
                var description = platform
                    ? "Administra integraciones de la organización solicitada. Las escrituras piden motivo y prueba reciente."
                    : "Administra integraciones de la organización del token. Con el módulo apagado responde 404.";
                if (idempotent)
                    description += " El secreto se entrega una sola vez. Reintentar la operación no vuelve a mostrarlo.";

                HttpContractDocumentation.Describe(document, path, method, description,
                    Errors(platform, path, method, idempotent), idempotent: idempotent, authenticated: true);
                var permission = !platform ? Permissions.Integrations.Manage
                    : path == Platform && method == HttpMethod.Get ? PlatformPermissions.Integrations.Read
                    : PlatformPermissions.Integrations.Manage;
                DescribeAccess(operation, platform ? "platform" : "business", permission);
                foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
                    if (parameter is { In: ParameterLocation.Query, Name: { } name })
                        parameter.Name = JsonNamingPolicy.CamelCase.ConvertName(name);
                if (!platform)
                    operation.Extensions!["x-module-gate"] = new JsonNodeExtension(JsonValue.Create("feature:" + IntegrationsFeature.Key));
                if (idempotent)
                    operation.Extensions!["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create("DurableReference"));
            }
        }

        if (HttpContractDocumentation.Find(document, Settings, HttpMethod.Get) is { } read)
            DescribeAccess(read, "platform", PlatformPermissions.Settings.Read);
        if (HttpContractDocumentation.Find(document, Settings, HttpMethod.Put) is { } manage)
            DescribeAccess(manage, "platform", PlatformPermissions.Settings.Manage);

        if (document.Components?.Schemas?.TryGetValue("PlatformSettingsResponse", out var schema) == true
            && schema is OpenApiSchema settings)
        {
            settings.Required ??= new HashSet<string>(StringComparer.Ordinal);
            settings.Required.Add("integrationFeedbackRetentionDays");
        }
    }

    private static void DescribeAccess(OpenApiOperation operation, string access, string permission)
    {
        operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
        operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create(access));
        operation.Extensions["x-permissions"] = new JsonNodeExtension(new JsonArray(JsonValue.Create(permission)));
    }

    private static bool IsIntegrationPath(string path) =>
        path == Organization || path.StartsWith(Organization + "/", StringComparison.Ordinal) ||
        path == Platform || path.StartsWith(Platform + "/", StringComparison.Ordinal);

    private static List<HttpContractError> Errors(bool platform, string path, HttpMethod method, bool idempotent)
    {
        List<HttpContractError> errors = [];
        if (platform)
            errors.Add(IntegrationError(409, IntegrationCredentialErrors.ModuleDisabledCode));
        if (path.Contains("/{id}", StringComparison.Ordinal) || path == Organization + "/tools")
            errors.Add(IntegrationError(404, IntegrationCredentialErrors.NotFoundCode));
        if (method == HttpMethod.Put || method == HttpMethod.Post && (path == Organization || path == Platform))
        {
            errors.Add(IntegrationError(409, IntegrationCredentialErrors.NameTakenCode));
            errors.Add(IntegrationError(422, IntegrationCredentialErrors.OwnerRoleNotAllowedCode, "roles"));
        }
        if (path.EndsWith("/rotate", StringComparison.Ordinal) || path.EndsWith("/revoke", StringComparison.Ordinal))
            errors.Add(IntegrationError(409, IntegrationCredentialErrors.AlreadyRevokedCode));
        if (idempotent)
        {
            errors.Add(HttpContractDocumentation.CoreError(400, "Request.IdempotencyKeyRequired"));
            errors.Add(HttpContractDocumentation.CoreError(422, "Request.IdempotencyKeyReused"));
            errors.Add(IntegrationError(409, IntegrationCredentialErrors.SecretAlreadyIssuedCode));
        }
        return errors;
    }

    private static HttpContractError IntegrationError(int status, string code, string? field = null) => new(status, code, field,
        IntegrationsTexts.Get(code, CultureInfo.GetCultureInfo("es")), IntegrationsTexts.Get(code, CultureInfo.GetCultureInfo("en")));
}
