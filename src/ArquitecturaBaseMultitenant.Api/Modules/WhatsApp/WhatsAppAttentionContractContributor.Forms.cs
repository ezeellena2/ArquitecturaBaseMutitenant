using System.Globalization;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

internal sealed partial class WhatsAppAttentionContractContributor
{
    private const string FormsPreviewPath = "/api/organization/forms/{id}/versions/{versionId}/preview";

    private static readonly string[] UnsupportedConditionReasons =
        ["number", "date", "multiple", "catalogValues", "chain", "unansweredConditional", "file"];

    private static void DescribeFormSchemas(IDictionary<string, IOpenApiSchema> schemas)
    {
        // El DTO usa null para omitir el indicador. En JSON, cuando está presente, es un booleano.
        if (Property(schemas, "WhatsAppChatMessageFormResponse", "retrying") is { } retrying)
            retrying.Type = JsonSchemaType.Boolean;

        if (Property(schemas, "WhatsAppFormValueResponse", "value") is { } formValue)
        {
            formValue.Type = null;
            formValue.Description = "Un cálculo muestra su valor formateado con su moneda cuando aplica. Un bloque entrega un texto por ítem en su orden.";
            formValue.OneOf =
            [
                new OpenApiSchema { Type = JsonSchemaType.String },
                new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    MaxItems = WhatsAppFeature.MaxFlowMultiChoiceOptions,
                    Items = new OpenApiSchema { Type = JsonSchemaType.String },
                },
                new OpenApiSchema { Type = JsonSchemaType.Null },
            ];
        }
        if (schemas.TryGetValue("WhatsAppFormValueType", out var type) && type is OpenApiSchema formValueType)
            formValueType.Enum = [.. formValueType.Enum ?? [], JsonValue.Create("Calculation")!, JsonValue.Create("Rows")!];
        if (Property(schemas, "FormPublicationResponse", "errorCode") is { } publicationCode)
            publicationCode.Description += $" {WhatsAppErrors.FlowValidationUnlocatedCode} indica un rechazo de WhatsApp sin una pregunta asociada.";
        if (schemas.TryGetValue("FormPublicationIssueResponse", out var issue) && issue is OpenApiSchema { Properties: { } properties })
        {
            properties["reason"] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Enum = [.. UnsupportedConditionReasons.Select(reason => (JsonNode)JsonValue.Create(reason)!)],
                Description = $"Motivo de {WhatsAppErrors.FlowConditionNotSupportedCode}.",
            };
            properties["minimum"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Integer,
                Format = "int32",
                Description = $"Mínimo configurado en el bloque cuando se informa {WhatsAppErrors.FlowRowsMinimumOverLimitCode}.",
            };
        }
    }

    private static void AddConversationFormErrors(string path, HttpMethod method, List<HttpContractError> errors,
        Action<int, string, string?> add)
    {
        if (!path.EndsWith("/forms", StringComparison.Ordinal)) return;
        errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
        if (method != HttpMethod.Post) return;
        add(409, WhatsAppErrors.ConversationTakenByOtherCode, null);
        add(409, WhatsAppErrors.ConversationWindowClosedCode, null);
        add(409, WhatsAppErrors.ConversationPaymentRequiredCode, null);
        add(409, WhatsAppErrors.ConversationReadOnlyCode, null);
        add(409, WhatsAppErrors.ChatNotEmployeeCode, null);
        add(409, WhatsAppErrors.ChatFormUnavailableCode, null);
        add(409, WhatsAppErrors.ChatSendPendingCode, null);
        add(409, WhatsAppErrors.FlowNotPublishedForNumberCode, null);
    }

    private static void DescribeCrossModuleFormErrors(OpenApiDocument document)
    {
        // Meta no contestó la vista oficial en 30 s (E14, §5): WhatsApp lo aporta a la ruta de Forms sin que Forms nombre su dominio.
        var previewUnavailable = new HttpContractError(503, WhatsAppErrors.FlowPreviewUnavailableCode, null,
            Resources.GetString(WhatsAppErrors.FlowPreviewUnavailableCode, CultureInfo.GetCultureInfo("es")) ?? WhatsAppErrors.FlowPreviewUnavailableCode,
            Resources.GetString(WhatsAppErrors.FlowPreviewUnavailableCode, CultureInfo.GetCultureInfo("en")) ?? WhatsAppErrors.FlowPreviewUnavailableCode);
        HttpContractDocumentation.AddErrors(document, FormsPreviewPath, HttpMethod.Get, [previewUnavailable]);
    }
}
