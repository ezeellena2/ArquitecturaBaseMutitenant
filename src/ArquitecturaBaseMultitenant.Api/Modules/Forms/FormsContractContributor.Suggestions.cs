using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed partial class FormsContractContributor
{
    private static bool IsAssistantFormsOperation(string path) =>
        path.StartsWith(FormsPrefix + "/{id}/suggestions", StringComparison.Ordinal)
        || path.StartsWith(FormsPrefix + "/missing", StringComparison.Ordinal)
        || path == FormsPrefix + "/{id}/rules/proposals";

    private static void DescribeSuggestionsOperations(OpenApiDocument document)
    {
        foreach (var (path, item) in document.Paths)
        {
            var suggestions = path.StartsWith(FormsPrefix + "/{id}/suggestions", StringComparison.Ordinal);
            var missing = path.StartsWith(FormsPrefix + "/missing", StringComparison.Ordinal);
            var proposal = path == FormsPrefix + "/{id}/rules/proposals";
            if (!suggestions && !missing && !proposal) continue;

            var permission = suggestions ? Permissions.Forms.SuggestionsManage
                : missing ? Permissions.Forms.Manage : Permissions.Forms.RulesManage;
            foreach (var (method, operation) in item.Operations ?? [])
            {
                var errors = new List<HttpContractError>();
                if (operation.Responses?.ContainsKey("501") == true)
                    errors.Add(HttpContractDocumentation.CoreError(501, ContractErrors.NotImplementedCode));
                if (operation.Responses?.ContainsKey("400") == true)
                {
                    if (method == HttpMethod.Get)
                        errors.Add(HttpContractDocumentation.CoreError(400, ValidationError.ErrorCode));
                    if (method == HttpMethod.Post || method == HttpMethod.Put)
                        errors.Add(HttpContractDocumentation.CoreError(400, "Request.Invalid"));
                }
                if (suggestions || proposal)
                    errors.Add(FormTextError(404, FormDefinitionErrors.NotFoundCode));
                if (operation.Responses?.ContainsKey("409") == true)
                    errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", suggestions ? "revision" : "version"));
                if (missing && method == HttpMethod.Post)
                    errors.Add(FormTextError(404, "Forms.MissingTopic.NotFound", null));
                if (suggestions && method == HttpMethod.Put)
                    errors.Add(FormTextError(400, "Forms.Suggestions.Invalid", "suggestions"));
                if (suggestions && path.EndsWith("/{revision}", StringComparison.Ordinal))
                    errors.Add(FormTextError(404, "Forms.Suggestions.RevisionNotFound", null));
                if (suggestions && path.EndsWith("/options/questions/{fieldId}/options", StringComparison.Ordinal))
                    errors.Add(FormTextError(404, FormRuleErrors.QuestionNotFound.Code));
                if (proposal)
                {
                    errors.Add(FormTextError(400, "Forms.Rules.Invalid", "text"));
                    errors.Add(FormTextError(400, "Forms.Rules.OptionUnavailable", null));
                    errors.Add(FormTextError(403, "Forms.Rules.RecordsReadRequired", null));
                    errors.Add(new HttpContractError(429, "Assistant.Limit.DailyReached", null,
                        "Usaste tus consultas de hoy.", "You used your queries for today."));
                    errors.Add(new HttpContractError(503, "Assistant.Provider.Unavailable", null,
                        "El asistente no responde ahora.", "The assistant is unavailable now."));
                    errors.Add(new HttpContractError(503, "Assistant.Agent.Unavailable", null,
                        "El asistente no está disponible: se agotó el tope de IA del mes o no hay un modelo habilitado.",
                        "The assistant isn't available: the monthly AI limit was reached or no model is enabled."));
                }
                var description = suggestions ? "Configura y consulta las sugerencias entre formularios de la organización."
                    : missing ? "Revisa los temas que necesitan un formulario."
                    : "Propone una regla que la persona puede revisar en el editor, sin guardarla.";
                HttpContractDocumentation.Describe(document, path, method, description, errors, authenticated: true,
                    examples: FormSuggestionsContractExamples.Request(path, method));
                if (method == HttpMethod.Get) HttpContractDocumentation.CamelCaseQueryParameters(operation);
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create("business")!);
                operation.Extensions["x-permissions"] = new JsonNodeExtension(new JsonArray(JsonValue.Create(permission)));
                operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create(suggestions ? "feature:forms" : "feature:forms+assistant")!);
                FormSuggestionsContractExamples.Response(path, method, operation);
            }
        }
    }
}
