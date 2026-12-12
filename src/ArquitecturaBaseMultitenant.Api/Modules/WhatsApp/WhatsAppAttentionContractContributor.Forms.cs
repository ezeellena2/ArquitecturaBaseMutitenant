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
        ["number", "date", "multiple", "catalogValues", "chain", "unansweredConditional", "file", "email"];

    private static void DescribeFormSchemas(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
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
        DescribeAppOnlyForms(document, schemas);
    }

    private static void DescribeAppOnlyForms(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        const string choice = "WhatsAppFormChoiceResponse";
        const string appOnly = "WhatsAppAppOnlyFormResponse";
        const string sendable = "WhatsAppSendableFormResponse";
        const string currentPage = "PagedResultOfWhatsAppFormChoiceResponse";
        const string publishedPage = "PagedResultOfWhatsAppSendableFormResponse";
        if (!schemas.TryGetValue(choice + sendable, out var offered) || offered is not OpenApiSchema { Properties: { } offeredFields } sent
            || !schemas.TryGetValue(choice + appOnly, out var disabled) || disabled is not OpenApiSchema { Properties: { } disabledFields } app
            || Property(schemas, currentPage, "items") is not { } items
            || !schemas.TryGetValue("WhatsAppSendableFormsResponse", out var response)
            || response is not OpenApiSchema { Properties: { } responseFields })
            return;

        // Publica los nombres de K1. El discriminador en el JSON es appOnly, sin un campo $type.
        sent.Type = JsonSchemaType.Object;
        offeredFields["appOnly"] = new OpenApiSchema { Type = JsonSchemaType.Boolean, Enum = [JsonValue.Create(false)!] };
        if (offeredFields["optionCounts"] is OpenApiSchema optionCounts) optionCounts.MaxItems = WhatsAppFeature.MaxFlowQuestions;
        if (offeredFields["offerProblems"] is OpenApiSchema offerProblems) offerProblems.MaxItems = WhatsAppFeature.MaxFlowQuestions + 1;
        app.Type = JsonSchemaType.Object;
        app.AdditionalPropertiesAllowed = false;
        disabledFields["appOnly"] = new OpenApiSchema { Type = JsonSchemaType.Boolean, Enum = [JsonValue.Create(true)!] };
        app.Required!.Add("appOnly");
        items.Items = new OpenApiSchema
        {
            OneOf = [new OpenApiSchemaReference(sendable, document), new OpenApiSchemaReference(appOnly, document)],
        };
        schemas[sendable] = sent;
        schemas[appOnly] = app;
        schemas[publishedPage] = schemas[currentPage];
        responseFields["forms"] = new OpenApiSchemaReference(publishedPage, document);
        schemas.Remove(choice);
        schemas.Remove(choice + sendable);
        schemas.Remove(choice + appOnly);
        schemas.Remove(currentPage);
        if (Property(schemas, "WhatsAppFormOfferProblemResponse", "code") is { } code)
            code.Description += $" {WhatsAppErrors.FlowNotPublishedForNumberCode} indica que la versión publicada sin número requiere una nueva publicación.";
    }

    private static void DescribeLocationMessages(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        // El esquema de mensajes personales conserva su enum, sin el contenido exclusivo de números de organización.
        if (!schemas.TryGetValue("WhatsAppChatMessageResponse", out var value) || value is not OpenApiSchema { Properties: { } properties })
            return;
        if (schemas.TryGetValue("WhatsAppChatMessageKind", out var kind)
            && kind is OpenApiSchema { Enum: { } baseKinds } baseSchema)
            baseSchema.Enum = [.. baseKinds.Where(node => node?.GetValue<string>() is not ("Location" or "LocationRequest"))];
        const string request = "WhatsAppChatLocationRequestResponse";
        const string location = "WhatsAppChatLocationResponse";
        schemas[request] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Required = new HashSet<string>(StringComparer.Ordinal) { "formName", "state" },
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["formName"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["state"] = ChatLocationEnum("Waiting", "Received", "Skipped", "Expired"),
            },
        };
        schemas[location] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Required = new HashSet<string>(StringComparer.Ordinal) { "latitude", "longitude" },
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["latitude"] = new OpenApiSchema { Type = JsonSchemaType.Number, Minimum = "-90", Maximum = "90" },
                ["longitude"] = new OpenApiSchema { Type = JsonSchemaType.Number, Minimum = "-180", Maximum = "180" },
            },
        };
        properties["kind"] = new OpenApiSchema
        {
            AnyOf = [properties["kind"], ChatLocationEnum("LocationRequest", "Location")],
        };
        properties["locationRequest"] = new OpenApiSchemaReference(request, document);
        properties["location"] = new OpenApiSchemaReference(location, document);
    }

    private static OpenApiSchema ChatLocationEnum(params string[] values) =>
        new() { Type = JsonSchemaType.String, Enum = [.. values.Select(value => (JsonNode)JsonValue.Create(value)!)] };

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
