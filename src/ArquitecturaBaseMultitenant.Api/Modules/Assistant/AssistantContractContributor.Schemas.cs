using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant;

internal sealed partial class AssistantContractContributor
{
    private static readonly string[] StreamNames = ["Start", "Queue", "Delta", "Tool", "Title", "Done", "Error"];

    /// <summary>Los topes de los agentes y los lugares de las consultas del Inicio que configura Plataforma.</summary>
    private static void DescribePlatformSettingsLimits(IDictionary<string, IOpenApiSchema> fields)
    {
        DescribeAgentMaximum(fields, "maxReplyLength", Domain.Assistant.AssistantAgentLimits.MinReplyLength,
            Domain.Assistant.AssistantAgentLimits.MaxReplyLength);
        DescribeAgentMaximum(fields, "maxRepliesPerDay", Domain.Assistant.AssistantAgentLimits.MinCount,
            Domain.Assistant.AssistantAgentLimits.MaxCount);
        DescribeAgentMaximum(fields, "maxFormOffersPerDay", Domain.Assistant.AssistantAgentLimits.MinCount,
            Domain.Assistant.AssistantAgentLimits.MaxCount);
        DescribeAgentMaximum(fields, "maxConcurrentTurnsPerOrganization", Domain.Assistant.AssistantTurnPlaces.Minimum,
            Domain.Assistant.AssistantTurnPlaces.MaxPerOrganization);
        DescribeAgentMaximum(fields, "maxConcurrentPlatformKeyTurns", Domain.Assistant.AssistantTurnPlaces.Minimum,
            Domain.Assistant.AssistantTurnPlaces.MaxPlatformKey);
    }

    /// <summary>Una propuesta trae como mucho 40 campos (ADR 0068 §12).</summary>
    private static void DescribeProposals(OpenApiDocument document)
    {
        if (document.Components?.Schemas?.TryGetValue("AssistantProposalResponse", out var schema) == true
            && schema is OpenApiSchema proposal && proposal.Properties is { } properties)
        {
            if (properties["values"] is OpenApiSchema values)
                values.MaxItems = AssistantTechnicalLimits.MaxProposalFields;
            properties["kind"] = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("action")!] };
        }
        if (document.Components?.Schemas?.TryGetValue(nameof(AssistantMessageProposalResponse), out var summary) == true
            && summary is OpenApiSchema message && message.Properties is { } messageProperties)
        {
            message.Required?.Remove("action");
            message.Required?.Remove("version");
            if (messageProperties["content"] is not OpenApiSchema { OneOf.Count: > 0 })
                messageProperties["content"] = new OpenApiSchema { Type = JsonSchemaType.Object, Description = "Contenido de la propuesta de autoría." };
        }
    }

    /// <summary>Las fallas del proveedor (ADR 0064 §7), el proveedor desconocido (§6) y la conversación no disponible.</summary>
    private static void DescribeProviderFailures(string name, OpenApiSchema schema)
    {
        OpenApiSchema? Property(string property) =>
            schema.Properties?.TryGetValue(property, out var value) == true ? value as OpenApiSchema : null;
        if (name is "OrganizationAssistantSettingsResponse" or "PlatformAssistantSettingsResponse")
        {
            if (Property("providerIssue") is { } issue)
                issue.Description = "La falla del proveedor que arregla quien ve esta configuración (ADR 0064 §7), según quién paga: "
                    + string.Join(", ", AssistantErrors.ProviderIssueCodes) + "; PlatformUnavailable solo en la organización con la clave de la plataforma. null sin falla.";
            if (Property("unsupportedProvider") is { } unsupported)
                unsupported.Description = "El proveedor guardado no lo conoce esta versión: la conexión queda pausada; guardar sin clave lo descarta (ADR 0064 §6).";
        }
        if (name == "AssistantConversationSummaryResponse" && Property("available") is { } available)
            available.Description = "false si esta versión no puede leerla: sin título ni mensajes, y se puede borrar (ADR 0064 §6).";
        if (name == "AssistantConversationSummaryResponse" && Property("hasDeletedAccount") is { } hasDeletedAccount)
            hasDeletedAccount.Description = "true si algún mensaje de la conversación guardada cita o entregó datos de una cuenta eliminada o en proceso de borrado (KAN-51).";
        if (name == "AssistantErrorEventResponse" && Property("code") is { } code)
            code.Description = "Código de la falla. Del proveedor (ADR 0064 §7), por el estado HTTP y sin leer el cuerpo: "
                + string.Join(", ", AssistantErrors.ProviderFailureCodes) + ".";
    }

    private static IOpenApiSchema ReplaceMoneyReferences(IOpenApiSchema schema, OpenApiDocument document, string moneySchema = "AssistantMoney")
    {
        if (schema is OpenApiSchemaReference reference)
            return reference.Reference.Id == "Money" ? new OpenApiSchemaReference(moneySchema, document) : schema;
        if (schema is not OpenApiSchema mutable) return schema;
        foreach (var key in mutable.Properties?.Keys.ToArray() ?? [])
            mutable.Properties![key] = ReplaceMoneyReferences(mutable.Properties[key], document, moneySchema);
        if (mutable.Items is not null) mutable.Items = ReplaceMoneyReferences(mutable.Items, document, moneySchema);
        if (mutable.OneOf is not null) mutable.OneOf = mutable.OneOf.Select(value => ReplaceMoneyReferences(value, document, moneySchema)).ToList();
        if (mutable.AnyOf is not null) mutable.AnyOf = mutable.AnyOf.Select(value => ReplaceMoneyReferences(value, document, moneySchema)).ToList();
        if (mutable.AllOf is not null) mutable.AllOf = mutable.AllOf.Select(value => ReplaceMoneyReferences(value, document, moneySchema)).ToList();
        return mutable;
    }

    private static void DescribeAgentMaximum(IDictionary<string, IOpenApiSchema> fields, string field, int minimum, int maximum)
    {
        if (!fields.TryGetValue(field, out var value) || value is not OpenApiSchema schema) return;
        schema.Minimum = Convert.ToString(minimum, System.Globalization.CultureInfo.InvariantCulture);
        schema.Maximum = Convert.ToString(maximum, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void DescribeAudioRecording(IDictionary<string, IOpenApiSchema> schemas)
    {
        if (!schemas.TryGetValue(nameof(AssistantAudioRecordingResponse), out var value)
            || value is not OpenApiSchema { Properties: { } audio }) return;
        if (audio["mediaTypes"] is OpenApiSchema { Items: OpenApiSchema media } list)
        {
            list.MaxItems = AudioTypes.Length;
            media.Enum = AudioTypes.Select(type => (JsonNode)JsonValue.Create(type)!).ToList();
        }
        DescribeAgentMaximum(audio, "maxBytes", 1, AssistantTechnicalLimits.MaxAudioBytes);
    }

    private static void DescribeMessageContext(IDictionary<string, IOpenApiSchema> schemas)
    {
        if (!schemas.TryGetValue(nameof(AssistantMessageResponse), out var value)
            || value is not OpenApiSchema { Properties: { } fields }) return;
        if (fields.TryGetValue("sources", out var sources) && sources is OpenApiSchema sourcesSchema)
            sourcesSchema.MaxItems = AssistantTechnicalLimits.MaxMessageSources;
        if (fields.TryGetValue("choices", out var choices) && choices is OpenApiSchema choicesSchema)
            choicesSchema.MaxItems = AssistantTechnicalLimits.MaxMessageChoices;
    }

    private static void DescribeSchemas(OpenApiDocument document)
    {
        var schemas = document.Components!.Schemas!;
        DescribeAudioRecording(schemas);
        DescribeMessageContext(schemas);
        DescribeMoneySchemas(schemas);
        foreach (var (name, schema) in schemas.Where(pair => pair.Key.Contains("Assistant", StringComparison.Ordinal)))
        {
            if (schema is not OpenApiSchema mutable) continue;
            ReplaceMoneyReferences(mutable, document, name.Contains("Request", StringComparison.Ordinal) ? "AssistantInputMoney" : "AssistantMoney");
            if (name is "AssistantModelTechnicalHttpRequest" or "AssistantModelLongContextHttpRequest")
                foreach (var (field, numericProperty) in mutable.Properties ?? new Dictionary<string, IOpenApiSchema>())
                    if (field is "maxInputTokens" or "maxOutputTokens" or "inputTokensThreshold" && numericProperty is OpenApiSchema number)
                        number.Minimum = "1";
            // Las conversaciones del Inicio se guardan de 1 a 30 días (272).
            if (name is "UpdatePlatformAssistantSettingsHttpRequest" && mutable.Properties?.TryGetValue("retentionDays", out var retention) == true
                && retention is OpenApiSchema retentionDays)
            {
                retentionDays.Minimum = "1";
                retentionDays.Maximum = Convert.ToString(Domain.Assistant.AssistantFeature.MaxRetentionDays, System.Globalization.CultureInfo.InvariantCulture);
            }
            if (name is "UpdatePlatformAssistantSettingsHttpRequest" && mutable.Properties is { } fields)
                DescribePlatformSettingsLimits(fields);

            string[] requiredProjections = name switch
            {
                "AssistantConversationResponse" => ["activeTurnId"],
                "AssistantModelPriceResponse" => ["technical", "technicalRevision"],
                "AssistantStateResponse" => ["monthlyBudgetProgress", "monthlyLimitReached", "monthlyResetAtUtc", "context"],
                "AssistantUsagePageResponse" => ["budgetProgress", "organizationCount"],
                "AssistantUsageRowResponse" => ["dailyUsage", "peopleCount", "fundingMode", "budgetProgress"],
                "AssistantConversationSummaryResponse" => ["available", "hasDeletedAccount"],
                "OrganizationAssistantSettingsResponse" or "PlatformAssistantSettingsResponse" => ["unsupportedProvider"],
                _ => [],
            };
            foreach (var requiredProjection in requiredProjections)
            {
                mutable.Required ??= new HashSet<string>(StringComparer.Ordinal);
                mutable.Required.Add(requiredProjection);
            }
            if (name == "AssistantStateResponse" && mutable.Properties!["monthlyBudgetProgress"] is OpenApiSchema monthlyProgress)
                monthlyProgress.Description = $"Siempre presente. Platform siempre null; Consumer oculta monthlyBudget/usedCost/monthlyBudgetProgress por privacidad (expone monthlyLimitReached y monthlyResetAtUtc si alcanzó el tope global mensual en USD). Business con presupuesto positivo aplicable usa usedCost registrado confirmado o conservador dividido por monthlyBudget snapshot de la misma financiación efectiva y mes civil. Sin reservas, suma de financiaciones, repricing ni recorte; NearLimit desde {AssistantTechnicalLimits.BudgetNearPercent}% y LimitReached desde 1. Presupuesto cero/null/no aplicable: null, sin división por cero. Configured=false conserva precedencia; consultas fijas siguen disponibles y State no garantiza admisión.";
            if (name == "AssistantUsagePageResponse" && mutable.Properties!["organizationCount"] is OpenApiSchema organizationCount)
                organizationCount.Description = "Sólo Platform: organizaciones Business distintas con consumo de modelo contabilizado durante el mes solicitado, antes de paginar; excluye Personas/Operadores y organizaciones sin consumo. Cero sin uso Business; Business devuelve null.";
            if (name == "AssistantUsageRowResponse")
            {
                if (mutable.Properties!["peopleCount"] is OpenApiSchema peopleCount)
                    peopleCount.Description = "Sólo day Business: UserId distintos con consumo de modelo contabilizado en el día civil de la organización, deduplicados entre ambas claves; títulos no agregan personas/consultas. Cero si el día incluido no tuvo consumo; demás filas null. Page.peopleCount cuenta distintos del período completo.";
                if (mutable.Properties["fundingMode"] is OpenApiSchema fundingMode)
                    fundingMode.Description = "organization Platform agrupa OrganizationId + financiación histórica + mes con consumo contabilizado; costos, consultas y tokens pertenecen sólo al grupo. La organización puede tener dos filas; PlatformKey→OwnKey→PlatformKey acumula dos grupos. personal/operator PlatformKey; day/person Business null. Orden estable con desempate por fundingMode; configuración sin consumo no crea filas.";
                if (mutable.Properties["budgetProgress"] is OpenApiSchema budgetProgress)
                    budgetProgress.Description = $"Filas organization o personal Platform con presupuesto mensual positivo aplicable: costo confirmado o estimado registrado del mismo ámbito/financiador/mes dividido por snapshot histórico reflejado en monthlyBudget, sin reservas ni Settings actuales. PlatformKey usa tope Plataforma; OwnKey su tope propio, sin sumar topes. Fracción sin recorte; NearLimit desde {AssistantTechnicalLimits.BudgetNearPercent}%, LimitReached desde 1. Presupuesto cero/null y fila operator null.";
            }
            if (name is "CreateAssistantModelHttpRequest" or "UpdateAssistantModelHttpRequest")
            {
                mutable.Required ??= new HashSet<string>(StringComparer.Ordinal);
                mutable.Required.Add("technical");
                mutable.Properties!["technical"] = new OpenApiSchemaReference("AssistantModelTechnicalHttpRequest", document);
            }
            if (name is "AssistantModelTechnicalHttpRequest" or "AssistantModelTechnicalResponse" or "AssistantModelLongContextHttpRequest" or "AssistantModelLongContextResponse")
            {
                mutable.AdditionalPropertiesAllowed = false;
                mutable.Required = mutable.Properties!.Keys.Where(key => key != "longContext" || name.EndsWith("Response", StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
                foreach (var key in mutable.Properties.Keys.Where(key => key.EndsWith("PricePerMillion", StringComparison.Ordinal)).ToArray())
                    mutable.Properties[key] = new OpenApiSchemaReference(name.EndsWith("HttpRequest", StringComparison.Ordinal) ? "AssistantInputMoney" : "AssistantMoney", document);
                foreach (var (key, value) in mutable.Properties)
                    if (value is OpenApiSchema technicalProperty)
                    {
                        if (key != "longContext" && technicalProperty.Type is { } type) technicalProperty.Type = type & ~JsonSchemaType.Null;
                        if (key is "maxInputTokens" or "maxOutputTokens" or "inputTokensThreshold") technicalProperty.Minimum = "1";
                        if (key == "efforts") { technicalProperty.MinItems = 1; technicalProperty.UniqueItems = true; }
                    }
            }
            DescribeProviderFailures(name, mutable);
            if (name == "AssistantBudgetProgressResponse" && mutable.Properties!["fraction"] is OpenApiSchema fraction)
                fraction.Format = "decimal";
            if (name.StartsWith("AssistantStreamHttpResponseAssistant", StringComparison.Ordinal))
            {
                mutable.Type = JsonSchemaType.Object;
                mutable.AdditionalPropertiesAllowed = false;
                mutable.Required ??= new HashSet<string>(StringComparer.Ordinal);
                mutable.Required.Add("event");
                mutable.Required.Add("data");
            }
            if (name.StartsWith("AssistantQuickDataResponseAssistant", StringComparison.Ordinal))
            {
                mutable.Type = JsonSchemaType.Object;
                mutable.AdditionalPropertiesAllowed = false;
            }
            DescribeWriteOnlyKeys(mutable);
            if (mutable.Properties?.TryGetValue("version", out var version) == true && version is OpenApiSchema versionSchema) { versionSchema.Minimum = "0"; versionSchema.Maximum = "4294967295"; }
            if (name == "AssistantStreamHttpResponse")
            {
                mutable.AnyOf = null;
                mutable.OneOf = StreamNames.Select(value => (IOpenApiSchema)new OpenApiSchemaReference("AssistantStreamHttpResponseAssistant" + value + "StreamHttpResponse", document)).ToList();
                mutable.Discriminator = new OpenApiDiscriminator { PropertyName = "event", Mapping = StreamNames.ToDictionary(value => value.ToLowerInvariant(), value => new OpenApiSchemaReference("AssistantStreamHttpResponseAssistant" + value + "StreamHttpResponse", document)) };
            }
            if (name == "AssistantQuickDataResponse" && mutable.AnyOf is { } variants)
            { mutable.OneOf = variants; mutable.AnyOf = null; mutable.Discriminator = null; }
        }
        if (schemas["ProblemDetails"] is OpenApiSchema problem)
        {
            problem.Properties!["dailyLimit"] = new OpenApiSchema { Type = JsonSchemaType.Integer | JsonSchemaType.Null };
            problem.Properties["dailyResetAtUtc"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null, Format = "date-time" };
            problem.Properties["monthlyResetAtUtc"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null, Format = "date-time" };
        }
    }

    private static void DescribeWriteOnlyKeys(OpenApiSchema schema)
    {
        foreach (var name in new[] { "apiKey", "speechApiKey" })
            if (schema.Properties?.TryGetValue(name, out var value) == true && value is OpenApiSchema secret) secret.WriteOnly = true;
    }

    private static void DescribeMoneySchemas(IDictionary<string, IOpenApiSchema> schemas)
    {
        schemas["AssistantMoney"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            AdditionalPropertiesAllowed = false,
            Required = new HashSet<string>(StringComparer.Ordinal) { "amount", "currency" },
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["amount"] = new OpenApiSchema { Type = JsonSchemaType.Number, Format = "decimal" },
                ["currency"] = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^[A-Z]{3}$", MinLength = 3, MaxLength = 3 },
            },
        };
        schemas["AssistantInputMoney"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            AdditionalPropertiesAllowed = false,
            Required = new HashSet<string>(StringComparer.Ordinal) { "amount", "currency" },
            Properties = new Dictionary<string, IOpenApiSchema>
            {
                ["amount"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Number,
                    Format = "decimal",
                    Minimum = "0",
                    ExclusiveMaximum = Application.Common.Formatting.VersionWireFormatter.FormatCanonicalDecimal(AssistantContractPolicy.MaxAmountExclusive),
                },
                ["currency"] = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^[A-Z]{3}$", MinLength = 3, MaxLength = 3 },
            },
        };
    }
}
