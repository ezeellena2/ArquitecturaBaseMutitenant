using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

internal sealed partial class WhatsAppAttentionContractContributor
{
    private const string AgentsPath = "/api/organization/whatsapp/assistant/agents";
    private const string AgentAssignmentPath = "/api/organization/whatsapp/teams/{id}/assistant";

    private static bool IsAgentManagementPath(string path) =>
        path == AgentsPath || path.StartsWith(AgentsPath + "/", StringComparison.Ordinal);

    private static void DescribeAgentManagement(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (Property(schemas, nameof(WhatsAppAgentListItemResponse), "teams") is { } teams)
            teams.MaxItems = WhatsAppFeature.MaxMemberPreview;
        if (Property(schemas, nameof(CreateWhatsAppAgentHttpRequest), "name") is { } name)
            name.MaxLength = CreateWhatsAppAgentHttpRequest.MaxNameLength;
        if (Property(schemas, nameof(WhatsAppAgentDetailResponse), "cases") is { } cases)
            cases.MaxItems = ConversationAgentContractLimits.MaxCases + 1;

        if (document.Paths.TryGetValue(AgentsPath, out var path)
            && path.Operations?.TryGetValue(HttpMethod.Get, out var list) == true)
        {
            Append(list, "Sin orden elegido: primero el principal, y después nombre e id. «Equipos» es una vista previa; el total está en teamCount.");
            foreach (var parameter in list.Parameters ?? [])
            {
                if (parameter.In != ParameterLocation.Query || parameter.Schema is not OpenApiSchema schema) continue;
                switch (parameter.Name?.ToLowerInvariant())
                {
                    case "status":
                        schema.Enum = [.. WhatsAppAgentListHttpQuery.StatusValues.Select(value => (JsonNode)JsonValue.Create(value)!)];
                        break;
                    case "sort":
                        schema.Enum = [.. WhatsAppAgentListHttpQuery.SortableFields
                            .SelectMany(value => new[] { value, "-" + value }).Select(value => (JsonNode)JsonValue.Create(value)!)];
                        break;
                    case "pagesize":
                        schema.Enum = [.. PagedRequest.AllowedPageSizes.Select(value => (JsonNode)JsonValue.Create(value)!)];
                        break;
                }
            }
        }
        if (path?.Operations?.TryGetValue(HttpMethod.Post, out var creation) == true
            && creation.Responses?.TryGetValue("201", out var created) == true && created is OpenApiResponse createdResponse)
        {
            createdResponse.Headers ??= new Dictionary<string, IOpenApiHeader>();
            createdResponse.Headers["Location"] = new OpenApiHeader
            {
                Description = "Ruta de la ficha del asistente creado.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String },
            };
        }

        if (document.Paths.TryGetValue(AgentsPath + "/{id}/test", out var testPath)
            && testPath.Operations?.TryGetValue(HttpMethod.Post, out var test) == true)
            Append(test, "Requiere atender la bandeja del pedido. Sin Ver respuestas, el resultado omite la explicación y los datos usados.");
        if (document.Paths.TryGetValue(AgentAssignmentPath, out var teamPath)
            && teamPath.Operations?.TryGetValue(HttpMethod.Put, out var assignment) == true)
            Append(assignment, "La asignación requiere Asistente habilitado. AssistantId nulo desvincula al asistente; el equipo usa el principal.");
    }

    private static void AddAgentManagementErrors(string path, HttpMethod method, List<HttpContractError> errors,
        Action<int, string, string?> add)
    {
        if (path == AgentAssignmentPath)
        {
            add(404, WhatsAppErrors.TeamNotFoundCode, null);
            add(400, WhatsAppErrors.TeamAssistantUnavailableCode, "assistantId");
            return;
        }
        if (!IsAgentManagementPath(path)) return;

        if (path.Contains("/{id}", StringComparison.Ordinal))
            errors.Add(HttpContractDocumentation.CoreError(404, ConversationAgentErrors.NotFoundCode));
        if (path == AgentsPath && method == HttpMethod.Post)
            errors.Add(HttpContractDocumentation.CoreError(400, ConversationAgentErrors.NameDuplicateCode, "name"));
        if (path == AgentsPath + "/{id}" && method == HttpMethod.Put)
            errors.Add(HttpContractDocumentation.CoreError(400, ConversationAgentErrors.NameDuplicateCode, "profile.name"));
        if (path.EndsWith("/deactivation", StringComparison.Ordinal))
            errors.Add(HttpContractDocumentation.CoreError(409, ConversationAgentErrors.PrimaryRequiredCode));
    }
}
